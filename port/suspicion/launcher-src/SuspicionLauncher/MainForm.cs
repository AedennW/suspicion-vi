using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Suspicion.Launcher;

/// <summary>Borderless host window: owns launcher state, timers and actions; the ShellView draws and routes clicks.</summary>
public sealed partial class MainForm : Form
{
    private readonly ShellView _view;
    // 8 ms against a 1 ms multimedia timer gives a steady ~120 Hz animation pass; real dt comes from the clock.
    private readonly System.Windows.Forms.Timer _animTimer = new() { Interval = 8 };
    private readonly System.Windows.Forms.Timer _logicTimer = new() { Interval = 500 };
    private long _lastAnimStamp;

    // ---- state exposed to the view ----
    internal LauncherPaths Paths { get; }
    internal LauncherSettings Settings { get; private set; }
    internal EngineLauncher Engine { get; }
    public LauncherMusic Music { get; }
    internal ShellView View => _view;
    internal ModsManager Mods { get; }
    internal HardwareReport? Hardware { get; private set; }
    internal bool HardwareBusy { get; private set; }
    internal ShaderHeap.State HeapState { get; private set; } = ShaderHeap.State.Unknown;
    internal string HeapMessage { get; private set; } = "Not checked yet.";
    internal bool HeapBusy { get; private set; }
    internal bool Busy { get; private set; }
    internal string StatusText { get; private set; } = "Ready.";
    internal string? Toast { get; private set; }
    internal bool IsRunning => _nativeSession || _process is { HasExited: false };
    internal bool NativeSession => _nativeSession;
    internal int? RunningPid => _nativeRuntime is { HasExited: false } rt ? rt.Id : _process is { HasExited: false } p ? p.Id : null;
    internal TimeSpan Elapsed => _startedUtc is { } t ? DateTime.UtcNow - t : TimeSpan.Zero;
    internal string? ProgressMessage { get; private set; }
    internal DetailedFrameStats? Detailed { get; private set; }
    internal FrameSummary? LiveFrames { get; private set; }
    internal string? ActiveLogPath { get; private set; }
    internal IReadOnlyList<string> LogTail => _logLines;
    internal PreflightReport? Preflight { get; private set; }
    internal SessionSummary SessionStats { get; private set; } = null!;
    internal string LogDigestText { get; private set; } = "Log: no log loaded";
    internal LogDigestResult? LogDigestResult { get; private set; }
    internal string SettingsBackupStatus { get; private set; } = "No backups yet.";
    internal bool RestoreArmed => _restoreArmUntil != default && DateTime.UtcNow < _restoreArmUntil;
    internal bool HasSettingsBackups => NewestSettingsBackup() is not null;
    internal bool EditorOpen => _view.EditorOpen;
    internal string EditorMessage { get; private set; } = string.Empty;
    internal string? CustomTomlText => _customText;
    internal void ClearEditorMessage() => EditorMessage = string.Empty;

    private Process? _process;
    private LaunchPlan? _plan;
    private bool _nativeSession;
private bool _nativeHost;
    private Process? _nativeRuntime;
    private DateTime? _nativeStarterExitUtc;
    private int _nativeStarterExitCode;
    private DateTime? _nativeRestartDeadline;
    private int _nativeLastExitCode;
    private bool _nativeStopRequested;
    private CancellationTokenSource? _nativeFrameTap;
    private DateTime? _startedUtc;
    private DateTime? _benchmarkUntil;
    private bool _benchmarkFinishing;
    internal bool BenchmarkActive { get; private set; }
    internal string? BenchmarkSummary { get; private set; }
    private int _benchmarkTotalSeconds;
    private string? _customText;
    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _logLines = [];
    private long _logOffset;
    private string _logCarry = string.Empty;
    private string? _toastHold;
    private DateTime _toastUntil;
    private int _musicPollTicks;
    private int _externalGameHits;
    private bool _externalGameOpen;
    private DateTime _restoreArmUntil;
    private const int MaxSettingsBackups = 10;
    private static readonly TimeSpan RestoreArmWindow = TimeSpan.FromSeconds(5);

    public MainForm()
    {
        Paths = LauncherPaths.Create();
        Settings = LauncherSettings.Load(Paths);
        Paths.EnsureDirectories();
        Engine = new EngineLauncher(Paths);

        FormBorderStyle = FormBorderStyle.None;
        Text = $"{Brand.WindowTitle} Launcher";
        BackColor = Brand.Void;
        Size = new Size(1360, 880);
        MinimumSize = new Size(1240, 850);
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;
        try
        {
            using var iconStream = typeof(MainForm).Assembly.GetManifestResourceStream("SuspicionLauncher.app.ico");
            Icon = iconStream is not null
                ? new Icon(iconStream, 256, 256)
                : Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or System.ComponentModel.Win32Exception) { }

        LoadCustomText();
        RebuildValues();
        _view = new ShellView(this) { Dock = DockStyle.Fill };
        Controls.Add(_view);
        Mods = new ModsManager(Paths);
        Music = new LauncherMusic(Paths, Settings, this);
        Music.Changed += () =>
        {
            if (!IsDisposed)
                _view.Refresh();
        };
        Music.Failed += message => Notify(message, 5);
        SessionStats = SessionLog.Summarize(Paths);
        RefreshPreflight();
        InitUpdater();
        SettingsBackupStatus = NewestSettingsBackup() is { } latest ? $"Latest backup: {Path.GetFileName(latest)}" : "No backups yet.";

        _animTimer.Tick += (_, _) =>
        {
            var now = Stopwatch.GetTimestamp();
            var dt = _lastAnimStamp == 0 ? 0.016f : (float)Math.Clamp((now - _lastAnimStamp) / (double)Stopwatch.Frequency, 0.004, 0.05);
            _lastAnimStamp = now;
            if (WindowState != FormWindowState.Minimized && _view.Visible && _view.Animate(dt))
                _view.Invalidate();
            if (_toastHold is not null && DateTime.UtcNow > _toastUntil)
            {
                _toastHold = null;
                _view.Refresh();
            }
        };
        _lastAnimStamp = Stopwatch.GetTimestamp();
        _animTimer.Start();

        _logicTimer.Tick += (_, _) => Poll();
        _logicTimer.Start();

        Shown += (_, _) =>
        {
            RefreshHardware();
            _ = CheckHeapAsync();
            Poll();
            if (Music.AutoStart && Music.Source == MusicSourceKind.Local && Music.HasSong && !Music.GameOpen)
                Music.Play();
        };
    }

    // ---------- window chrome ----------
    internal void RequestClose() => Close();
    internal void RequestMinimize() => WindowState = FormWindowState.Minimized;
    internal bool Maximized => WindowState == FormWindowState.Maximized;

