using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Suspicion.Launcher;

/// <summary>Everything a launch will do, printed by --plan and consumed by Play.</summary>
public sealed record LaunchPlan(
    string PresetId,
    string PresetName,
    string EngineExe,
    string EngineDir,
    string GameExe,
    string GameDir,
    string ConfigPath,
    string ProgressFile,
    string Console,
    string WorkingDirectory,
    IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string> Env,
    string LogPath,
    string StdoutPath,
    string FramesPath,
    IReadOnlyList<string> Notes,
    string EngineMode,
    bool FrameGenEnabled,
    string? NativeHome,
    string? NativeProfileDir,
    string? SettingsIni,
    string? MenuStyleIni)
{
    public string ToJson() => JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });

    public string ToText()
    {
        var lines = new List<string>
        {
            "Suspicion VI launch plan",
            $"  preset        : {PresetId} ({PresetName})",
            $"  engine mode   : {EngineMode}",
            $"  frame gen     : {(FrameGenEnabled ? "on · 2x (experimental)" : "off")}",
            $"  engine        : {EngineExe}",
            $"  game exe      : {GameExe}",
            $"  game dir      : {GameDir}",
            $"  config        : {ConfigPath}",
        };
        if (EngineMode == "native")
        {
            lines.Add($"  native home   : {NativeHome}");
            lines.Add($"  native profile: {NativeProfileDir}");
            lines.Add($"  settings.ini  : {SettingsIni}");
            lines.Add($"  menu_style.ini: {MenuStyleIni}");
        }
        lines.AddRange(new[]
        {
            $"  progress file : {ProgressFile}",
            $"  console       : {Console}",
            $"  working dir   : {WorkingDirectory}",
            $"  log (stderr)  : {LogPath}",
            $"  log (stdout)  : {StdoutPath}",
            $"  frame times   : {FramesPath}",
            "  arguments     : " + string.Join(" ", Arguments.Select(Quote)),
            "  environment   :",
        });
        foreach (var (k, v) in Env
                     .Where(p => p.Key.StartsWith("SUSPECT_", StringComparison.OrdinalIgnoreCase)
                                 || p.Key.StartsWith("VISE_", StringComparison.OrdinalIgnoreCase)
                                 || p.Key.StartsWith("MIMALLOC_", StringComparison.OrdinalIgnoreCase)
                                 || p.Key.StartsWith("SUSPICION_", StringComparison.OrdinalIgnoreCase))
                     .OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
            lines.Add($"    {k}={v}");
        if (Notes.Count > 0)
        {
            lines.Add("  notes         :");
            foreach (var note in Notes)
                lines.Add($"    - {note}");
        }
        return string.Join(Environment.NewLine, lines);
    }

    private static string Quote(string arg) => arg.Contains(' ') ? $"\"{arg}\"" : arg;
}

public sealed record RunningGame(int Pid, LaunchPlan Plan, Process Process, bool NativeHost = false, int? StarterPid = null);

/// <summary>Spawns our engine exe (SuspicionVI.exe) with the mirrored launcher contract.</summary>
public sealed class EngineLauncher
{
    public const string GameExeName = "game_scarlett_master.exe";
    public const string EngineExeName = "SuspicionVI.exe";
    private const ulong LowRamMb = 16_384;

    private readonly LauncherPaths _paths;

    public EngineLauncher(LauncherPaths paths)
    {
        _paths = paths;
    }

    public static string DefaultGameDir => LauncherSettings.DefaultGameDir;

    /// <summary>Accepts either the GTA6 folder (with game\game_scarlett_master.exe) or the game\ folder itself.</summary>
    public static string ResolveGameExe(string gameDir)
    {
        var direct = Path.Combine(gameDir, GameExeName);
        if (File.Exists(direct))
            return direct;
        var nested = Path.Combine(gameDir, "game", GameExeName);
        return File.Exists(nested) ? nested : direct;
    }

