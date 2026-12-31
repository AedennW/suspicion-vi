using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Suspicion.Launcher;

internal enum ShaderPrepareStage
{
    Idle,
    Seeding,
    Translating,
    Compiling,
    Done,
    Skipped,
    Cancelled,
    Failed,
}

/// <summary>Prepare Shaders backend (design logs\prepare-shaders-design.md §4 rev 2): runs the Classic engine's precompile hidden and reports progress to the main form.</summary>
public sealed partial class MainForm
{
    private Process? _prepareProc;
    private CancellationTokenSource? _prepareCts;
    private string _prepareDetail = string.Empty;
    private string _prepareError = string.Empty;
    private string _prepareStderrLast = string.Empty;
    private string _prepareLastStdout = string.Empty;
    private bool _prepareCancelled;
    private bool _prepareCanceledByClose;
    private bool _prepareSkipped;
    private bool _prepareHasSummary;
    private int _prepSummaryCompiled;
    private int _prepSummaryMade;
    private int _prepSummaryWarm;
    private int _prepSummaryFaulty;
    private double _prepSummaryWall;

    private static readonly Regex PrepareRecipesRx = new(
        @"^precompile: (\d+) recipes listed, (\d+) chosen, (\d+) already compiled, (\d+) to compile, (\d+) without shaders$",
        RegexOptions.Compiled);

    private static readonly Regex PrepareTranslatedRx = new(
        @"^precompile: translated (\d+) of (\d+) shaders",
        RegexOptions.Compiled);

    private static readonly Regex PrepareProgressRx = new(
        @"^precompile: (\d+)/(\d+) compiled, (\d+) made, (\d+) faulty, ([\d.]+)/s$",
        RegexOptions.Compiled);

    private static readonly Regex PrepareSummaryRx = new(
        @"^precompile: compiled=(\d+) made=(\d+) skipped_warm=(\d+) faulty_skipped=(\d+) wall_s=([\d.]+) rate_per_s=([\d.]+)$",
        RegexOptions.Compiled);

    private static readonly Regex PrepareSkippedRx = new(
        @"^precompile: skipped \(no created-pipelines\.bin",
        RegexOptions.Compiled);

    internal bool PreparingShaders { get; private set; }
    internal ShaderPrepareStage PrepareShaderStage { get; private set; } = ShaderPrepareStage.Idle;
    internal double PrepareShaderProgress { get; private set; } = -1;
    internal int PrepareShaderDone { get; private set; }
    internal int PrepareShaderTotal { get; private set; }
    internal int PrepareShaderCompiled { get; private set; }
    internal int PrepareShaderWarm { get; private set; }
    internal double PrepareShaderWallSeconds { get; private set; }
    internal double PrepareShaderRate { get; private set; }
    internal bool PrepareShaderOk { get; private set; }
    internal string PrepareShaderDetail => _prepareDetail;

    /// <summary>Design §4: called by the progress button and OnFormClosing; cancels the run and kills the process tree.</summary>
    internal void CancelPrepareShaders()
    {
        if (!PreparingShaders)
            return;
        _prepareCancelled = true;
        try { _prepareCts?.Cancel(); } catch (ObjectDisposedException) { }
        var proc = _prepareProc;
        if (proc is not null)
            KillPrepareProcess(proc);
    }

    private static void KillPrepareProcess(Process proc)
    {
        try
        {
            if (!proc.HasExited)
                proc.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
        }
    }

    private void ResetPrepareResult()
    {
        PrepareShaderStage = ShaderPrepareStage.Idle;
        PrepareShaderProgress = -1;
        PrepareShaderDone = 0;
        PrepareShaderTotal = 0;
        PrepareShaderCompiled = 0;
        PrepareShaderWarm = 0;
        PrepareShaderWallSeconds = 0;
        PrepareShaderRate = 0;
        PrepareShaderOk = false;
        _prepareDetail = string.Empty;
    }

    private void SafeRefresh()
    {
        if (!IsDisposed && IsHandleCreated)
            _view.Refresh();
    }