    internal void ToggleMaximize()
    {
        WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        _view.Refresh();
    }

    internal void BeginWindowDrag()
    {
        ReleaseCapture();
        SendMessage(Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero);
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Cancels an in-flight update check/download quietly; an apply already handed to the helper is left alone.
        OnUpdaterClosing();
        // Closing kills any in-flight precompile child tree before the window exits (quiet cancel, no status repaint).
        _prepareCanceledByClose = true;
        CancelPrepareShaders();
        // Design §3: closing the launcher stops a Native session (runtime tree + starter tree while building) before
        // the window exits. Classic close behavior is unchanged.
        if (_plan is { EngineMode: "native" } nativePlan)
        {
            _nativeStopRequested = true;
            var starter = _process;
            try { EngineLauncher.StopNative(nativePlan, starter); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException or IOException)
            {
            }
        }
        SaveSettings();
        base.OnFormClosing(e);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        timeBeginPeriod(1);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _animTimer.Stop();
        _logicTimer.Stop();
        timeEndPeriod(1);
        Music.Dispose();
        base.OnFormClosed(e);
    }

    [DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint uPeriod);

    [DllImport("winmm.dll")]
    private static extern uint timeEndPeriod(uint uPeriod);

    protected override void WndProc(ref Message m)
    {
        const int WmAppCommand = 0x0319;
        if (m.Msg == WmAppCommand && !Music.GameOpen)
        {
            var command = (int)((long)m.LParam >> 16) & 0x0FFF;
            switch (command)
            {
                case 14: // APPCOMMAND_MEDIA_PLAY_PAUSE
                    Music.Toggle();
                    m.Result = (IntPtr)1;
                    return;
                case 46: // APPCOMMAND_MEDIA_PLAY
                    Music.Play();
                    m.Result = (IntPtr)1;
                    return;
                case 13: // APPCOMMAND_MEDIA_STOP
                case 47: // APPCOMMAND_MEDIA_PAUSE
                    Music.Pause();
                    m.Result = (IntPtr)1;
                    return;
            }
        }
        base.WndProc(ref m);
    }

    // ---------- music ----------
    internal void MusicChoose()
    {
        var kinds = string.Join(";", LauncherMusic.Kinds.Select(k => "*." + k));
        using var dlg = new OpenFileDialog
        {
            Title = "Choose a song",
            Filter = $"Audio files ({string.Join(", ", LauncherMusic.Kinds.Select(k => "*." + k))})|{kinds}|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false,
        };
        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;
        var error = Music.Choose(dlg.FileName);
        if (error is not null)
        {
            Notify(error, 5);
            return;
        }
        SaveSettings();
        if (!Music.GameOpen)
            Music.Play();
        _view.Refresh();
    }

    internal void MusicRemove()
    {
        Music.Remove();
        SaveSettings();
        _view.Refresh();
    }

