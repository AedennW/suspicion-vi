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
    IReadOnlyList<string> Notes)
{
    public string ToJson() => JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });

    public string ToText()
    {
        var lines = new List<string>
        {
            "Suspicion VI launch plan",
            $"  preset        : {PresetId} ({PresetName})",
            $"  engine        : {EngineExe}",
            $"  game exe      : {GameExe}",
            $"  game dir      : {GameDir}",
            $"  config        : {ConfigPath}",
            $"  progress file : {ProgressFile}",
            $"  console       : {Console}",
            $"  working dir   : {WorkingDirectory}",
            $"  log (stderr)  : {LogPath}",
            $"  log (stdout)  : {StdoutPath}",
            $"  frame times   : {FramesPath}",
            "  arguments     : " + string.Join(" ", Arguments.Select(Quote)),
            "  environment   :",
        };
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

public sealed record RunningGame(int Pid, LaunchPlan Plan, Process Process);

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

    public LaunchPlan BuildPlan(PresetInfo preset, string gameDir, string? engineOverride = null, bool noMods = false, bool noSeedCache = false, string? configTomlOverride = null, bool seasonalFx = true, string seasonMode = "auto")
    {
        _paths.EnsureDirectories();

        var engineExe = ResolveEngineExe(engineOverride);
        if (!File.Exists(engineExe))
            throw new FileNotFoundException($"Engine executable not found: {engineExe}. Build or stage {EngineExeName} beside the launcher (or pass --engine <path>).");

        var gameDirFull = Path.GetFullPath(string.IsNullOrWhiteSpace(gameDir) ? DefaultGameDir : gameDir);
        var gameExe = ResolveGameExe(gameDirFull);
        var configPath = _paths.ConfigFile;
        var toml = configTomlOverride ?? preset.Toml;

        // Persist the effective TOML before the engine reads it.
        WriteConfigText(toml, configPath);

        var doc = TomlView.Parse(toml);
        var console = doc.Get("meta", "console") ?? "series-x";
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
            notes);
    }

    public static void WriteConfig(PresetInfo preset, string configPath) => WriteConfigText(preset.Toml, configPath);

    public static void WriteConfigText(string toml, string configPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
        var tmp = configPath + ".tmp";
        File.WriteAllText(tmp, toml);
        File.Move(tmp, configPath, overwrite: true);
    }

    private Dictionary<string, string> BuildEnvironment(TomlView doc, bool noMods, string framesPath, bool seasonalFx, string seasonMode)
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
        env["SUSPECT_SCREENSHOTS"] = _paths.ScreenshotsDir;
        env["SUSPECT_BUG_REPORTS"] = _paths.ReportsDir;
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

        return env;
    }

    /// <summary>Starts the engine process; returns once the process exists and its log files are being written.</summary>
    public RunningGame Start(LaunchPlan plan, Action<string>? onOutput = null)
    {
        if (!File.Exists(plan.GameExe))
            throw new FileNotFoundException($"Game executable not found: {plan.GameExe}. The game files must be in {plan.GameDir} (read-only).");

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