    /// <summary>Design §4: shader preparation for Classic and Native — runs the engine's precompile hidden into
    /// each mode's cache dir so pipelines are warmed before the game starts.</summary>
    internal async Task PrepareShadersAsync()
    {
        if (PreparingShaders || Busy || IsRunning)
            return;

        PreparingShaders = true;
        StatusText = "Preparing shaders...";
        PrepareShaderOk = false;
        PrepareShaderDone = 0;
        PrepareShaderTotal = 0;
        PrepareShaderCompiled = 0;
        PrepareShaderWarm = 0;
        PrepareShaderWallSeconds = 0;
        PrepareShaderProgress = -1;
        PrepareShaderRate = 0;
        PrepareShaderStage = ShaderPrepareStage.Idle;
        _prepareCancelled = false;
        _prepareCanceledByClose = false;
        _prepareDetail = string.Empty;
        _prepareError = string.Empty;
        _prepareStderrLast = string.Empty;
        _prepareLastStdout = string.Empty;
        _prepareSkipped = false;
        _prepareHasSummary = false;
        _prepSummaryCompiled = 0;
        _prepSummaryMade = 0;
        _prepSummaryWarm = 0;
        _prepSummaryFaulty = 0;
        _prepSummaryWall = 0;
        _prepareCts?.Dispose();
        _prepareCts = new CancellationTokenSource();
        var timeoutSeconds = PrepareTimeoutSeconds();
        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(_prepareCts.Token, timeoutCts.Token);
        var ct = linkedCts.Token;
        var isNative = LauncherSettings.NormalizeEngineMode(Settings.EngineMode) == "native";
        var cacheDir = isNative ? Paths.NativeCacheDir : Paths.CacheDir;
        SafeRefresh();

        try
        {
            // Seed first when our cache is empty (same call as LaunchAsync); no failure if nothing to seed.
            // Native has no reference-cache seam to seed from yet, so Classic keeps the seeding path.
            if (!isNative && Settings.SeedCache && CacheSeeder.IsCacheEmpty(cacheDir))
            {
                PrepareShaderStage = ShaderPrepareStage.Seeding;
                PrepareShaderProgress = -1;
                StatusText = "Preparing shaders — seeding cache...";
                SafeRefresh();
                var seedResult = await Task.Run(() => CacheSeeder.SeedIfNeeded(Paths, true, msg =>
                {
                    if (IsDisposed)
                        return;
                    try
                    {
                        BeginInvoke(() =>
                        {
                            if (IsDisposed)
                                return;
                            _prepareDetail = msg;
                            StatusText = Truncate("Preparing shaders — " + msg, 180);
                            SafeRefresh();
                        });
                    }
                    catch (InvalidOperationException)
                    {
                    }
                }));
                if (!string.IsNullOrWhiteSpace(seedResult.Detail))
                {
                    _logLines.Insert(0, seedResult.Detail);
                    if (_logLines.Count > 400)
                        _logLines.RemoveAt(_logLines.Count - 1);
                }
                if (ct.IsCancellationRequested)
                    throw new OperationCanceledException(ct);
            }

            var engineExe = Engine.ResolveEngineExe();
            if (!File.Exists(engineExe))
            {
                FailPrepareShaders("Engine executable not found: " + engineExe);
                return;
            }

            // Test-only deterministic stub seam; never starts a child process.
            var stub = (Environment.GetEnvironmentVariable("SUSPICION_PRECOMPILE_STUB") ?? string.Empty).Trim().ToLowerInvariant();
            switch (stub)
            {
                case "skip":
                    await Task.Delay(150, ct);
                    ApplyPrepareSkipped();
                    return;
                case "done":
                    PrepareShaderStage = ShaderPrepareStage.Compiling;
                    PrepareShaderTotal = 12;
                    PrepareShaderRate = 2.5;
                    foreach (var tick in new[] { 4, 8, 12 })
                    {
                        await Task.Delay(120, ct);
                        PrepareShaderDone = tick;
                        PrepareShaderProgress = tick / 12.0;
                        StatusText = Truncate(FormattableString.Invariant($"Preparing shaders — compiling pipelines {tick}/12 ({PrepareShaderRate:0.0}/s)"), 180);
                        SafeRefresh();
                    }
                    ApplyPrepareSummary(12, 12, 0, 0, 0.8, PrepareShaderRate);
                    return;
                case "fail":
                    await Task.Delay(120, ct);
                    FailPrepareShaders("precompile: stub failure");
                    return;
                case "hang":
                    PrepareShaderStage = ShaderPrepareStage.Translating;
                    PrepareShaderProgress = -1;
                    StatusText = "Preparing shaders — translating shaders...";
                    SafeRefresh();
                    await Task.Delay(Timeout.Infinite, ct);
                    return;
            }

            if (ct.IsCancellationRequested)
                throw new OperationCanceledException(ct);

            PrepareShaderStage = ShaderPrepareStage.Translating;
            PrepareShaderProgress = -1;
            StatusText = "Preparing shaders — translating shaders...";
            SafeRefresh();

            if (!Directory.Exists(cacheDir))
                Directory.CreateDirectory(cacheDir);

            var psi = new ProcessStartInfo
            {
                FileName = engineExe,
                WorkingDirectory = Path.GetDirectoryName(engineExe)!,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            psi.ArgumentList.Add("precompile");
            psi.ArgumentList.Add("--cache-dir");
            psi.ArgumentList.Add(cacheDir);
            psi.ArgumentList.Add("--skip-missing-catalog");
            var settingsIni = Path.Combine(Paths.DataDir, "7952987A", "settings.ini");
            if (File.Exists(settingsIni))
            {
                psi.ArgumentList.Add("--settings");
                psi.ArgumentList.Add(settingsIni);
            }

            var toml = CustomActive ? EffectiveToml : CurrentPreset.Toml;
            var noMods = !Settings.ModsEnabled;
            var env = Engine.BuildClassicEnvironment(toml, noMods);
            if (isNative)
                env["SUSPECT_CACHE_DIR"] = cacheDir;
            psi.Environment.Clear();
            foreach (var (k, v) in env)
                psi.Environment[k] = v;

            using var proc = new Process { StartInfo = psi };
            if (!proc.Start())
            {
                FailPrepareShaders("Failed to start " + Path.GetFileName(engineExe) + ".");
                return;
            }
            _prepareProc = proc;
            using var registration = ct.Register(() => KillPrepareProcess(proc));

            var stdoutTask = ReadPrepareStreamAsync(proc.StandardOutput, isError: false);
            var stderrTask = ReadPrepareStreamAsync(proc.StandardError, isError: true);
            await proc.WaitForExitAsync(ct);
            await Task.WhenAll(stdoutTask, stderrTask);

            if (ct.IsCancellationRequested || _prepareCancelled)
            {
                FinishPrepareCancelled(timeoutCts.IsCancellationRequested, timeoutSeconds);
                return;
            }

            if (proc.ExitCode == 0)
            {
                if (_prepareSkipped)
                {
                    ApplyPrepareSkipped();
                }
                else if (_prepareHasSummary)
                {
                    ApplyPrepareSummary(_prepSummaryCompiled, _prepSummaryMade, _prepSummaryWarm, _prepSummaryFaulty, _prepSummaryWall, PrepareShaderRate);
                }
                else
                {
                    PrepareShaderCompiled = 0;
                    PrepareShaderWarm = 0;
                    PrepareShaderStage = ShaderPrepareStage.Done;
                    PrepareShaderOk = true;
                    PrepareShaderProgress = 1;
                    StatusText = "Shaders prepared.";
                    SafeRefresh();
                }
                return;
            }

            var detail = !string.IsNullOrWhiteSpace(_prepareError)
                ? _prepareError
                : !string.IsNullOrWhiteSpace(_prepareStderrLast)
                    ? _prepareStderrLast
                    : !string.IsNullOrWhiteSpace(_prepareLastStdout)
                        ? _prepareLastStdout
                        : "precompile exit code " + proc.ExitCode;
            FailPrepareShaders(MapPrepareError(detail));
        }
        catch (OperationCanceledException)
        {
            FinishPrepareCancelled(timeoutCts.IsCancellationRequested, timeoutSeconds);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            if (_prepareCancelled || _prepareCanceledByClose || IsDisposed)
                FinishPrepareCancelled(timeoutCts.IsCancellationRequested, timeoutSeconds);
            else
                FailPrepareShaders(ex.Message);
        }
        finally
        {
            _prepareProc = null;
            var cts = _prepareCts;
            _prepareCts = null;
            try { cts?.Dispose(); } catch (ObjectDisposedException) { }
            PreparingShaders = false;
            SafeRefresh();
        }
    }

    private void FinishPrepareCancelled(bool timedOut, int timeoutSeconds)
    {
        // Timeout wins over cancel so an expired guard is never reported as a user cancel.
        if (timedOut && !_prepareCanceledByClose && !IsDisposed)
        {
            FailPrepareShaders(FormattableString.Invariant($"timed out after {timeoutSeconds} s."));
            return;
        }
        PrepareShaderStage = ShaderPrepareStage.Cancelled;
        PrepareShaderOk = false;
        PrepareShaderProgress = -1;
        if (_prepareCanceledByClose || IsDisposed)
            return;
        StatusText = "Prepare Shaders cancelled — run again to resume.";
        SafeRefresh();
    }

    private static string MapPrepareError(string detail)
    {
        if (detail.Contains("another precompile is running", StringComparison.OrdinalIgnoreCase))
            return "Another shader preparation is already running.";
        if (detail.Contains("is in use by another process", StringComparison.OrdinalIgnoreCase))
            return "The pipeline cache is in use by a running game — close it and try again.";
        return detail;
    }

    private static int PrepareTimeoutSeconds()
    {
        var raw = Environment.GetEnvironmentVariable("SUSPICION_PRECOMPILE_TIMEOUT_S");
        if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds) && seconds >= 1 && seconds <= 86400)
            return seconds;
        return 1800;
    }

    private async Task ReadPrepareStreamAsync(StreamReader reader, bool isError)
    {
        try
        {
            while (true)
            {
                var line = await reader.ReadLineAsync();
                if (line is null)
                    break;
                line = line.TrimEnd('\r');
                if (line.Length == 0)
                    continue;
                if (isError)
                {
                    var err = line.Trim();
                    if (err.StartsWith("Error:", StringComparison.OrdinalIgnoreCase))
                        _prepareError = err["Error:".Length..].Trim();
                    else
                        _prepareStderrLast = err;
                    _prepareDetail = err;
                    continue;
                }
                var text = line.Trim();
                if (!text.StartsWith("precompile:", StringComparison.Ordinal))
                    continue;
                _prepareLastStdout = text;
                ApplyPrecompileLine(text);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
        {
        }
    }

    /// <summary>Parses the engine's precompile stdout lines (formats from precompile.rs, design §4).</summary>
    private void ApplyPrecompileLine(string line)
    {
        var text = line.Trim();
        if (text.Length == 0)
            return;

        var recipes = PrepareRecipesRx.Match(text);
        if (recipes.Success)
        {
            var toCompile = int.Parse(recipes.Groups[4].Value, CultureInfo.InvariantCulture);
            PrepareShaderTotal = toCompile;
            PrepareShaderDone = 0;
            PrepareShaderProgress = toCompile > 0 ? 0 : -1;
            PrepareShaderStage = ShaderPrepareStage.Compiling;
            StatusText = "Preparing shaders — starting pipeline workers...";
            _prepareDetail = text;
            SafeRefresh();
            return;
        }

        if (PrepareTranslatedRx.IsMatch(text))
        {
            PrepareShaderStage = ShaderPrepareStage.Compiling;
            if (PrepareShaderTotal > 0)
                PrepareShaderProgress = 0;
            StatusText = "Preparing shaders — compiling pipelines...";
            _prepareDetail = text;
            SafeRefresh();
            return;
        }

        var progress = PrepareProgressRx.Match(text);
        if (progress.Success)
        {
            var done = int.Parse(progress.Groups[1].Value, CultureInfo.InvariantCulture);
            var total = Math.Max(int.Parse(progress.Groups[2].Value, CultureInfo.InvariantCulture), 1);
            var rate = double.TryParse(progress.Groups[5].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var r) ? r : 0;
            PrepareShaderDone = done;
            PrepareShaderTotal = total;
            PrepareShaderProgress = Math.Clamp(done / (double)total, 0, 1);
            PrepareShaderRate = rate;
            PrepareShaderStage = ShaderPrepareStage.Compiling;
            StatusText = Truncate(rate > 0
                ? FormattableString.Invariant($"Preparing shaders — compiling pipelines {done}/{total} ({rate:0.0}/s)")
                : FormattableString.Invariant($"Preparing shaders — compiling pipelines {done}/{total}"), 180);
            _prepareDetail = text;
            SafeRefresh();
            return;
        }

        var summary = PrepareSummaryRx.Match(text);
        if (summary.Success)
        {
            _prepareHasSummary = true;
            _prepSummaryCompiled = int.Parse(summary.Groups[1].Value, CultureInfo.InvariantCulture);
            _prepSummaryMade = int.Parse(summary.Groups[2].Value, CultureInfo.InvariantCulture);
            _prepSummaryWarm = int.Parse(summary.Groups[3].Value, CultureInfo.InvariantCulture);
            _prepSummaryFaulty = int.Parse(summary.Groups[4].Value, CultureInfo.InvariantCulture);
            _prepSummaryWall = double.TryParse(summary.Groups[5].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var wall) ? wall : 0;
            var rate = double.TryParse(summary.Groups[6].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var sr) ? sr : 0;
            PrepareShaderCompiled = _prepSummaryCompiled;
            PrepareShaderWarm = _prepSummaryWarm;
            PrepareShaderWallSeconds = _prepSummaryWall;
            if (rate > 0)
                PrepareShaderRate = rate;
            _prepareDetail = text;
            return;
        }

        if (PrepareSkippedRx.IsMatch(text))
        {
            _prepareSkipped = true;
            _prepareDetail = text;
            return;
        }

        _prepareDetail = text;
    }

    private void ApplyPrepareSummary(int compiled, int made, int warm, int faulty, double wallSeconds, double rate)
    {
        PrepareShaderCompiled = compiled;
        PrepareShaderWarm = warm;
        PrepareShaderWallSeconds = wallSeconds;
        if (rate > 0)
            PrepareShaderRate = rate;
        PrepareShaderDone = Math.Max(PrepareShaderDone, compiled);
        if (PrepareShaderTotal <= 0)
            PrepareShaderTotal = compiled + warm;
        PrepareShaderProgress = 1;
        PrepareShaderStage = ShaderPrepareStage.Done;
        PrepareShaderOk = true;
        var status = compiled == 0 && warm > 0
            ? FormattableString.Invariant($"Shaders already prepared — {warm} pipelines warm.")
            : compiled == 0
                ? "Nothing to prepare — no pipelines pending."
                : FormattableString.Invariant($"Shaders prepared — {compiled} pipelines in {wallSeconds:0.0}s.");
        if (faulty > 0)
            status += FormattableString.Invariant($" ({faulty} faulty skipped)");
        StatusText = status;
        SafeRefresh();
    }

    private void ApplyPrepareSkipped()
    {
        PrepareShaderStage = ShaderPrepareStage.Skipped;
        PrepareShaderOk = true;
        PrepareShaderProgress = 1;
        StatusText = "Shaders not prepared — no pipeline catalog yet; the game builds it on first launch.";
        SafeRefresh();
    }

    private void FailPrepareShaders(string detail)
    {
        detail = (detail ?? string.Empty).Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).Trim();
        if (detail.Length == 0)
            detail = "unknown error";
        PrepareShaderStage = ShaderPrepareStage.Failed;
        PrepareShaderOk = false;
        PrepareShaderProgress = -1;
        StatusText = Truncate("Prepare Shaders failed — " + detail, 180);
        SafeRefresh();
    }
}