    // ---------- mods ----------
    internal void ModsAddFiles()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "Add a mod",
            Filter = "Mod files (*.zip;*.7z;*.rar;*.dll;*.asi;*.pak;*.ucas;*.utoc)|*.zip;*.7z;*.rar;*.dll;*.asi;*.pak;*.ucas;*.utoc|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = true,
        };
        if (dlg.ShowDialog(this) == DialogResult.OK)
            _view.AddModsPaths(dlg.FileNames);
    }

    internal void ModsAddFolder()
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = "Choose a mod folder",
            ShowNewFolderButton = false,
        };
        if (dlg.ShowDialog(this) == DialogResult.OK)
            _view.AddModsPaths([dlg.SelectedPath]);
    }

    internal bool ConfirmModRemove(string name, string detail)
    {
        return MessageBox.Show(this, $"Remove {name} from the mods folder?\n\n{detail}",
            Brand.WindowTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && _view.MusicBoxOpen)
        {
            // Escape while an inline field is focused restores that field; a second Escape closes the box (§1.4).
            if (_view.MusicTextEditing)
            {
                _view.CancelMusicFieldEdit();
                return true;
            }
            _view.CloseMusicBox();
            return true;
        }
        if (keyData >= (Keys.Control | Keys.D1) && keyData <= (Keys.Control | Keys.D8))
        {
            var index = (int)(keyData & Keys.KeyCode) - (int)Keys.D1;
            if (index >= 0 && index < Pages.All.Count)
            {
                _view.CloseEditorIfOpen();
                _view.SetPage(Pages.All[index]);
                return true;
            }
        }
        if (keyData == (Keys.Control | Keys.Tab) || keyData == (Keys.Control | Keys.PageDown))
        {
            var i = Pages.All.ToList().IndexOf(_view.Page);
            _view.SetPage(Pages.All[(i + 1) % Pages.All.Count]);
            return true;
        }
        if (keyData == (Keys.Control | Keys.Shift | Keys.Tab) || keyData == (Keys.Control | Keys.PageUp))
        {
            var i = Pages.All.ToList().IndexOf(_view.Page);
            _view.SetPage(Pages.All[(i - 1 + Pages.All.Count) % Pages.All.Count]);
            return true;
        }
        if (keyData == (Keys.Control | Keys.F5))
        {
            RefreshHardware();
            _ = CheckHeapAsync();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    internal void SaveSettings()
    {
        try { Settings.Save(Paths); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Launcher-wide frame generation toggle: Native writes frame_generation=2x (+ frame_generator) into its
    /// settings.ini and the startup env at Play; Classic applies fg_backend=dlss_ngx / fg_multiplier=2x to the
    /// in-memory effective TOML. Persisted in config\launcher.json.
    /// </summary>
    internal void ToggleFrameGen()
    {
        if (Busy || IsRunning || PreparingShaders)
            return;
        Settings.FrameGenEnabled = !Settings.FrameGenEnabled;
        SaveSettings();
        _view.Refresh();
    }

    internal void OnPageShown(string page)
    {
        RefreshPreflight();
        if (page == Pages.Home)
            RefreshSessions();
        if (page == Pages.Diagnostics)
            RefreshLogDigest(ActiveLogPath);
    }

    internal void RefreshPreflight()
    {
        try { Preflight = Suspicion.Launcher.Preflight.Run(Paths, Settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
    }

    internal void RefreshSessions() => SessionStats = SessionLog.Summarize(Paths);

    internal void RefreshLogDigest(string? path)
    {
        LogDigestResult? result = null;
        if (!string.IsNullOrWhiteSpace(path))
        {
            try
            {
                if (File.Exists(path) && new FileInfo(path).Length > 0)
                    result = LogDigest.BuildFromFile(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        LogDigestResult = result;
        LogDigestText = LogDigest.FormatLine(result, result is not null);
    }

    private bool BlockedByPreflight()
    {
        RefreshPreflight();
        if (Preflight is not { Blockers: > 0 } report)
            return false;
        var blockers = report.Items.Where(i => !i.Ok && i.Blocking).Select(i => $"{i.Id}: {i.Detail}");
        StatusText = Truncate("Preflight blocked — " + string.Join("; ", blockers), 180);
        _view.Refresh();
        return true;
    }

    internal bool TryWriteSettings(LauncherSettings settings, out string error)
    {
        error = string.Empty;
        try
        {
            Directory.CreateDirectory(Paths.ConfigDir);
            var tmp = Paths.SettingsFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(settings, LauncherSettings.JsonOptions));
            File.Move(tmp, Paths.SettingsFile, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            error = ex.Message;
            return false;
        }
    }

    private List<string> SettingsBackupFiles()
    {
        var list = new List<string>();
        try
        {
            if (!Directory.Exists(Paths.SettingsBackupsDir))
                return list;
            list.AddRange(Directory.GetFiles(Paths.SettingsBackupsDir, "launcher-*.json")
                .OrderByDescending(Path.GetFileName, StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return list;
    }

    private string? NewestSettingsBackup() => SettingsBackupFiles().FirstOrDefault();

    /// <summary>Persists Settings, then copies launcher.json into config\backups and keeps the newest 10.</summary>
    internal bool BackupSettings()
    {
        if (!TryWriteSettings(Settings, out var error))
        {
            SettingsBackupStatus = "Backup failed: " + error;
            _view.Refresh();
            return false;
        }
        try
        {
            Directory.CreateDirectory(Paths.SettingsBackupsDir);
            var stem = "launcher-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            var name = stem + ".json";
            for (var n = 2; File.Exists(Path.Combine(Paths.SettingsBackupsDir, name)); n++)
                name = $"{stem}-{n}.json";
            var dest = Path.Combine(Paths.SettingsBackupsDir, name);
            File.Copy(Paths.SettingsFile, dest, overwrite: false);
            foreach (var old in SettingsBackupFiles().Skip(MaxSettingsBackups))
            {
                try { File.Delete(old); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            SettingsBackupStatus = $"Backed up to {name}.";
            _view.Refresh();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SettingsBackupStatus = "Backup failed: " + ex.Message;
            _view.Refresh();
            return false;
        }
    }

    /// <summary>First click arms for 5 s; the second click inside the window restores the newest valid backup.</summary>
    internal void RestoreOrArmSettingsBackup()
    {
        if (RestoreArmed)
        {
            _restoreArmUntil = default;
            RestoreLastSettingsBackup();
            return;
        }
        var newest = NewestSettingsBackup();
        if (newest is null)
        {
            SettingsBackupStatus = "No backups to restore.";
            _view.Refresh();
            return;
        }
        _restoreArmUntil = DateTime.UtcNow.Add(RestoreArmWindow);
        SettingsBackupStatus = $"Click again to restore {Path.GetFileName(newest)}";
        _view.Refresh();
    }

    internal bool RestoreLastSettingsBackup()
    {
        _restoreArmUntil = default;
        var files = SettingsBackupFiles();
        if (files.Count == 0)
        {
            SettingsBackupStatus = "No backups to restore.";
            _view.Refresh();
            return false;
        }
        LauncherSettings? restored = null;
        string? chosen = null;
        foreach (var file in files)
        {
            try
            {
                var candidate = LauncherSettings.ReadSettingsFile(file);
                if (candidate is null)
                    continue;
                restored = candidate;
                chosen = Path.GetFileName(file);
                break;
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
            {
                // Corrupt newest backup: keep walking older files.
            }
        }
        if (restored is null)
        {
            SettingsBackupStatus = "No valid backup to restore.";
            _view.Refresh();
            return false;
        }
        // The backup's own LastPage is stale; write the page the user is on so disk and memory match.
        restored.LastPage = _view.Page;
        if (!TryWriteSettings(restored, out var error))
        {
            SettingsBackupStatus = "Restore failed: " + error;
            _view.Refresh();
            return false;
        }
        Settings = restored;
        _customText = null;
        LoadCustomText();
        RebuildValues();
        Mods.Reload();
        Music.RebindSettings(Settings);
        _view.SyncAfterSettingsRestore();
        SettingsBackupStatus = $"Restored {chosen}.";
        _view.Refresh();
        return true;
    }

    internal void ReportError(string message)
    {
        StatusText = "Error: " + message.Replace("\r\n", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
        MessageBox.Show(this, message, Brand.WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        _view.Refresh();
    }

    internal void Notify(string message, double seconds = 3.5)
    {
        Toast = message;
        _toastHold = message;
        _toastUntil = DateTime.UtcNow.AddSeconds(seconds);
        _view.Refresh();
    }

    // ---------- profile / TOML state ----------
    internal PresetInfo CurrentPreset => PresetCatalog.Get(Settings.Preset);

    internal bool CustomActive => Settings.UseCustomConfig && _customText is not null && !CustomToml.SameAs(_customText, CurrentPreset.Toml);

    internal string EffectiveToml
    {
        get
        {
            EnsureCustomLoaded();
            return CustomActive && _customText is not null ? _customText : CurrentPreset.Toml;
        }
    }

    private void EnsureCustomLoaded()
    {
        if (_customText is null && Settings.UseCustomConfig && File.Exists(Paths.CustomConfigFile))
        {
            try { _customText = File.ReadAllText(Paths.CustomConfigFile); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _customText = null; }
        }
    }

    private void LoadCustomText()
    {
        try
        {
            if (Settings.UseCustomConfig && File.Exists(Paths.CustomConfigFile))
                _customText = File.ReadAllText(Paths.CustomConfigFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _customText = null;
            Settings.UseCustomConfig = false;
        }
        if (_customText is not null && !CustomToml.SameAs(_customText, CurrentPreset.Toml) && CustomToml.Validate(_customText, out _, out _))
            Settings.UseCustomConfig = true;
        else if (_customText is not null && CustomToml.SameAs(_customText, CurrentPreset.Toml))
            Settings.UseCustomConfig = false;
    }

    internal string Val(string section, string key)
    {
        var k = section + "." + key;
        if (_values.Count == 0)
            RebuildValues();
        return _values.TryGetValue(k, out var v) ? v : string.Empty;
    }

    internal bool ValBool(string section, string key, bool fallback = false)
    {
        var v = Val(section, key);
        return v.Length == 0 ? fallback : v is "true" or "1" or "on";
    }

    internal int ValInt(string section, string key, int fallback)
    {
        var v = Val(section, key);
        return int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : fallback;
    }

    private void RebuildValues()
    {
        _values.Clear();
        var toml = EffectiveToml;
        var section = string.Empty;
        foreach (var raw in toml.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                section = line[1..^1].Trim();
                continue;
            }
            var eq = line.IndexOf('=');
            if (eq <= 0)
                continue;
            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();
            if (value.Length >= 2 && value.StartsWith('"') && value.EndsWith('"'))
                value = value[1..^1];
            _values[$"{section}.{key}"] = value;
        }
    }

    /// <summary>Applies one edited value to the custom profile (creating it on first edit) and persists it.</summary>
    internal void EditSetting(string section, string key, string literal)
    {
        EnsureCustomLoaded();
        var baseText = EffectiveToml;
        _customText = CustomToml.Set(baseText, section, key, literal);
        PersistCustom();
    }

    /// <summary>Applies several edits as one custom-profile write (used by the Models blends).</summary>
    internal void ApplySettingEdits(IReadOnlyList<(string Section, string Key, string Literal)> edits)
    {
        if (edits.Count == 0)
            return;
        EnsureCustomLoaded();
        var text = EffectiveToml;
        foreach (var (section, key, literal) in edits)
            text = CustomToml.Set(text, section, key, literal);
        _customText = text;
        PersistCustom();
    }

    private void PersistCustom()
    {
        if (_customText is null)
            return;
        try
        {
            EngineLauncher.WriteConfigText(_customText, Paths.CustomConfigFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ReportError("Could not write custom profile: " + ex.Message);
            return;
        }
        Settings.UseCustomConfig = !CustomToml.SameAs(_customText, CurrentPreset.Toml);
        if (!Settings.UseCustomConfig)
        {
            _customText = null;
            try { File.Delete(Paths.CustomConfigFile); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        SaveSettings();
        RebuildValues();
        _view.Refresh();
    }

    internal void ResetCustom()
    {
        _customText = null;
        Settings.UseCustomConfig = false;
        try { if (File.Exists(Paths.CustomConfigFile)) File.Delete(Paths.CustomConfigFile); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        SaveSettings();
        RebuildValues();
        Notify("Profile reset to " + CurrentPreset.Name.Split(' ')[0]);
        _view.Refresh();
    }

    internal (bool Ok, string Message) ApplyTomlText(string text)
    {
        if (!CustomToml.Validate(text, out var error, out var warnings))
        {
            EditorMessage = "Not saved: " + error;
            _view.Refresh();
            return (false, EditorMessage);
        }
        EnsureCustomLoaded();
        var baseText = EffectiveToml;
        _customText = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        if (_customText.Length > 0 && _customText[^1] != '\n')
            _customText += "\n";
        PersistCustom();
        var warn = warnings.Count > 0 ? "  Warnings: " + string.Join(" ", warnings) : string.Empty;
        EditorMessage = (Settings.UseCustomConfig ? "Saved config\\custom.toml." : "Matches the preset - custom profile not needed.") + warn;
        _view.Refresh();
        return (true, EditorMessage);
    }

    internal void SetPreset(string id)
    {
        if (!PresetCatalog.Exists(id) || Settings.Preset == id)
            return;
        Settings.Preset = id;
        SaveSettings();
        RebuildValues();
        _view.Refresh();
    }

    internal void SetCallsign(string callsign)
    {
        callsign = (callsign ?? string.Empty).Trim();
        if (callsign.Length == 0)
            callsign = "Player";
        if (callsign.Length > 24)
            callsign = callsign[..24];
        if (callsign == Settings.Callsign)
            return;
        Settings.Callsign = callsign;
        SaveSettings();
        _view.Refresh();
    }

    internal void SetBenchmarkSeconds(int seconds)
    {
        if (seconds is not (30 or 60 or 120) || Settings.BenchmarkSeconds == seconds)
            return;
        Settings.BenchmarkSeconds = seconds;
        SaveSettings();
        _view.Refresh();
    }

    // ---------- hardware / heap ----------
    internal void RefreshHardware()
    {
        if (HardwareBusy)
            return;
        HardwareBusy = true;
        _view.Refresh();
        Task.Run(HardwareProbe.Collect).ContinueWith(t =>
        {
            void Apply()
            {
                HardwareBusy = false;
                if (t.IsCompletedSuccessfully)
                    Hardware = t.Result;
                else
                    StatusText = "Hardware probe failed: " + (t.Exception?.GetBaseException().Message ?? "unknown");
                _view.Refresh();
            }
            if (!IsDisposed)
                BeginInvoke(Apply);
        }, TaskScheduler.Default);
    }

    internal async Task CheckHeapAsync()
    {
        if (HeapBusy)
            return;
        HeapBusy = true;
        _view.Refresh();
        try
        {
            var exe = Engine.ResolveEngineExe();
            var (state, detail) = await Task.Run(() =>
            {
                var s = ShaderHeap.Query(exe, out var d);
                return (s, d);
            });
            HeapState = state;
            HeapMessage = state switch
            {
                ShaderHeap.State.Set => "NVIDIA shader heap profile is set for " + Path.GetFileName(exe) + " (2048 MiB).",
                ShaderHeap.State.NotSet => $"No shader heap profile for {Path.GetFileName(exe)} yet. Apply it once (UAC prompt) so the engine's startup guard passes.",
                _ => "Could not read the profile" + (detail.Length > 0 ? ": " + Truncate(detail, 160) : "."),
            };
        }
        finally
        {
            HeapBusy = false;
            _view.Refresh();
        }
    }

    internal async Task ApplyHeapAsync()
    {
        if (HeapBusy)
            return;
        HeapBusy = true;
        _view.Refresh();
        try
        {
            var exe = Engine.ResolveEngineExe();
            var (ok, message) = await Task.Run(() =>
            {
                var applied = ShaderHeap.Apply(exe, out var m);
                return (applied, m);
            });
            var state = await Task.Run(() => ShaderHeap.Query(exe, out _));
            HeapState = state;
            HeapMessage = message;
            Notify(ok && state == ShaderHeap.State.Set ? "Shader heap applied." : message, 5);
        }
        finally
        {
            HeapBusy = false;
            _view.Refresh();
        }
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    // ---------- launch / stop ----------
    internal async Task LaunchAsync()
    {
        if (Busy || IsRunning || PreparingShaders)
        {
            if (PreparingShaders)
            {
                StatusText = "Preparing shaders — try again when it finishes.";
                _view.Refresh();
            }
            return;
        }
        if (BlockedByPreflight())
            return;
        Busy = true;
        ResetPrepareResult();
        Music.GameOpen = true;
        Music.Hush();
        StatusText = "Preparing launch...";
        _view.Refresh();
        try
        {
            SaveSettings();
            var preset = CurrentPreset;
            var overrideToml = CustomActive ? EffectiveToml : null;
            var gameDir = Settings.GameDir;
            var noMods = !Settings.ModsEnabled;
            var seed = Settings.SeedCache;
            var engineMode = LauncherSettings.NormalizeEngineMode(Settings.EngineMode);
            var frameGen = Settings.FrameGenEnabled;

            var seasonalFx = Settings.SeasonalFx;
            var seasonMode = Settings.SeasonMode;
            var plan = await Task.Run(() => Engine.BuildPlan(preset, gameDir, null, noMods, !seed, overrideToml, seasonalFx, seasonMode, engineMode, frameGen));
            if (!File.Exists(plan.GameExe))
                throw new FileNotFoundException($"Game executable not found: {plan.GameExe}\r\nPut the game files there or choose another folder in Settings.");

            if (plan.EngineMode == "native")
            {
                StatusText = "Writing Fidelity 30 to Native settings...";
                _view.Refresh();
                await Task.Run(() => NativeSettings.ApplyFidelity30(Paths, frameGen));
            }
            else
            {
                if (seed && CacheSeeder.IsCacheEmpty(Paths.CacheDir))
                {
                    StatusText = "Seeding shader cache from the existing store...";
                    _view.Refresh();
                    var seedResult = await Task.Run(() => CacheSeeder.SeedIfNeeded(Paths, true, msg => BeginInvoke(() => StatusText = msg)));
                    if (!string.IsNullOrWhiteSpace(seedResult.Detail))
                        _logLines.Insert(0, seedResult.Detail);
                }

                StatusText = "Checking NVIDIA shader heap profile...";
                _view.Refresh();
                var (state, _) = await Task.Run(() =>
                {
                    var ok = ShaderHeap.Ensure(plan.EngineExe, msg => BeginInvoke(() => { _logLines.Add(msg); if (_logLines.Count > 400) _logLines.RemoveAt(0); }), out var m);
                    return (ok, m);
                });
                HeapState = state ? ShaderHeap.State.Set : ShaderHeap.State.NotSet;
            }

            StatusText = plan.EngineMode == "native" ? "Starting Native engine..." : "Starting engine...";
            _view.Refresh();
            var run = await Task.Run(() => Engine.Start(plan));
            _process = run.Process;
            _plan = plan;
            _nativeSession = plan.EngineMode == "native";
            _nativeHost = run.NativeHost;
            if (_nativeSession && !run.NativeHost && !string.IsNullOrWhiteSpace(plan.NativeHome))
            {
                _nativeFrameTap?.Cancel();
                _nativeFrameTap?.Dispose();
                _nativeFrameTap = new CancellationTokenSource();
                var tapToken = _nativeFrameTap.Token;
                var tapHome = plan.NativeHome!;
                var tapFrames = plan.FramesPath;
                _ = Task.Run(() => NativeFrameTap.Run(tapHome, tapFrames, tapToken));
            }
            _nativeRuntime = null;
            _nativeStarterExitUtc = null;
            _nativeStarterExitCode = 0;
            _nativeRestartDeadline = null;
            _nativeLastExitCode = 0;
            _nativeStopRequested = false;
            _startedUtc = DateTime.UtcNow;
            _benchmarkUntil = null;
            _benchmarkFinishing = false;
            BenchmarkActive = false;
            Settings.LastRunUtc = _startedUtc.Value.ToString("O", CultureInfo.InvariantCulture);
            SaveSettings();
            ActiveLogPath = plan.LogPath;
            LogDigestResult = null;
            LogDigestText = "Log: no log loaded";
            _logOffset = 0;
            _logCarry = string.Empty;
            _logLines.Clear();
            Detailed = null;
            LiveFrames = null;
            ProgressMessage = null;
            StatusText = plan.EngineMode == "native"
                ? $"Starting Native engine · starter pid {run.Pid}"
                : $"Running {Path.GetFileName(plan.EngineExe)} · pid {run.Pid}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or FileNotFoundException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            Busy = false;
            _view.Refresh();
            ReportError(ex.Message);
        }
        finally
        {
            Busy = false;
            _view.Refresh();
        }
    }

    internal async Task StartBenchmarkAsync()
    {
        if (LauncherSettings.NormalizeEngineMode(Settings.EngineMode) == "native")
        {
            StatusText = "Benchmark is Classic-only — switch to Classic in Play Options.";
            _view.Refresh();
            return;
        }
        if (Busy || IsRunning || PreparingShaders)
        {
            if (PreparingShaders)
            {
                StatusText = "Preparing shaders — try again when it finishes.";
                _view.Refresh();
            }
            return;
        }
        if (BlockedByPreflight())
            return;
        Busy = true;
        ResetPrepareResult();
        Music.GameOpen = true;
        Music.Hush();
        StatusText = "Preparing benchmark...";
        BenchmarkSummary = null;
        _view.Refresh();
        try
        {
            SaveSettings();
            var preset = CurrentPreset;
            // Uncapped copy of the active profile: the cap is lifted only for the measurement.
            var benchToml = CustomToml.Set(EffectiveToml, "display", "frame_rate", "0");
            var gameDir = Settings.GameDir;
            var noMods = !Settings.ModsEnabled;
            var seasonalFx = Settings.SeasonalFx;
            var seasonMode = Settings.SeasonMode;
            var plan = await Task.Run(() => Engine.BuildPlan(preset, gameDir, null, noMods, noSeedCache: true, configTomlOverride: benchToml, seasonalFx: seasonalFx, seasonMode: seasonMode));
            if (!File.Exists(plan.GameExe))
                throw new FileNotFoundException($"Game executable not found: {plan.GameExe}");

            StatusText = "Checking NVIDIA shader heap profile...";
            _view.Refresh();
            _ = await Task.Run(() => ShaderHeap.Ensure(plan.EngineExe, _ => { }, out _));

            var run = await Task.Run(() => Engine.Start(plan));
            _process = run.Process;
            _plan = plan;
            _startedUtc = DateTime.UtcNow;
            _benchmarkTotalSeconds = Settings.BenchmarkSeconds;
            _benchmarkUntil = _startedUtc.Value.AddSeconds(_benchmarkTotalSeconds + 18); // pre-warm grace before the timer starts is already handled by the frame file's startup blocks
            _benchmarkFinishing = false;
            BenchmarkActive = true;
            ActiveLogPath = plan.LogPath;
            LogDigestResult = null;
            LogDigestText = "Log: no log loaded";
            _logOffset = 0;
            _logCarry = string.Empty;
            _logLines.Clear();
            Detailed = null;
            LiveFrames = null;
            Settings.LastRunUtc = _startedUtc.Value.ToString("O", CultureInfo.InvariantCulture);
            SaveSettings();
            StatusText = $"Benchmark running · uncapped · {_benchmarkTotalSeconds}s";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or FileNotFoundException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            BenchmarkActive = false;
            Busy = false;
            _view.Refresh();
            ReportError(ex.Message);
        }
        finally
        {
            Busy = false;
            _view.Refresh();
        }
    }

    internal async Task StopAsync()
    {
        if (_plan is { EngineMode: "native" } nativePlan)
        {
            _nativeStopRequested = true;
            StatusText = "Closing Native game...";
            _view.Refresh();
            var starter = _process;
            await Task.Run(() => EngineLauncher.StopNative(nativePlan, starter));
            return;
        }
        var proc = _process;
        if (proc is null)
            return;
        try
        {
            if (proc.HasExited)
                return;
        }
        catch (InvalidOperationException)
        {
            return;
        }
        StatusText = "Closing game window...";
        _view.Refresh();
        await Task.Run(() => EngineLauncher.Stop(proc));
    }

    private void Poll()
    {
        var invalidate = false;
        if (_restoreArmUntil != default && DateTime.UtcNow >= _restoreArmUntil)
        {
            _restoreArmUntil = default;
            _view.Refresh();
        }
        var proc = _process;
        if (_plan is { EngineMode: "native" } nativePlan)
        {
            PollNative(nativePlan, ref invalidate);
        }
        else if (proc is not null)
        {
            bool exited;
            int code = -1;
            try
            {
                exited = proc.HasExited;
                if (exited)
                    code = proc.ExitCode;
            }
            catch (InvalidOperationException)
            {
                exited = true;
            }

            if (exited)
            {
                FinishSession(code);
                invalidate = true;
            }
            else
            {
                if (_plan is not null)
                {
                    LiveFrames = FrameStats.TryRead(_plan.FramesPath);
                    Detailed = FrameStats.TryReadDetailed(_plan.FramesPath);
                    ProgressMessage = ReadProgress();
                    ReadLogAppend(_plan.LogPath);
                    if (_benchmarkUntil is { } until)
                    {
                        var left = until - DateTime.UtcNow;
                        if (left <= TimeSpan.Zero && !_benchmarkFinishing)
                        {
                            _benchmarkFinishing = true;
                            StatusText = "Benchmark capture complete - closing the game...";
                            _ = StopAsync();
                        }
                        else if (!_benchmarkFinishing)
                        {
                            StatusText = $"Benchmark running · uncapped · {Math.Max(0, (int)left.TotalSeconds)}s left";
                        }
                    }
                    else
                    {
                        StatusText = $"Running · {Ui.FormatDuration(Elapsed)}" + (ProgressMessage is null ? string.Empty : " · " + Truncate(ProgressMessage, 70));
                    }
                    invalidate = true;
                }
            }
        }
        PollMusicGameState();
        if (invalidate)
            _view.Refresh();
        if (Toast is not null && _toastHold is null)
        {
            Toast = null;
            invalidate = true;
        }
    }

    /// <summary>
    /// Native lifetime state machine: the starter exits ~10 s after the game begins while the generated runtime
    /// (<root>\native\suspect-native.exe) keeps running. Poll for the runtime, survive the starter's exit, allow a
    /// 3 s self-restart window when the runtime exits, and finish with the runtime's exit code.
    /// </summary>
    private void PollNative(LaunchPlan plan, ref bool invalidate)
    {
        if (!string.IsNullOrWhiteSpace(plan.FramesPath))
        {
            LiveFrames = FrameStats.TryRead(plan.FramesPath);
            Detailed = FrameStats.TryReadDetailed(plan.FramesPath);
        }
        if (_nativeHost)
        {
            // Our host owns plan.LogPath (starter output + game native log) and plan.FramesPath; it stays
            // alive until the generated runtime exits, so the host process itself is the session.
            if (!string.IsNullOrWhiteSpace(plan.LogPath))
            {
                if (!string.Equals(ActiveLogPath, plan.LogPath, StringComparison.OrdinalIgnoreCase))
                {
                    ActiveLogPath = plan.LogPath;
                    _logOffset = 0;
                    _logCarry = string.Empty;
                }
                ReadLogAppend(plan.LogPath);
            }
            var host = _process;
            var hostAlive = false;
            var hostCode = -1;
            if (host is not null)
            {
                try
                {
                    hostAlive = !host.HasExited;
                    if (!hostAlive)
                        hostCode = host.ExitCode;
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
                {
                    hostAlive = false;
                }
            }
            if (_nativeStopRequested)
            {
                if (hostAlive && host is not null)
                    EngineLauncher.Stop(host);
                if (!hostAlive)
                {
                    FinishSession(0);
                    invalidate = true;
                }
                return;
            }
            if (!hostAlive)
            {
                FinishSession(hostCode);
                invalidate = true;
                return;
            }
            StatusText = $"Running Native · {Ui.FormatDuration(Elapsed)} · Fidelity 30" + (Settings.FrameGenEnabled ? " · frame gen 2x" : string.Empty);
            invalidate = true;
            return;
        }
        // The starter writes its progress to its own log under the Native home; the redirected streams are empty
        // until the game program starts. Read the starter log so the launcher log panel is never blank.
        var starterLog = NativeStarterLog(plan);
        if (starterLog is not null)
        {
            if (!string.Equals(ActiveLogPath, starterLog, StringComparison.OrdinalIgnoreCase))
            {
                ActiveLogPath = starterLog;
                _logOffset = 0;
                _logCarry = string.Empty;
            }
            ReadLogAppend(starterLog);
        }
        var starter = _process;
        var starterAlive = false;
        if (starter is not null)
        {
            try { starterAlive = !starter.HasExited; }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
            {
                starterAlive = false;
            }
        }

        if (_nativeStopRequested)
        {
            var rt = _nativeRuntime ?? EngineLauncher.FindNativeRuntime(plan, starter?.Id);
            if (rt is not null && !IsExited(rt))
            {
                EngineLauncher.Stop(rt);
            }
            if (!starterAlive && (rt is null || IsExited(rt)))
            {
                rt?.Dispose();
                FinishSession(0);
                invalidate = true;
            }
            return;
        }

        if (_nativeRuntime is null && _nativeRestartDeadline is null)
        {
            var rt = EngineLauncher.FindNativeRuntime(plan, starter?.Id);
            if (rt is not null)
            {
                _nativeRuntime = rt;
                StatusText = $"Running Native · pid {rt.Id} · Fidelity 30";
                invalidate = true;
            }
            else if (!starterAlive)
            {
                if (_nativeStarterExitUtc is null)
                {
                    _nativeStarterExitUtc = DateTime.UtcNow;
                    try { _nativeStarterExitCode = starter?.ExitCode ?? -1; }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { _nativeStarterExitCode = -1; }
                }
                var grace = _nativeStarterExitCode == 0 ? 10.0 : 3.0;
                if ((DateTime.UtcNow - _nativeStarterExitUtc.Value).TotalSeconds >= grace)
                {
                    var failure = _nativeStarterExitCode == 0
                        ? "Native starter exited without starting the game."
                        : $"Native starter exited without starting the game (exit code {_nativeStarterExitCode}).";
                    FinishSession(_nativeStarterExitCode, failure);
                    invalidate = true;
                    return;
                }
                StatusText = "Native starter exited · waiting for the game...";
                invalidate = true;
            }
            else
            {
                StatusText = $"Starting Native engine · {Ui.FormatDuration(Elapsed)}";
                invalidate = true;
            }
            return;
        }

        if (_nativeRuntime is not null)
        {
            bool exited;
            var code = -1;
            try
            {
                exited = _nativeRuntime.HasExited;
                if (exited)
                    code = _nativeRuntime.ExitCode;
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
            {
                exited = true;
            }
            if (exited)
            {
                _nativeRuntime.Dispose();
                _nativeRuntime = null;
                _nativeLastExitCode = code;
                _nativeRestartDeadline = DateTime.UtcNow.AddSeconds(3);
            }
            else
            {
                StatusText = $"Running Native · {Ui.FormatDuration(Elapsed)} · Fidelity 30" + (Settings.FrameGenEnabled ? " · frame gen 2x" : string.Empty);
            }
            invalidate = true;
            return;
        }

        if (_nativeRestartDeadline is { } deadline)
        {
            var rt = EngineLauncher.FindNativeRuntime(plan, starter?.Id);
            if (rt is not null)
            {
                _nativeRuntime = rt;
                _nativeRestartDeadline = null;
                StatusText = $"Running Native · pid {rt.Id} · Fidelity 30";
            }
            else if (DateTime.UtcNow >= deadline)
            {
                _nativeRestartDeadline = null;
                FinishSession(_nativeLastExitCode);
            }
            invalidate = true;
        }
    }

    /// <summary>The starter writes `home\logs\suspect-native-play-<stamp>-<pid>.log`; pick the newest for our pid.</summary>
    private string? NativeStarterLog(LaunchPlan plan)
    {
        if (string.IsNullOrWhiteSpace(plan.NativeHome) || _process is null)
            return null;
        var logs = Path.Combine(plan.NativeHome, "logs");
        if (!Directory.Exists(logs))
            return null;
        var pid = _process.Id.ToString(CultureInfo.InvariantCulture);
        try
        {
            return Directory.GetFiles(logs, $"suspect-native-play-*-{pid}.log")
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsExited(Process p)
    {
        try { return p.HasExited; }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { return true; }
    }

    private void PollMusicGameState()
    {
        if (++_musicPollTicks < 6)
            return;
        _musicPollTicks = 0;
        var seen = ExternalGameRunning();
        if (seen)
        {
            if (++_externalGameHits >= 2)
                _externalGameOpen = true;
        }
        else
        {
            _externalGameHits = 0;
            _externalGameOpen = false;
        }
        var open = IsRunning || Busy || _externalGameOpen;
        if (open == Music.GameOpen)
            return;
        Music.GameOpen = open;
        if (open)
            Music.Hush();
        _view.Refresh();
    }

    private static bool ExternalGameRunning()
    {
        try
        {
            foreach (var name in new[] { Path.GetFileNameWithoutExtension(EngineLauncher.GameExeName), Path.GetFileNameWithoutExtension(EngineLauncher.EngineExeName), Path.GetFileNameWithoutExtension(NativeSettings.StarterName) })
            {
                var processes = Process.GetProcessesByName(name);
                var any = processes.Length > 0;
                foreach (var process in processes)
                    process.Dispose();
                if (any)
                    return true;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
        }
        return false;
    }

    private void FinishSession(int code, string? nativeStartFailure = null)
    {
        var proc = _process;
        _process = null;
        var plan = _plan;
        _plan = null;
        var wasBenchmark = BenchmarkActive;
        var wasNative = _nativeSession || plan?.EngineMode == "native";
        if (plan is not null && !string.IsNullOrWhiteSpace(plan.FramesPath))
        {
            Detailed = FrameStats.TryReadDetailed(plan.FramesPath) ?? Detailed;
            LiveFrames = FrameStats.TryRead(plan.FramesPath) ?? LiveFrames;
        }
        _nativeFrameTap?.Cancel();
        _nativeFrameTap?.Dispose();
        _nativeFrameTap = null;
        if (proc is not null)
        {
            try { proc.Dispose(); } catch (InvalidOperationException) { }
        }
        if (_nativeRuntime is not null)
        {
            try { _nativeRuntime.Dispose(); } catch (InvalidOperationException) { }
            _nativeRuntime = null;
        }
        _nativeSession = false;
        _nativeHost = false;
        _nativeStarterExitUtc = null;
        _nativeRestartDeadline = null;
        _nativeStopRequested = false;
        var elapsed = _startedUtc is { } t ? DateTime.UtcNow - t : TimeSpan.Zero;
        if (_startedUtc is { } started)
        {
            var ended = DateTime.UtcNow;
            var sessionPreset = wasNative ? "native-fidelity30" : plan?.PresetId ?? Settings.Preset;
            SessionLog.Append(Paths, new SessionEntry(
                started.ToString("O", CultureInfo.InvariantCulture),
                ended.ToString("O", CultureInfo.InvariantCulture),
                Math.Max(0, (ended - started).TotalSeconds),
                sessionPreset,
                wasBenchmark ? "benchmark" : "play",
                code));
            RefreshSessions();
        }
        var avg = Detailed?.AvgFps;
        var low1 = Detailed?.Low1PctFps;
        Settings.LastExitCode = code;
        Settings.LastRunSeconds = elapsed.TotalSeconds;
        if (avg is not null)
            Settings.LastAvgFps = avg;
        if (wasBenchmark && Detailed is not null)
        {
            Settings.LastBenchmarkUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            Settings.LastLow1PctFps = low1;
            BenchmarkSummary = BuildBenchmarkSummary(Detailed, _benchmarkTotalSeconds);
        }
        SaveSettings();
        BenchmarkActive = false;
        _benchmarkFinishing = false;
        _benchmarkUntil = null;
        _startedUtc = null;
        RefreshLogDigest(ActiveLogPath);
        if (nativeStartFailure is not null)
            StatusText = nativeStartFailure;
        else
            StatusText = $"Session ended · exit {code}" + (avg is { } a ? $" · real avg {a.ToString("0.0", CultureInfo.InvariantCulture)} fps" : string.Empty) + (wasBenchmark ? " · benchmark saved" : string.Empty);
    }

    private static string BuildBenchmarkSummary(DetailedFrameStats d, int seconds)
    {
        if (d.AvgFps is null)
            return "The frame-time file had no play frames; run the benchmark again and let the scene load.";
        return $"{Path.GetFileName("benchmark")} {seconds}s · avg {d.AvgFps:0.0} fps · 1% low {d.Low1PctFps:0.0} fps · 0.1% low {d.Low01PctFps:0.0} fps · worst frame {d.WorstMs:0.0} ms · {d.PlayBlocks} blocks · frame gen {d.FrameGeneration}";
    }

    // ---------- logs / progress ----------
    private void ReadLogAppend(string logPath)
    {
        try
        {
            if (!File.Exists(logPath))
                return;
            using var stream = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length <= _logOffset)
                return;
            stream.Seek(_logOffset, SeekOrigin.Begin);
            var take = (int)Math.Min(stream.Length - _logOffset, 256 * 1024);
            var buffer = new byte[take];
            var read = stream.Read(buffer, 0, take);
            _logOffset += read;
            var text = _logCarry + Encoding.UTF8.GetString(buffer, 0, read);
            var lastNl = text.LastIndexOf('\n');
            if (lastNl < 0)
            {
                _logCarry = text.Length > 8192 ? text[^8192..] : text;
                return;
            }
            _logCarry = text[(lastNl + 1)..];
            foreach (var line in text[..lastNl].Split('\n'))
            {
                var clean = line.TrimEnd('\r');
                if (clean.Length > 0)
                    _logLines.Add(clean);
            }
            var overflow = _logLines.Count - 500;
            if (overflow > 0)
                _logLines.RemoveRange(0, overflow);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // the file is being written; try again next tick
        }
    }

    internal void RefreshLogManual()
    {
        var path = ActiveLogPath;
        if (path is null && _plan is not null)
            path = _plan.LogPath;
        if (path is null || !File.Exists(path))
        {
            var latest = LatestLogFile();
            if (latest is null)
            {
                Notify("No engine log yet - launch the game once.");
                return;
            }
            path = latest;
        }
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var take = (int)Math.Min(stream.Length, 60_000);
            stream.Seek(-take, SeekOrigin.End);
            using var reader = new StreamReader(stream);
            var lines = reader.ReadToEnd().Split('\n');
            _logLines.Clear();
            _logLines.AddRange(lines.Where(l => l.Trim().Length > 0).TakeLast(60).Select(l => l.TrimEnd('\r')));
            ActiveLogPath = path;
            _logOffset = stream.Length;
            _logCarry = string.Empty;
            RefreshLogDigest(path);
            Notify("Log reloaded from " + Path.GetFileName(path));
            _view.Refresh();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notify("Could not read log: " + ex.Message);
        }
    }

    internal string? LatestLogFile()
    {
        try
        {
            return Directory.Exists(Paths.LogsDir)
                ? new DirectoryInfo(Paths.LogsDir).GetFiles("*.log").Where(f => !f.Name.EndsWith(".stdout.log", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()?.FullName
                : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private string? ReadProgress()
    {
        try
        {
            if (!File.Exists(Paths.ProgressFile))
                return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(Paths.ProgressFile));
            var root = doc.RootElement;
            if (root.TryGetProperty("message", out var msg) && msg.ValueKind == JsonValueKind.String)
            {
                var message = msg.GetString();
                if (root.TryGetProperty("total", out var total) && root.TryGetProperty("done", out var done)
                    && total.TryGetInt64(out var t) && done.TryGetInt64(out var d) && t > 1)
                    return $"{message} ({d}/{t})";
                return message;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
        }
        return null;
    }

    // ---------- misc actions ----------
    internal void OpenFolder(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            Notify("Could not open folder: " + ex.Message);
        }
    }

    internal void RevealPath(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
                return;
            }
            if (Directory.Exists(path))
            {
                OpenFolder(path);
                return;
            }
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                OpenFolder(dir);
            else
                Notify("Not found: " + Path.GetFileName(path));
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            Notify("Could not open folder: " + ex.Message);
        }
    }
    internal void OpenPath(string path)
    {
        try
        {
            if (!File.Exists(path) && !Directory.Exists(path))
            {
                Notify("Not found: " + Path.GetFileName(path));
                return;
            }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            Notify("Could not open: " + ex.Message);
        }
    }

    internal void CopyPlan()
    {
        try
        {
            var preset = CurrentPreset;
            var plan = Engine.BuildPlan(preset, Settings.GameDir, null, !Settings.ModsEnabled, !Settings.SeedCache, CustomActive ? EffectiveToml : null, Settings.SeasonalFx, Settings.SeasonMode, LauncherSettings.NormalizeEngineMode(Settings.EngineMode), Settings.FrameGenEnabled);
            Clipboard.SetText(plan.ToText());
            Notify("Launch plan copied to clipboard.");
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or FileNotFoundException or System.Runtime.InteropServices.ExternalException)
        {
            Notify("Could not copy plan: " + ex.Message);
        }
    }

    internal void BrowseGameDir()
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = "Choose the GTA6 folder (the one containing game\\" + EngineLauncher.GameExeName + ")",
            UseDescriptionForTitle = true,
            SelectedPath = Directory.Exists(Settings.GameDir) ? Settings.GameDir : LauncherSettings.DefaultGameDir,
        };
        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;
        Settings.GameDir = dlg.SelectedPath;
        SaveSettings();
        Notify(File.Exists(EngineLauncher.ResolveGameExe(Settings.GameDir)) ? "Game folder updated." : "Folder set - game_scarlett_master.exe was not found there.");
        _view.Refresh();
    }

    internal void ClearShaderCache()
    {
        if (MessageBox.Show(this,
                "Delete every translated shader and pipeline in the Suspicion cache?\r\nThe game rebuilds them on next launch (slower first run).",
                Brand.WindowTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        var removed = 0;
        try
        {
            if (Directory.Exists(Paths.CacheDir))
            {
                foreach (var dir in Directory.GetDirectories(Paths.CacheDir))
                {
                    Directory.Delete(dir, recursive: true);
                    removed++;
                }
                foreach (var file in Directory.GetFiles(Paths.CacheDir))
                {
                    File.Delete(file);
                    removed++;
                }
            }
            Notify($"Shader cache cleared ({removed} entries).", 4);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notify("Could not clear all of the cache: " + ex.Message, 5);
        }
        _view.Refresh();
    }

    internal string BuildPlanPreview()
    {
        try
        {
            var preset = CurrentPreset;
            var plan = Engine.BuildPlan(preset, Settings.GameDir, null, !Settings.ModsEnabled, !Settings.SeedCache, CustomActive ? EffectiveToml : null, Settings.SeasonalFx, Settings.SeasonMode, LauncherSettings.NormalizeEngineMode(Settings.EngineMode), Settings.FrameGenEnabled);
            return plan.ToText();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or FileNotFoundException)
        {
            return "Plan unavailable: " + ex.Message;
        }
    }
}