    public string ResolveEngineExe(string? overridePath = null)
    {
        if (!string.IsNullOrWhiteSpace(overridePath))
            return Path.GetFullPath(overridePath);

        var env = Environment.GetEnvironmentVariable("SUSPICION_ENGINE");
        if (!string.IsNullOrWhiteSpace(env))
            return Path.GetFullPath(env);

        var beside = Path.Combine(AppContext.BaseDirectory, EngineExeName);
        if (File.Exists(beside))
            return beside;

        // Launcher published in a bin\ folder beside the engine.
        var parent = Directory.GetParent(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar))?.FullName;
        if (parent is not null)
        {
            var up = Path.Combine(parent, EngineExeName);
            if (File.Exists(up))
                return up;
        }
        return beside;
    }

    public LaunchPlan BuildPlan(PresetInfo preset, string gameDir, string? engineOverride = null, bool noMods = false, bool noSeedCache = false, string? configTomlOverride = null, bool seasonalFx = true, string seasonMode = "auto", string engineMode = "classic", bool frameGen = false)
    {
        var mode = LauncherSettings.NormalizeEngineMode(engineMode);
        if (mode == "native")
            return BuildNativePlan(preset, gameDir, noMods, frameGen);

        _paths.EnsureDirectories();

        var engineExe = ResolveEngineExe(engineOverride);
        if (!File.Exists(engineExe))
            throw new FileNotFoundException($"Engine executable not found: {engineExe}. Build or stage {EngineExeName} beside the launcher (or pass --engine <path>).");

        var gameDirFull = Path.GetFullPath(string.IsNullOrWhiteSpace(gameDir) ? DefaultGameDir : gameDir);
        var gameExe = ResolveGameExe(gameDirFull);
        var configPath = _paths.ConfigFile;
        var toml = configTomlOverride ?? preset.Toml;
        if (frameGen)
            toml = ApplyClassicFrameGen(toml);

        // Persist the effective TOML before the engine reads it.
        WriteConfigText(toml, configPath);

        var doc = TomlView.Parse(toml);
        var console = string.IsNullOrWhiteSpace(doc.Get("meta", "console")) ? "series-x" : doc.Get("meta", "console")!.Trim();
        var args = new List<string>
        {
            "run", gameExe, "--execute", "--console", console,
            "--config", configPath, "--progress-file", _paths.ProgressFile,
        };
        var streamBudget = doc.Get("graphics", "stream_budget");
        if (int.TryParse(streamBudget, NumberStyles.Integer, CultureInfo.InvariantCulture, out var sb) && sb > 0)
            args.AddRange(["--stream-budget", sb.ToString(CultureInfo.InvariantCulture)]);
        var cardBudget = doc.Get("graphics", "card_budget");
        if (int.TryParse(cardBudget, NumberStyles.Integer, CultureInfo.InvariantCulture, out var cb) && cb > 0)
            args.AddRange(["--card-budget", cb.ToString(CultureInfo.InvariantCulture)]);
        args.Add("--");

        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var logPath = Path.Combine(_paths.LogsDir, $"{stamp}-fidelity30.log");
        var stdoutPath = Path.Combine(_paths.LogsDir, $"{stamp}-fidelity30.stdout.log");
        var framesPath = logPath + ".frames.txt";

        var env = BuildEnvironment(doc, noMods, framesPath, seasonalFx, seasonMode);

        var notes = new List<string>();
        if (!File.Exists(gameExe))
            notes.Add($"MISSING game executable: {gameExe}. Place the game files in {gameDirFull} or set the game folder.");
        if (!noSeedCache && CacheSeeder.IsCacheEmpty(_paths.CacheDir))
        {
            var source = CacheSeeder.DefaultSourceDir();
            notes.Add(source is null
                ? "Our shader cache is empty; the engine will translate shaders into it on first launch."
                : $"Our shader cache is empty; first launch seeds it from {source}.");
        }
        if (noSeedCache)
            notes.Add("Cache seeding disabled by flag.");
        if (noMods)
            notes.Add("Mods disabled (SUSPECT_NO_MODS=1).");

        return new LaunchPlan(
            preset.Id,
            preset.Name,
            engineExe,
            Path.GetDirectoryName(engineExe)!,
            gameExe,
            gameDirFull,
            configPath,
            _paths.ProgressFile,
            console,
            Path.GetDirectoryName(engineExe)!,
            args,
            env,
            logPath,
            stdoutPath,
            framesPath,
            notes,
            "classic",
            frameGen,
            null,
            null,
            null,
            null);
    }

    /// <summary>Frame-gen 2x on Classic: effective TOML only (config\custom.toml is never rewritten).</summary>
    public static string ApplyClassicFrameGen(string toml)
    {
        toml = CustomToml.Set(toml, "graphics", "fg_backend", CustomToml.Str("dlss_ngx"));
        toml = CustomToml.Set(toml, "graphics", "fg_multiplier", CustomToml.Str("2x"));
        return toml;
    }

    /// <summary>
    /// Native plan: starter runs the game with the preset console and Native's own env contract. Never writes
    /// Native's INIs (the writer runs on Play / --write-config only); missing starter or profile fails closed.
    /// </summary>
    private LaunchPlan BuildNativePlan(PresetInfo preset, string gameDir, bool noMods, bool frameGen)
    {
        var layout = NativeSettings.Resolve();
        var gameDirFull = Path.GetFullPath(string.IsNullOrWhiteSpace(gameDir) ? DefaultGameDir : gameDir);
        var gameExe = ResolveGameExe(gameDirFull);
        var gameExeDir = Path.GetDirectoryName(gameExe) ?? gameDirFull;
        var doc = TomlView.Parse(preset.Toml);
        var consoleRaw = doc.Get("meta", "console");
        var console = string.IsNullOrWhiteSpace(consoleRaw) ? "series-x" : consoleRaw!.Trim();

        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            var key = (string)entry.Key;
            if (key.StartsWith("SUSPECT_", StringComparison.OrdinalIgnoreCase)
                || key.StartsWith("VISE_", StringComparison.OrdinalIgnoreCase)
                || key.StartsWith("VICTORY_", StringComparison.OrdinalIgnoreCase)
                || key.StartsWith("SUSPICION_", StringComparison.OrdinalIgnoreCase)
                || key.StartsWith("HUSTLER_", StringComparison.OrdinalIgnoreCase)
                || key.StartsWith("POLKA_", StringComparison.OrdinalIgnoreCase)
                || key.StartsWith("VIRAGE_", StringComparison.OrdinalIgnoreCase)
                || key.StartsWith("BENCHMARK_", StringComparison.OrdinalIgnoreCase)
                || key.StartsWith("BENCHFLIGHT_", StringComparison.OrdinalIgnoreCase))
                continue;
            env[key] = (string?)entry.Value ?? string.Empty;
        }
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var nativeLogPath = Path.Combine(_paths.LogsDir, $"{stamp}-native.log");
        var nativeStdoutPath = Path.Combine(_paths.LogsDir, $"{stamp}-native.stdout.log");
        var nativeFramesPath = nativeLogPath + ".frames.txt";

        env["SUSPECT_NATIVE_HOME"] = layout.HomeDir;
        env["SUSPECT_NATIVE_GAME_DIR"] = gameExeDir;
        env["SUSPECT_NATIVE_CACHE_DIR"] = _paths.NativeCacheDir;
        env["SUSPECT_NATIVE_UPDATE_CHECK"] = "0";
        env["SUSPECT_NATIVE_PRELOAD_WINDOW"] = "0";
        // Without these the starter stops at "Download DLSS? [Y/n]" and never launches the game.
        var dlssDir = NativeVendorDir(layout.Root, "dlss");
        if (dlssDir is not null)
            env["SUSPECT_NATIVE_DLSS_PATH"] = dlssDir;
        var streamlineDir = NativeVendorDir(layout.Root, "streamline");
        if (streamlineDir is not null)
            env["SUSPECT_NATIVE_STREAMLINE_DIR"] = streamlineDir;
        if (noMods)
            env["SUSPECT_NATIVE_NO_MODS"] = "1";
        else
            env["SUSPECT_NATIVE_MODS_DIR"] = _paths.ModsDir;

        // Our host (SuspicionNative.exe) reads these to seed the store cache from the warm home cache,
        // tee its log, and write the frames file the session panel reads.
        env["SUSPICION_NATIVE_ROOT"] = layout.Root;
        env["SUSPICION_NATIVE_LOG"] = nativeLogPath;
        env["SUSPICION_NATIVE_FRAMES"] = nativeFramesPath;
        env["SUSPICION_NATIVE_PIDFILE"] = nativeLogPath + ".pid";

        // Fidelity 30 performance knobs Native reads at startup: one texture level down keeps the
        // 8 GB card under its VRAM ceiling with hardware ray tracing on.
        env["SUSPECT_NATIVE_TEXTURE_DETAIL"] = "1 level down";

        var gpu = NativeSettings.CurrentGpuName();
        var nvidia = NativeSettings.IsNvidiaGpu(gpu);
        var rtx = NativeSettings.IsNvidiaRtxGpu(gpu);
        var amd = NativeSettings.IsAmdGpu(gpu);
        var intel = NativeSettings.IsIntelGpu(gpu);
        // Frame generation 2x on Native: settings.ini carries frame_generation=2x + frame_generator, and the
        // startup env overrides win over any stale INI value, so Play always matches the launcher toggle.
        if (frameGen)
        {
            env["SUSPECT_NATIVE_FRAME_GENERATION"] = "2x";
            env["SUSPECT_NATIVE_FRAME_GENERATOR"] = rtx ? "dlss" : amd ? "fsr" : intel ? "xess" : "fsr";
        }
        var notes = new List<string>();
        if (!File.Exists(gameExe))
            notes.Add($"MISSING game executable: {gameExe}. Place the game files in {gameDirFull} or set the game folder.");
        if (noMods)
            notes.Add("Mods disabled (SUSPECT_NATIVE_NO_MODS=1).");
        var note = $"Native engine: Fidelity 30 (30 fps cap, frame generation off, {(rtx ? "DLSS" : "FSR")} Quality)";
        if (frameGen)
            note += "; frame gen 2x (experimental)";
        notes.Add(note);

        return new LaunchPlan(
            preset.Id,
            preset.Name,
            layout.StarterExe,
            layout.Root,
            gameExe,
            gameExeDir,
            layout.SettingsIni,
            string.Empty,
            console,
            layout.Root,
            ["run", gameExe, "--console", console],
            env,
            nativeLogPath,
            nativeStdoutPath,
            nativeFramesPath,
            notes,
            "native",
            frameGen,
            layout.HomeDir,
            layout.ProfileDir,
            layout.SettingsIni,
            layout.MenuStyleIni);
    }

    /// <summary>Vendor guard folder: the complete nvidia\dlss + nvidia\streamline sets win over the older root folders.</summary>
    private static string? NativeVendorDir(string root, string name)
    {
        var preferred = Path.Combine(root, "nvidia", name);
        if (Directory.Exists(preferred) && Directory.EnumerateFiles(preferred, "*.dll").Any())
            return preferred;
        var legacy = Path.Combine(root, name);
        return Directory.Exists(legacy) && Directory.EnumerateFiles(legacy, "*.dll").Any() ? legacy : null;
    }

    /// <summary>Our Native host beside the launcher, when published. Null keeps the raw starter path.</summary>
    public static string? NativeHostPath()
    {
        var host = Path.Combine(AppContext.BaseDirectory, "SuspicionNative.exe");
        return File.Exists(host) ? host : null;
    }

    public static void WriteConfig(PresetInfo preset, string configPath, bool frameGen = false) =>
        WriteConfigText(frameGen ? ApplyClassicFrameGen(preset.Toml) : preset.Toml, configPath);

    public static void WriteConfigText(string toml, string configPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
        var tmp = configPath + ".tmp";
        File.WriteAllText(tmp, toml);
        File.Move(tmp, configPath, overwrite: true);
    }

    /// <summary>Shared by Classic Play and Prepare Shaders (precompile): stripped inherited env, store dirs, mods mirror and [overrides] so cache identity cannot drift.</summary>
    private Dictionary<string, string> BuildClassicBaseEnvironment(TomlView doc, bool noMods)
    {
        // Inherited SUSPECT_*/VICTORY_*/VISE_*/SUSPICION_* are stripped so nothing leaks into the engine run.
        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            var key = (string)entry.Key;
            if (key.StartsWith("SUSPECT_", StringComparison.OrdinalIgnoreCase)
                || key.StartsWith("VICTORY_", StringComparison.OrdinalIgnoreCase)
                || key.StartsWith("VISE_", StringComparison.OrdinalIgnoreCase)
                || key.StartsWith("SUSPICION_", StringComparison.OrdinalIgnoreCase))
                continue;
            env[key] = (string?)entry.Value ?? string.Empty;
        }

        env["SUSPECT_CACHE_DIR"] = _paths.CacheDir;
        env["SUSPECT_DATA_DIR"] = _paths.DataDir;
        // Smooth pacing on the 30 fps cap: EMA-smoothed dynamic interval so the
        // Classic engine holds a steady 30 fps without stutter on heavy scenes.
        env["SUSPECT_FRAME_PACING"] = "smooth";
        if (noMods)
        {
            env["SUSPECT_NO_MODS"] = "1";
            env["VISE_XINPUT_NO_BOOTSTRAP"] = "1";
            env["VISE_DISABLE_BOOTSTRAP"] = "1";
        }
        else
        {
            env["SUSPECT_MODS_DIR"] = _paths.ModsDir;
        }

        return env;
    }

    private static void ApplyTomlOverrides(TomlView doc, Dictionary<string, string> env)
    {
        // [overrides] in the TOML are passed through as environment variables (upstream contract).
        foreach (var (name, value) in doc.Section("overrides"))
        {
            var key = name.Trim().ToUpperInvariant();
            if (key.Length == 0 || key.StartsWith("SUSPECT_CONFIG", StringComparison.Ordinal))
                continue;
            if (value.Length == 0)
                env.Remove(key);
            else
                env[key] = value;
        }
    }

    /// <summary>Environment for the hidden precompile child: same Classic Play identity (store dirs, mods, [overrides]) without Play-only extras.</summary>
    public Dictionary<string, string> BuildClassicEnvironment(string toml, bool noMods)
    {
        var doc = TomlView.Parse(toml);
        var env = BuildClassicBaseEnvironment(doc, noMods);
        ApplyTomlOverrides(doc, env);
        return env;
    }

    private Dictionary<string, string> BuildEnvironment(TomlView doc, bool noMods, string framesPath, bool seasonalFx, string seasonMode)
    {
        var env = BuildClassicBaseEnvironment(doc, noMods);
        env["SUSPECT_SCREENSHOTS"] = _paths.ScreenshotsDir;
        env["SUSPECT_BUG_REPORTS"] = _paths.ReportsDir;

        // Large OS pages cannot be handed back in small pieces; upstream leaves them off on 16 GB-or-less hosts.
        var lowMemory = doc.Get("graphics", "low_memory") ?? "auto";
        var ramMb = HardwareProbe.TotalRamMb();
        var low = lowMemory switch
        {
            "on" => true,
            "auto" => ramMb is >= 1 and <= LowRamMb,
            _ => false,
        };
        var inheritedLargePages = Environment.GetEnvironmentVariable("MIMALLOC_ALLOW_LARGE_OS_PAGES");
        if (!string.IsNullOrWhiteSpace(inheritedLargePages))
            env["MIMALLOC_ALLOW_LARGE_OS_PAGES"] = inheritedLargePages.Trim();
        else if (!low)
            env["MIMALLOC_ALLOW_LARGE_OS_PAGES"] = "1";

        env["SUSPECT_FRAME_TIMES"] = framesPath;

        // Inherited SUSPICION_* were stripped above, so pass the launcher's season and seasonal-FX state explicitly.
        // Placed before [overrides] so a TOML override naming either key still wins.
        env["SUSPICION_SEASON"] = ShellView.CurrentSeasonKey(seasonMode);
        env["SUSPICION_SEASONAL_FX"] = seasonalFx ? "1" : "0";

        // Kerosene identifies its layer from the main module file name (GetModuleFileNameW(nullptr)) long after
        // mods load. Keep the engine's main-module entry aliased to a Suspect Classic name for the whole run so
        // Kerosene selects Layer::Suspect (F4 menu, Classic key table) instead of falling through to Victory.
        // The hardlink suspect-classic.exe beside the engine keeps std::env::current_exe() resolvable.
        env["SUSPECT_HOST_NAME"] = "suspect-classic.exe";
        env["SUSPECT_HOST_NAME_HOLD"] = "1";

        ApplyTomlOverrides(doc, env);
        return env;
    }

    /// <summary>Starts the engine process; returns once the process exists and its log files are being written.</summary>
    public RunningGame Start(LaunchPlan plan, Action<string>? onOutput = null)
    {
        if (!File.Exists(plan.GameExe))
            throw new FileNotFoundException($"Game executable not found: {plan.GameExe}. The game files must be in {plan.GameDir} (read-only).");

        if (plan.EngineMode == "native")
            return StartNative(plan, onOutput);

        Directory.CreateDirectory(_paths.LogsDir);
        Directory.CreateDirectory(_paths.StateDir);
        try { File.Delete(_paths.ProgressFile); } catch (IOException) { }

        var psi = new ProcessStartInfo
        {
            FileName = plan.EngineExe,
            WorkingDirectory = plan.WorkingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in plan.Arguments)
            psi.ArgumentList.Add(arg);
        psi.Environment.Clear();
        foreach (var (k, v) in plan.Env)
            psi.Environment[k] = v;

        var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var stderr = new FileStream(plan.LogPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        var stdout = new FileStream(plan.StdoutPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);

        if (!process.Start())
        {
            stderr.Dispose();
            stdout.Dispose();
            throw new InvalidOperationException($"Failed to start {plan.EngineExe}.");
        }
        try { process.StandardInput.Close(); } catch (IOException) { }

        var errTask = process.StandardError.BaseStream.CopyToAsync(stderr);
        var outTask = process.StandardOutput.BaseStream.CopyToAsync(stdout);
        process.Exited += (_, _) =>
        {
            _ = Task.WhenAll(errTask, outTask).ContinueWith(_ =>
            {
                try { stderr.Dispose(); } catch (ObjectDisposedException) { }
                try { stdout.Dispose(); } catch (ObjectDisposedException) { }
            }, TaskScheduler.Default);
        };

        var session = new
        {
            pid = process.Id,
            startedUtc = DateTimeOffset.UtcNow.ToString("O"),
            preset = plan.PresetId,
            engine = plan.EngineExe,
            gameExe = plan.GameExe,
            config = plan.ConfigPath,
            log = plan.LogPath,
            frames = plan.FramesPath,
        };
        File.WriteAllText(_paths.SessionFile, JsonSerializer.Serialize(session, new JsonSerializerOptions { WriteIndented = true }));
        onOutput?.Invoke($"Started {Path.GetFileName(plan.EngineExe)} pid {process.Id}");
        return new RunningGame(process.Id, plan, process);
    }

    public static void WaitForExit(RunningGame run, Process process)
    {
        process.WaitForExit();
    }

    /// <summary>The generated Native game program: Native builds and starts it under `native\` inside the root.</summary>
    public static string NativeRuntimePath(LaunchPlan plan) =>
        Path.Combine(plan.EngineDir, "native", NativeSettings.StarterName);

    /// <summary>
    /// Finds the running Native game program like upstream native.rs game_among: a named process (current or legacy)
    /// running the exact image &lt;root&gt;\native\&lt;name&gt;, accepted only when its parent is the followed starter or
    /// is not a Native helper running &lt;root&gt;\&lt;name&gt;. Never by window title.
    /// </summary>
    public static Process? FindNativeRuntime(LaunchPlan plan, int? excludePid = null)
    {
        var snapshot = NativeProcessTable.SnapshotNamed();
        var id = NativeRuntimeMatcher.FindRuntimeId(snapshot, plan.EngineDir, starterPid: excludePid, excludePid: excludePid);
        if (id is null)
            return null;
        try
        {
            var process = Process.GetProcessById(id.Value);
            if (process.HasExited)
            {
                process.Dispose();
                return null;
            }
            return process;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return null;
        }
    }

    public sealed record NativeWaitResult(int ExitCode, bool GameStarted, bool Stopped, string? Error);

    /// <summary>
    /// Follows a Native launch like upstream native.rs: the starter may exit after ~10 s while the generated game
    /// program keeps running. The runtime is matched by FindNativeRuntime (exact image path plus the upstream
    /// game_among parent/helper filter), so helper-started compile children never count as the game. Waits through
    /// self-restarts (3 s window) and only fails when the starter exits without a runtime appearing.
    /// </summary>
    public static async Task<NativeWaitResult> WaitNativeAsync(
        RunningGame run,
        Action<int>? onGameAttached = null,
        Func<bool>? stopRequested = null,
        int pollMs = 500,
        int graceMs = 10_000,
        int restartMs = 3_000,
        CancellationToken ct = default)
    {
        var starter = run.Process;
        Process? runtime = null;
        var started = false;
        DateTime? starterExitUtc = null;
        var starterCode = 0;

        static (bool Exited, int Code) Probe(Process? p)
        {
            if (p is null)
                return (true, -1);
            try
            {
                if (!p.HasExited)
                    return (false, 0);
                return (true, p.ExitCode);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
            {
                return (true, -1);
            }
        }

        try
        {
            if (run.NativeHost)
            {
                var pidPath = run.Plan.Env.TryGetValue("SUSPICION_NATIVE_PIDFILE", out var pp) ? pp : null;
                var hostStarted = false;
                while (true)
                {
                    if (ct.IsCancellationRequested || stopRequested?.Invoke() == true)
                    {
                        StopNative(run.Plan, run.Process);
                        return new NativeWaitResult(0, hostStarted, true, null);
                    }
                    var (_, runtimePid) = ReadNativePidFile(pidPath);
                    if (!hostStarted && runtimePid > 0)
                    {
                        hostStarted = true;
                        onGameAttached?.Invoke(runtimePid);
                    }
                    var (hExited, hCode) = Probe(run.Process);
                    if (hExited)
                    {
                        var message = hostStarted ? null
                            : hCode == 0 ? "Native host exited without starting the game."
                                         : $"Native host exited without starting the game (exit code {hCode}).";
                        return new NativeWaitResult(hCode, hostStarted, false, message);
                    }
                    try { await Task.Delay(pollMs, ct).ConfigureAwait(false); }
                    catch (OperationCanceledException)
                    {
                        StopNative(run.Plan, run.Process);
                        return new NativeWaitResult(0, hostStarted, true, null);
                    }
                }
            }

            while (true)
            {
                if (ct.IsCancellationRequested || stopRequested?.Invoke() == true)
                {
                    StopNative(run.Plan, run.Process);
                    return new NativeWaitResult(0, started, true, null);
                }

                if (runtime is null)
                {
                    runtime = FindNativeRuntime(run.Plan, starter.Id);
                    if (runtime is not null)
                    {
                        started = true;
                        onGameAttached?.Invoke(runtime.Id);
                    }
                    else
                    {
                        if (starterExitUtc is null)
                        {
                            var (sExited, sCode) = Probe(starter);
                            if (sExited)
                            {
                                starterExitUtc = DateTime.UtcNow;
                                starterCode = sCode;
                            }
                        }
                        if (starterExitUtc is { } exitAt)
                        {
                            var grace = starterCode == 0 ? graceMs : Math.Min(restartMs, graceMs);
                            if ((DateTime.UtcNow - exitAt).TotalMilliseconds >= grace)
                            {
                                var message = starterCode == 0
                                    ? "Native starter exited without starting the game."
                                    : $"Native starter exited without starting the game (exit code {starterCode}).";
                                return new NativeWaitResult(starterCode, false, false, message);
                            }
                        }
                    }
                }
                else
                {
                    var (rExited, rCode) = Probe(runtime);
                    if (rExited)
                    {
                        try { runtime.Dispose(); } catch (InvalidOperationException) { }
                        runtime = null;
                        // F1 restart: Native replaces its game program; allow a short window for the new process.
                        var deadline = DateTime.UtcNow.AddMilliseconds(restartMs);
                        Process? next = null;
                        while (next is null && DateTime.UtcNow < deadline)
                        {
                            next = FindNativeRuntime(run.Plan, starter.Id);
                            if (next is null)
                            {
                                try { await Task.Delay(200, ct).ConfigureAwait(false); }
                                catch (OperationCanceledException) { return new NativeWaitResult(0, started, true, null); }
                            }
                        }
                        if (next is null)
                            return new NativeWaitResult(rCode, true, false, null);
                        runtime = next;
                        onGameAttached?.Invoke(next.Id);
                    }
                }

                try { await Task.Delay(pollMs, ct).ConfigureAwait(false); }
                catch (OperationCanceledException)
                {
                    StopNative(run.Plan, run.Process);
                    return new NativeWaitResult(0, started, true, null);
                }
            }
        }
        finally
        {
            runtime?.Dispose();
        }
    }

    /// <summary>Reads the host pid file (`starter=N`, `runtime=N`; 0 = none). Missing or partial file returns (0, 0).</summary>
    public static (int StarterPid, int RuntimePid) ReadNativePidFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return (0, 0);
        int starter = 0, runtime = 0;
        try
        {
            if (!File.Exists(path))
                return (0, 0);
            foreach (var raw in File.ReadAllLines(path!))
            {
                var line = raw.Trim();
                var eq = line.IndexOf('=');
                if (eq <= 0 || !int.TryParse(line[(eq + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var pid))
                    continue;
                if (line.StartsWith("starter=", StringComparison.OrdinalIgnoreCase))
                    starter = pid;
                else if (line.StartsWith("runtime=", StringComparison.OrdinalIgnoreCase))
                    runtime = pid;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
        }
        return (starter, runtime);
    }

    /// <summary>Stops a Native session: starter tree while alive, plus the generated runtime tree (never by title).</summary>
    public static void StopNative(LaunchPlan plan, Process? starter = null)
    {
        // Read the host pid file before killing anything: the host records both the starter and the
        // generated runtime, and a force-killed host leaves the runtime detached (its parent was the starter).
        var pidPath = plan.Env.TryGetValue("SUSPICION_NATIVE_PIDFILE", out var pp) ? pp : null;
        var (fileStarter, fileRuntime) = ReadNativePidFile(pidPath);
        if (starter is not null)
            Stop(starter);
        foreach (var pid in new[] { fileRuntime, fileStarter })
        {
            if (pid <= 0 || (starter is not null && pid == starter.Id))
                continue;
            try
            {
                using var proc = Process.GetProcessById(pid);
                Stop(proc);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
            }
        }
        for (var i = 0; i < 10; i++)
        {
            using var runtime = FindNativeRuntime(plan, starter?.Id);
            if (runtime is null)
                break;
            Stop(runtime);
            if (runtime.HasExited)
                break;
        }
    }

    private RunningGame StartNative(LaunchPlan plan, Action<string>? onOutput)
    {
        Directory.CreateDirectory(_paths.StateDir);
        Directory.CreateDirectory(_paths.LogsDir);

        // Prefer our host beside the launcher: it seeds the store cache from Native's warm home cache,
        // tees the logs and writes the frames file. Without it, the raw starter is launched as before.
        var host = NativeHostPath();
        var useHost = host is not null;
        var pidPath = plan.Env.TryGetValue("SUSPICION_NATIVE_PIDFILE", out var pp) ? pp : null;
        if (useHost && !string.IsNullOrWhiteSpace(pidPath))
        {
            try { File.Delete(pidPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        var psi = new ProcessStartInfo
        {
            FileName = useHost ? host! : plan.EngineExe,
            WorkingDirectory = plan.WorkingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = !useHost,
            RedirectStandardInput = true,
        };
        foreach (var arg in plan.Arguments)
            psi.ArgumentList.Add(arg);
        psi.Environment.Clear();
        foreach (var (k, v) in plan.Env)
            psi.Environment[k] = v;

        var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        // Host mode: host alone owns plan.LogPath; its own stdout goes to plan.StdoutPath.
        var stderr = useHost ? null : new FileStream(plan.LogPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        var stdout = new FileStream(plan.StdoutPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);

        if (!process.Start())
        {
            stderr?.Dispose();
            stdout.Dispose();
            throw new InvalidOperationException($"Failed to start {(useHost ? host! : plan.EngineExe)}.");
        }

        // The starter asks "Download them now? [Y/n]" on stdin when DLSS files are absent and blocks on a
        // console it does not have. Answer no once, then close the pipe so no prompt can ever hang the launch.
        try
        {
            process.StandardInput.WriteLine("n");
            process.StandardInput.Flush();
            process.StandardInput.Close();
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
        }

        Task outTask = process.StandardOutput.BaseStream.CopyToAsync(stdout);
        Task? errTask = stderr is null ? null : process.StandardError.BaseStream.CopyToAsync(stderr);
        process.Exited += (_, _) =>
        {
            Task.WhenAll(errTask is null ? new[] { outTask } : new[] { errTask, outTask }).ContinueWith(_ =>
            {
                try { stderr?.Dispose(); } catch (ObjectDisposedException) { }
                try { stdout.Dispose(); } catch (ObjectDisposedException) { }
            }, TaskScheduler.Default);
        };

        // Host writes the starter pid into the pid file right after spawning it; keep the recorded
        // session pid equal to the starter like the raw-starter path (the harness checks it).
        var starterPid = 0;
        if (useHost)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 2500)
            {
                var (s, _) = ReadNativePidFile(pidPath);
                if (s > 0)
                {
                    starterPid = s;
                    break;
                }
                if (process.HasExited)
                    break;
                Thread.Sleep(40);
            }
        }
        var sessionPid = starterPid > 0 ? starterPid : process.Id;

        var session = new
        {
            pid = sessionPid,
            startedUtc = DateTimeOffset.UtcNow.ToString("O"),
            preset = plan.PresetId,
            engine = plan.EngineExe,
            gameExe = plan.GameExe,
            config = plan.ConfigPath,
            log = plan.LogPath,
            frames = plan.FramesPath,
            engineMode = "native",
        };
        File.WriteAllText(_paths.SessionFile, JsonSerializer.Serialize(session, new JsonSerializerOptions { WriteIndented = true }));
        onOutput?.Invoke(useHost
            ? $"Started {Path.GetFileName(host!)} pid {process.Id} (starter {starterPid})"
            : $"Started {Path.GetFileName(plan.EngineExe)} pid {process.Id}");
        return new RunningGame(sessionPid, plan, process, useHost, starterPid > 0 ? starterPid : null);
    }

    /// <summary>Asks the game window to close (WM_CLOSE), then kills the engine tree if it does not exit in time.</summary>
    public static void Stop(Process process, int graceMs = 5000)
    {
        try
        {
            if (process.HasExited)
                return;
            process.Refresh();
            if (process.MainWindowHandle != IntPtr.Zero)
            {
                _ = PostMessage(process.MainWindowHandle, 0x0010, IntPtr.Zero, IntPtr.Zero);
                if (process.WaitForExit(graceMs))
                    return;
            }
            process.Kill(entireProcessTree: true);
            process.WaitForExit(5000);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            // Already gone.
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    /// <summary>Minimal reader for the flat `[section] key = value` TOML subset the engine writes.</summary>
    public sealed partial class TomlView
    {
        private readonly Dictionary<string, Dictionary<string, string>> _sections = new(StringComparer.OrdinalIgnoreCase);

        public static TomlView Parse(string text)
        {
            var view = new TomlView();
            string current = string.Empty;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#'))
                    continue;
                if (line.StartsWith('[') && line.EndsWith(']'))
                {
                    current = line[1..^1].Trim();
                    continue;
                }
                var eq = line.IndexOf('=');
                if (eq <= 0)
                    continue;
                var key = line[..eq].Trim();
                var value = line[(eq + 1)..].Trim();
                if (value.Length >= 2 && value.StartsWith('"') && value.EndsWith('"'))
                    value = value[1..^1];
                if (!view._sections.TryGetValue(current, out var section))
                {
                    section = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    view._sections[current] = section;
                }
                section[key] = value;
            }
            return view;
        }

        public string? Get(string section, string key) =>
            _sections.TryGetValue(section, out var s) && s.TryGetValue(key, out var v) ? v : null;

        public IEnumerable<(string Key, string Value)> Section(string section) =>
            _sections.TryGetValue(section, out var s) ? s.Select(p => (p.Key, p.Value)) : [];

        public int SectionCount => _sections.Count(kv => kv.Key.Length > 0);

        public int EntryCount => _sections.Values.Sum(s => s.Count);
    }
}
