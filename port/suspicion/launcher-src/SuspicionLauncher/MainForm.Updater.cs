using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Suspicion.Launcher;

/// <summary>
/// MainForm updater state machine (design logs\auto-updater-design.md rev 3 §6): check cache/TTL, manual and
/// automatic checks, download/verify/ready staging, and restart-to-apply through the detached helper.
/// </summary>
public sealed partial class MainForm
{
    private CancellationTokenSource? _updateCheckCts;
    private CancellationTokenSource? _updateDownloadCts;
    private Task? _updateTask;
    private bool _updateBannerDismissed;
    private UpdateInfo? _updateInfo;
    private UpdateCacheEntry? _updateCache;
    private string _updateInstalledVersion = Brand.Version;
    private bool _updaterClosed;
    private long _updateLastProgressRefresh;
    private readonly System.Windows.Forms.Timer _updateUpToDateTimer = new() { Interval = 4000 };

    internal UpdateState UpdateState { get; private set; } = UpdateState.Disabled;
    internal string UpdateLatestVersion { get; private set; } = "";
    /// <summary>0..1 while downloading, -1 when unknown.</summary>
    internal double UpdateProgress { get; private set; } = -1;
    internal long UpdateBytesReceived { get; private set; }
    internal long UpdateBytesTotal { get; private set; }
    internal double UpdateBytesPerSecond { get; private set; }
    internal string UpdateMessage { get; private set; } = "";
    internal bool UpdateBannerVisible =>
        !_updateBannerDismissed &&
        UpdateState is (UpdateState.Available or UpdateState.Downloading or UpdateState.Verifying or UpdateState.Ready or UpdateState.Failed);

    private static bool IsUpdateDisableEnv()
    {
        var v = (Environment.GetEnvironmentVariable("SUSPICION_UPDATE_DISABLE") ?? string.Empty).Trim();
        return v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase) ||
               v.Equals("yes", StringComparison.OrdinalIgnoreCase) || v.Equals("on", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsAutoCheckDisabled()
    {
        var v = (Environment.GetEnvironmentVariable("SUSPICION_UPDATE_AUTOCHECK") ?? string.Empty).Trim();
        return v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase) || v.Equals("off", StringComparison.OrdinalIgnoreCase);
    }

    private static int UpdateCheckTtlMinutes()
    {
        var raw = Environment.GetEnvironmentVariable("SUSPICION_UPDATE_CHECK_TTL_MIN");
        if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var m) && m is >= 0 and <= 525600)
            return m;
        return 360;
    }

    private string CurrentUpdateVersion() =>
        string.IsNullOrWhiteSpace(_updateInstalledVersion) ? Brand.Version : _updateInstalledVersion;

    /// <summary>Called once from the MainForm constructor.</summary>
    private void InitUpdater()
    {
        _updateUpToDateTimer.Tick += (_, _) =>
        {
            _updateUpToDateTimer.Stop();
            if (!_updaterClosed && UpdateState == UpdateState.UpToDate)
            {
                UpdateLatestVersion = "";
                UpdateMessage = "";
                SetUpdateState(UpdateState.Idle);
                _view.Refresh();
            }
        };

        Updater.CleanupStale(Paths, Updater.InstallDir());
        var logPath = Path.Combine(Paths.LogsDir, "update.log");
        if (LastApplyFailureLine(logPath) is { } failedLine)
        {
            StatusText = failedLine.Contains("target read-only", StringComparison.OrdinalIgnoreCase)
                ? "This folder is read-only — download the update manually from the release page."
                : "Update didn't finish — see logs\\update.log.";
        }

        // SUSPICION_UPDATE_DISABLE hides everything, including a previously staged update.
        if (IsUpdateDisableEnv())
        {
            SetUpdateState(UpdateState.Disabled);
            return;
        }

        var installDir = Updater.InstallDir();
        if (!Updater.IsReleaseInstall(installDir, out var installed))
        {
            SetUpdateState(UpdateState.Disabled);
            return;
        }
        if (!string.IsNullOrWhiteSpace(installed))
            _updateInstalledVersion = installed;
        _updateCache = Updater.ReadCache(Paths);

        // Previously staged update survives SUSPICION_UPDATE_FEED=off; only DISABLE=1 hides it.
        var staged = Updater.TryLoadStaged(Paths, CurrentUpdateVersion());
        if (staged is not null)
        {
            if (!Updater.IsInstallParentWritable(installDir))
            {
                // The swap helper cannot rename the install folder here; offering "Restart & update" would
                // just close the window and fail, so surface the fallback copy instead.
                UpdateLatestVersion = staged.Version;
                UpdateMessage = "This folder is read-only — download the update manually from the release page.";
                SetUpdateState(UpdateState.Failed);
                return;
            }
            _updateInfo = staged;
            UpdateLatestVersion = staged.Version;
            UpdateBytesReceived = staged.Zip.Size;
            UpdateBytesTotal = staged.Zip.Size;
            UpdateProgress = 1;
            UpdateBytesPerSecond = 0;
            UpdateMessage = "";
            SetUpdateState(UpdateState.Ready);
            return;
        }

        if (Updater.IsDisabledByEnv(out _))
        {
            SetUpdateState(UpdateState.Disabled);
            return;
        }
        SetUpdateState(UpdateState.Idle);
        if (!IsAutoCheckDisabled())
            Shown += (_, _) => _ = AutoCheckUpdatesAfterDelayAsync();
    }

    private static string? LastApplyFailureLine(string logPath)
    {
        try
        {
            if (!File.Exists(logPath))
                return null;
            var lines = File.ReadAllLines(logPath);
            var lastOk = -1;
            var lastFail = -1;
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (line.EndsWith("apply ok", StringComparison.Ordinal))
                    lastOk = i;
                if (line.Contains("apply FAILED", StringComparison.Ordinal))
                    lastFail = i;
            }
            return lastFail > lastOk ? lines[lastFail] : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    private async Task AutoCheckUpdatesAfterDelayAsync()
    {
        await Task.Delay(1500).ConfigureAwait(true);
        if (_updaterClosed || IsDisposed || UpdateState != UpdateState.Idle)
            return;
        if (IsAutoCheckDisabled())
            return;
        await CheckForUpdatesAsync(manual: false).ConfigureAwait(true);
    }

    private void SetUpdateState(UpdateState state)
    {
        if (state is (UpdateState.Available or UpdateState.Downloading or UpdateState.Verifying or UpdateState.Ready or UpdateState.Failed))
            _updateBannerDismissed = false;
        UpdateState = state;
    }

    private void CancelUpdateCheck()
    {
        try { _updateCheckCts?.Cancel(); } catch (ObjectDisposedException) { }
        _updateCheckCts?.Dispose();
        _updateCheckCts = null;
    }

    /// <summary>Top-bar Check updates click (manual=true) or silent startup check (manual=false).</summary>
    internal Task CheckForUpdatesAsync(bool manual = false)
    {
        if (_updaterClosed)
            return Task.CompletedTask;
        if (manual)
        {
            if (UpdateState is not (UpdateState.Idle or UpdateState.UpToDate or UpdateState.Failed))
                return Task.CompletedTask;
        }
        else if (UpdateState != UpdateState.Idle)
        {
            return Task.CompletedTask;
        }
        if (_updateDownloadCts is not null)
            return Task.CompletedTask;
        if (_updateTask is { IsCompleted: false })
            return _updateTask;
        var task = CheckForUpdatesCoreAsync(manual);
        _updateTask = task;
        return task;
    }

    private async Task CheckForUpdatesCoreAsync(bool manual)
    {
        _updateUpToDateTimer.Stop();
        var current = CurrentUpdateVersion();
        var cache = _updateCache;
        var ttl = UpdateCheckTtlMinutes();
        var cacheFresh = cache?.Info is not null && ttl > 0 &&
                         cache.CheckedUtc <= DateTime.UtcNow.AddMinutes(5) &&
                         (DateTime.UtcNow - cache.CheckedUtc) < TimeSpan.FromMinutes(ttl);

        if (!manual && cacheFresh)
        {
            var info = cache!.Info;
            _updateInfo = info;
            if (Updater.IsNewer(info.Version, current))
            {
                UpdateLatestVersion = info.Version;
                UpdateBytesReceived = 0;
                UpdateBytesTotal = info.Zip.Size;
                UpdateBytesPerSecond = 0;
                UpdateProgress = -1;
                UpdateMessage = "";
                SetUpdateState(UpdateState.Available);
            }
            else
            {
                UpdateLatestVersion = "";
                UpdateBytesReceived = 0;
                UpdateBytesTotal = 0;
                UpdateBytesPerSecond = 0;
                UpdateProgress = -1;
                UpdateMessage = "";
                SetUpdateState(UpdateState.Idle);
            }
            _view.Refresh();
            return;
        }

        CancelUpdateCheck();
        _updateCheckCts = new CancellationTokenSource();
        var ct = _updateCheckCts.Token;
        _updateInfo = null;
        UpdateLatestVersion = "";
        UpdateMessage = "";
        UpdateProgress = -1;
        UpdateBytesReceived = 0;
        UpdateBytesTotal = 0;
        UpdateBytesPerSecond = 0;
        SetUpdateState(UpdateState.Checking);
        if (manual)
            StatusText = "Checking for updates...";
        _view.Refresh();

        UpdateCheck check;
        try
        {
            check = await Updater.CheckAsync(current, cache, ct).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            if (_updaterClosed || ct.IsCancellationRequested)
            {
                if (!_updaterClosed && UpdateState == UpdateState.Checking)
                    SetUpdateState(UpdateState.Idle);
                _view.Refresh();
                return;
            }
            check = new UpdateCheck(false, false, null, UpdateState.Failed, "Couldn't reach GitHub — check your connection.", null);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or JsonException or HttpRequestException or NotSupportedException or FormatException or ArgumentException)
        {
            check = new UpdateCheck(false, false, null, UpdateState.Failed,
                ex is FormatException ? ex.Message : "Couldn't reach GitHub — check your connection.", null);
        }

        if (_updaterClosed || ct.IsCancellationRequested)
        {
            _view.Refresh();
            return;
        }

        if (check.Ok && check.Info is not null)
        {
            _updateCache = new UpdateCacheEntry(check.ETag, DateTime.UtcNow, check.Info);
            Updater.WriteCache(Paths, _updateCache);
            _updateInfo = check.Info;
            if (check.Available)
            {
                UpdateLatestVersion = check.Info.Version;
                UpdateBytesReceived = 0;
                UpdateBytesTotal = check.Info.Zip.Size;
                UpdateBytesPerSecond = 0;
                UpdateProgress = -1;
                UpdateMessage = "";
                SetUpdateState(UpdateState.Available);
                if (manual)
                    StatusText = Truncate($"Update {check.Info.Version} is available.", 180);
            }
            else if (manual)
            {
                UpdateLatestVersion = "";
                UpdateBytesReceived = 0;
                UpdateBytesTotal = 0;
                UpdateBytesPerSecond = 0;
                UpdateProgress = -1;
                UpdateMessage = $"You're on the latest version ({current}).";
                SetUpdateState(UpdateState.UpToDate);
                StatusText = Truncate(UpdateMessage, 180);
                _updateUpToDateTimer.Stop();
                _updateUpToDateTimer.Start();
            }
            else
            {
                UpdateLatestVersion = "";
                UpdateBytesReceived = 0;
                UpdateBytesTotal = 0;
                UpdateBytesPerSecond = 0;
                UpdateProgress = -1;
                UpdateMessage = "";
                SetUpdateState(UpdateState.Idle);
            }
        }
        else
        {
            var msg = string.IsNullOrWhiteSpace(check.Message) ? "Couldn't reach GitHub — check your connection." : check.Message;
            UpdateLatestVersion = "";
            UpdateProgress = -1;
            UpdateBytesReceived = 0;
            UpdateBytesTotal = 0;
            UpdateBytesPerSecond = 0;
            UpdateMessage = msg;
            SetUpdateState(UpdateState.Failed);
            if (manual)
                StatusText = Truncate(msg, 180);
        }
        _view.Refresh();
    }

    /// <summary>Banner Download / top-bar Available click: fetch checksum texts, download zip, verify SHA-256 and stage ready.json.</summary>
    internal void StartUpdateDownload()
    {
        if (UpdateState != UpdateState.Available || _updateInfo is null || _updateDownloadCts is not null || _updaterClosed)
            return;
        var info = _updateInfo;
        _updateUpToDateTimer.Stop();
        var cts = new CancellationTokenSource();
        _updateDownloadCts = cts;
        UpdateProgress = info.Zip.Size > 0 ? 0 : -1;
        UpdateBytesReceived = 0;
        UpdateBytesTotal = info.Zip.Size;
        UpdateBytesPerSecond = 0;
        UpdateMessage = "";
        SetUpdateState(UpdateState.Downloading);
        StatusText = Truncate($"Downloading update {info.Version}...", 180);
        _view.Refresh();
        _ = RunUpdateDownloadAsync(info, cts);
    }

    private void OnUpdateDownloadProgress(UpdateProgress p)
    {
        if (_updaterClosed || UpdateState != UpdateState.Downloading)
            return;
        UpdateBytesReceived = p.Received;
        UpdateBytesTotal = p.Total > 0 ? p.Total : (_updateInfo?.Zip.Size ?? 0);
        UpdateBytesPerSecond = p.BytesPerSecond;
        UpdateProgress = UpdateBytesTotal > 0 ? Math.Clamp(p.Received / (double)UpdateBytesTotal, 0d, 1d) : -1d;
        var now = Environment.TickCount64;
        if (now - _updateLastProgressRefresh >= 100)
        {
            _updateLastProgressRefresh = now;
            _view.Refresh();
        }
    }

    private async Task RunUpdateDownloadAsync(UpdateInfo info, CancellationTokenSource cts)
    {
        var ct = cts.Token;
        string zipPath = string.Empty;
        string sumsPath = string.Empty;
        string shaAssetPath = string.Empty;
        var progress = new Progress<UpdateProgress>(OnUpdateDownloadProgress);
        try
        {
            zipPath = Updater.StageZipPath(Paths, info.Version);
            var stageDir = Path.GetDirectoryName(zipPath)!;
            Directory.CreateDirectory(stageDir);

            // Re-check the sibling .sha256 text before spending bandwidth on the zip.
            var shaText = await Updater.DownloadTextAsync(info.ShaAsset, Updater.ShaCapBytes, ct).ConfigureAwait(true);
            ct.ThrowIfCancellationRequested();
            var hex = Updater.ReadSha256Asset(shaText);
            if (!string.Equals(hex, info.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Update checksums disagree — skipped.");

            var sumsText = await Updater.DownloadTextAsync(info.SumsAsset, Updater.SumsCapBytes, ct).ConfigureAwait(true);
            ct.ThrowIfCancellationRequested();
            sumsPath = Path.Combine(stageDir, "SHA256SUMS.txt");
            var shaName = Path.GetFileName(info.ShaAsset.Name);
            if (string.IsNullOrWhiteSpace(shaName) || shaName.IndexOfAny(['/', '\\']) >= 0 || shaName.Contains("..", StringComparison.Ordinal))
                shaName = info.Zip.Name + ".sha256";
            shaAssetPath = Path.Combine(stageDir, shaName);
            File.WriteAllText(sumsPath, sumsText, new UTF8Encoding(false));
            File.WriteAllText(shaAssetPath, shaText, new UTF8Encoding(false));

            await Updater.DownloadAsync(info, zipPath, progress, ct).ConfigureAwait(true);
            ct.ThrowIfCancellationRequested();

            UpdateProgress = -1;
            UpdateBytesPerSecond = 0;
            UpdateMessage = "";
            SetUpdateState(UpdateState.Verifying);
            StatusText = Truncate($"Verifying update {info.Version}...", 180);
            _view.Refresh();

            var ok = await Updater.VerifySha256Async(zipPath, info.Sha256, ct).ConfigureAwait(true);
            ct.ThrowIfCancellationRequested();
            if (!ok)
            {
                Updater.TryDeleteFile(zipPath);
                throw new InvalidOperationException("Update file failed verification — discarded.");
            }

            Updater.WriteReady(Paths, info, sumsPath, shaAssetPath);
            cts.Token.ThrowIfCancellationRequested();

            UpdateProgress = 1;
            UpdateBytesReceived = info.Zip.Size;
            UpdateBytesTotal = info.Zip.Size;
            UpdateBytesPerSecond = 0;
            UpdateMessage = $"Update {info.Version} is ready — restart to install.";
            SetUpdateState(UpdateState.Ready);
            StatusText = Truncate(UpdateMessage, 180);
        }
        catch (OperationCanceledException)
        {
            Updater.TryDeleteFile(zipPath + ".part");
            Updater.TryDeleteFile(zipPath);
            if (!string.IsNullOrEmpty(stageDirOf(zipPath)))
                Updater.TryDeleteFile(Path.Combine(stageDirOf(zipPath)!, "ready.json"));
            if (!_updaterClosed)
            {
                UpdateProgress = info.Zip.Size > 0 ? 0 : -1;
                UpdateBytesReceived = 0;
                UpdateBytesPerSecond = 0;
                UpdateMessage = "";
                SetUpdateState(UpdateState.Available);
                StatusText = Truncate($"Update {info.Version} is available.", 180);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or HttpRequestException or JsonException or NotSupportedException or FormatException or ArgumentException)
        {
            if (string.Equals(ex.Message, "Update file failed verification — discarded.", StringComparison.Ordinal))
            {
                Updater.TryDeleteFile(zipPath + ".part");
                Updater.TryDeleteFile(zipPath);
            }
            if (!_updaterClosed)
            {
                UpdateProgress = -1;
                UpdateBytesPerSecond = 0;
                UpdateMessage = ex.Message;
                SetUpdateState(UpdateState.Failed);
                StatusText = Truncate(ex.Message, 180);
            }
        }
        finally
        {
            if (ReferenceEquals(_updateDownloadCts, cts))
                _updateDownloadCts = null;
            cts.Dispose();
            if (!_updaterClosed)
                _view.Refresh();
        }

        static string? stageDirOf(string path) => string.IsNullOrEmpty(path) ? null : Path.GetDirectoryName(path);
    }

    /// <summary>Banner Cancel click: aborts download/verify; the partial file is deleted and state returns to Available.</summary>
    internal void CancelUpdateDownload()
    {
        if (UpdateState is not (UpdateState.Downloading or UpdateState.Verifying))
            return;
        try { _updateDownloadCts?.Cancel(); } catch (ObjectDisposedException) { }
    }

    /// <summary>Banner Restart &amp; update / top-bar Ready click: spawn the detached helper and close.</summary>
    internal void InstallUpdateAndRestart()
    {
        if (UpdateState != UpdateState.Ready || _updateInfo is null)
            return;
        if (IsRunning || Busy || PreparingShaders)
        {
            StatusText = "Close the game first to install the update.";
            _view.Refresh();
            return;
        }
        var info = _updateInfo;
        var installDir = Updater.InstallDir();
        if (!Updater.IsReleaseInstall(installDir, out _))
        {
            FailUpdateInstall("Updates are disabled.");
            return;
        }
        string zipPath, sumsPath;
        try
        {
            zipPath = Updater.StageZipPath(Paths, info.Version);
            sumsPath = Path.Combine(Path.GetDirectoryName(zipPath)!, "SHA256SUMS.txt");
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or NotSupportedException)
        {
            FailUpdateInstall("Update file failed verification — discarded.");
            return;
        }
        if (!File.Exists(zipPath) || !File.Exists(sumsPath))
        {
            FailUpdateInstall("Update file failed verification — discarded.");
            return;
        }
        if (!Updater.IsInstallParentWritable(installDir))
        {
            FailUpdateInstall("This folder is read-only — download the update manually from the release page.");
            return;
        }
        var logPath = Path.Combine(Paths.LogsDir, "update.log");
        try
        {
            Directory.CreateDirectory(Paths.LogsDir);
            using var helper = Updater.StartApplyHelper(zipPath, sumsPath, info.Sha256, installDir, Environment.ProcessId, true, logPath, Paths);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            FailUpdateInstall("Couldn't start the update helper.");
            return;
        }

        UpdateMessage = "";
        SetUpdateState(UpdateState.Installing);
        StatusText = Truncate($"Installing update {info.Version} — restarting...", 180);
        _view.Refresh();
        Close();
    }

    private void FailUpdateInstall(string message)
    {
        UpdateProgress = -1;
        UpdateBytesPerSecond = 0;
        UpdateMessage = message;
        SetUpdateState(UpdateState.Failed);
        StatusText = Truncate(message, 180);
        _view.Refresh();
    }

    /// <summary>Banner X: hides the banner without changing the state.</summary>
    internal void DismissUpdateBanner()
    {
        _updateBannerDismissed = true;
        _view.Refresh();
    }

    /// <summary>Called from OnFormClosing: stops an in-flight check/download quietly; the helper is left alone.</summary>
    private void OnUpdaterClosing()
    {
        _updaterClosed = true;
        try { _updateUpToDateTimer.Stop(); } catch (ObjectDisposedException) { }
        try { _updateDownloadCts?.Cancel(); } catch (ObjectDisposedException) { }
        try { _updateCheckCts?.Cancel(); } catch (ObjectDisposedException) { }
    }
}
