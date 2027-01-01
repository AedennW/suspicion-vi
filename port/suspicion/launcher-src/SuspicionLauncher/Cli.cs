using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Suspicion.Launcher;

/// <summary>Command-line mode for automation and diagnostics; no arguments opens the GUI.</summary>
public static class Cli
{
    public const string Version = Brand.Version;

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachConsole(int processId);

    public static void AttachParentConsole()
    {
        if (!Console.IsOutputRedirected && !Console.IsErrorRedirected)
        {
            try { _ = AttachConsole(-1); } catch (Exception) { }
        }
    }

    private sealed class Options
    {
        public bool Help;
        public bool Version;
        public bool Gpu;
        public bool ListPresets;
        public bool WriteConfig;
        public bool Plan;
        public bool Play;
        public bool Preflight;
        public bool Sessions;
        public bool LogDigest;
        public bool ModsConflicts;
        public bool NativeRuntimeSelftest;
        public bool Json;
        public bool Detach;
        public bool NoSeedCache;
        public bool NoMods;
        public string? Preset;
        public string? GameDir;
        public string? Engine;
        public string? Store;
        public string? EngineMode;
        public string? FrameGen;
    }

    public static async Task<int> Run(string[] args)
    {
        AttachParentConsole();
        try
        {
            // Redirected captures decode as UTF-8 so · and — survive text output (JSON is ASCII-escaped anyway).
            if (Console.IsOutputRedirected || Console.IsErrorRedirected)
                Console.OutputEncoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }
        catch (Exception ex) when (ex is IOException or System.Security.SecurityException or PlatformNotSupportedException)
        {
        }
        var opt = new Options();
        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            string Next(string name)
            {
                if (i + 1 >= args.Length)
                    throw new ArgumentException($"{name} needs a value.");
                return args[++i];
            }
            switch (a.ToLowerInvariant())
            {
                case "-h" or "--help" or "-?" or "/?": opt.Help = true; break;
                case "--version" or "-v": opt.Version = true; break;
                case "--gpu": opt.Gpu = true; break;
                case "--list-presets": opt.ListPresets = true; break;
                case "--write-config": opt.WriteConfig = true; break;
                case "--plan": opt.Plan = true; break;
                case "--play": opt.Play = true; break;
                case "--preflight": opt.Preflight = true; break;
                case "--sessions": opt.Sessions = true; break;
                case "--log-digest": opt.LogDigest = true; break;
                case "--mods-conflicts": opt.ModsConflicts = true; break;
                case "--native-runtime-selftest": opt.NativeRuntimeSelftest = true; break;
                case "--json": opt.Json = true; break;
                case "--detach": opt.Detach = true; break;
                case "--no-seed-cache": opt.NoSeedCache = true; break;
                case "--no-mods": opt.NoMods = true; break;
                case "--preset": opt.Preset = Next(a); break;
                case "--game-dir": opt.GameDir = Next(a); break;
                case "--engine": opt.Engine = Next(a); break;
                case "--store": opt.Store = Next(a); break;
                case "--engine-mode": opt.EngineMode = Next(a); break;
                case "--frame-gen": opt.FrameGen = Next(a); break;
                default:
                    Console.Error.WriteLine($"Unknown option: {a}");
                    Console.Error.WriteLine("Run with --help for usage.");
                    return 2;
            }
        }

        try
        {
            if (opt.Help)
            {
                PrintHelp();
                return 0;
            }
            if (opt.Version)
            {
                Console.WriteLine($"SuspicionLauncher {Version} (Suspicion VI) - own launcher, engine exe {EngineLauncher.EngineExeName}");
                return 0;
            }

            // Read-only queries never touch the store (no directory creation, no legacy migration).
            if (opt.Gpu)
            {
                var report = HardwareProbe.Collect();
                Console.WriteLine(opt.Json ? report.ToJson() : FormatHardware(report));
                return 0;
            }
            if (opt.ListPresets)
            {
                foreach (var p in PresetCatalog.All)
                {
                    Console.WriteLine($"{p.Id}");
                    Console.WriteLine($"  name    : {p.Name}");
                    Console.WriteLine($"  summary : {p.Summary}");
                }
                return 0;
            }
            if (opt.NativeRuntimeSelftest)
                return NativeRuntimeSelfTest.Run();

            var paths = LauncherPaths.Create(opt.Store);

            if (opt.ModsConflicts)
            {
                var conflicts = new ModsManager(paths).Conflicts();
                if (opt.Json)
                    Console.WriteLine(JsonSerializer.Serialize(conflicts, LauncherJson.Camel));
                else if (conflicts.Files.Count == 0)
                    Console.WriteLine("No mod conflicts.");
                else
                    foreach (var file in conflicts.Files)
                        Console.WriteLine($"{file.RelativePath}  <-  {string.Join(", ", file.ModNames)}");
                return 0;
            }
            if (opt.LogDigest)
            {
                var logPath = LogDigest.NewestLogFile(paths.LogsDir);
                var digest = logPath is null ? LogDigestResult.Empty : LogDigest.BuildFromFile(logPath);
                var hasLog = false;
                try { hasLog = logPath is not null && File.Exists(logPath) && new FileInfo(logPath).Length > 0; }
                catch (IOException) { }
                Console.WriteLine(opt.Json ? digest.ToJson() : LogDigest.FormatLine(digest, hasLog));
                return 0;
            }
            if (opt.Sessions)
            {
                var summary = SessionLog.Summarize(paths);
                if (opt.Json)
                    Console.WriteLine(summary.ToJson());
                else
                {
                    Console.WriteLine(SessionLog.FormatHomeLine(summary));
                    Console.WriteLine($"Play {SessionLog.FormatPlaytime(summary.PlaySeconds)} · bench {SessionLog.FormatPlaytime(summary.BenchSeconds)}");
                    foreach (var entry in summary.Recent)
                        Console.WriteLine($"  {entry.StartedUtc}  {entry.Kind}  {entry.Preset}  {entry.Seconds.ToString("0.0", CultureInfo.InvariantCulture)}s  exit {entry.Exit}");
                }
                return 0;
            }

            var settings = LauncherSettings.Load(paths);
            var presetId = opt.Preset ?? settings.Preset;
            var preset = PresetCatalog.Get(presetId);
            var gameDir = opt.GameDir ?? settings.GameDir;

            string engineMode;
            if (opt.EngineMode is not null)
            {
                var requested = opt.EngineMode.Trim().ToLowerInvariant();
                if (requested is not ("classic" or "native"))
                    throw new ArgumentException("--engine-mode must be classic or native");
                engineMode = requested;
            }
            else
            {
                engineMode = LauncherSettings.NormalizeEngineMode(settings.EngineMode);
            }

            bool frameGen;
            if (opt.FrameGen is not null)
            {
                var requested = opt.FrameGen.Trim().ToLowerInvariant();
                if (requested is not ("on" or "off"))
                    throw new ArgumentException("--frame-gen must be on or off");
                frameGen = requested == "on";
            }
            else
            {
                frameGen = settings.FrameGenEnabled;
            }

            if (opt.Preflight)
            {
                if (opt.GameDir is not null)
                    settings.GameDir = gameDir;
                // Explicit run-only overrides also apply to --preflight (never persisted).
                if (opt.EngineMode is not null)
                    settings.EngineMode = engineMode;
                if (opt.FrameGen is not null)
                    settings.FrameGenEnabled = frameGen;
                var report = Preflight.Run(paths, settings);
                Console.WriteLine(opt.Json ? report.ToJson() : Preflight.FormatText(report));
                return report.Blockers == 0 ? 0 : 1;
            }

            if (opt.WriteConfig && !opt.Plan && !opt.Play)
            {
                // --write-config defaults to Classic TOML regardless of the saved EngineMode (or --plan/--play):
                // only an explicit --engine-mode native switches it to the Native writer, and only an explicit
                // --frame-gen flag changes frame generation for the file written here.
                var writeMode = opt.EngineMode is null ? "classic" : engineMode;
                var writeFrameGen = opt.FrameGen is not null && frameGen;
                paths.EnsureDirectories();
                if (writeMode == "native")
                {
                    var applied = NativeSettings.ApplyFidelity30(paths, writeFrameGen);
                    var gpu = applied.NvidiaRtx ? "NVIDIA RTX: DLSS Quality + hardware RT" : applied.Nvidia ? "NVIDIA: FSR Quality" : "FSR Quality";
                    Console.WriteLine($"Wrote Native Fidelity 30 ({gpu}) for profile {Path.GetFileName(applied.Layout.ProfileDir)}");
                    Console.WriteLine($"  settings.ini : {applied.Layout.SettingsIni}{(applied.ChangedFiles.Contains(applied.Layout.SettingsIni, StringComparer.OrdinalIgnoreCase) ? " (updated)" : " (unchanged)")}");
                    Console.WriteLine($"  menu_style.ini: {applied.Layout.MenuStyleIni}{(applied.ChangedFiles.Contains(applied.Layout.MenuStyleIni, StringComparer.OrdinalIgnoreCase) ? " (updated)" : " (unchanged)")}");
                    foreach (var backup in applied.Backups)
                        Console.WriteLine($"  backup       : {backup}");
                    return 0;
                }
                EngineLauncher.WriteConfig(preset, paths.ConfigFile, writeFrameGen);
                Console.WriteLine($"Wrote {paths.ConfigFile} (preset {preset.Id}{(writeFrameGen ? ", frame gen on · 2x (experimental)" : string.Empty)})");
                return 0;
            }

            if (opt.Plan || opt.Play)
            {
                var launcher = new EngineLauncher(paths);
                var plan = launcher.BuildPlan(preset, gameDir, opt.Engine, opt.NoMods, opt.NoSeedCache, seasonalFx: settings.SeasonalFx, seasonMode: settings.SeasonMode, engineMode: engineMode, frameGen: frameGen);
                if (opt.Plan)
                {
                    Console.WriteLine(opt.Json ? plan.ToJson() : plan.ToText());
                    return 0;
                }

                // --play
                foreach (var note in plan.Notes)
                    Console.WriteLine($"note: {note}");
                if (plan.EngineMode == "native")
                {
                    var applied = NativeSettings.ApplyFidelity30(paths, plan.FrameGenEnabled);
                    Console.WriteLine($"native: Fidelity 30 written to {applied.Layout.SettingsIni} and {applied.Layout.MenuStyleIni}");
                }
                else
                {
                    var seed = CacheSeeder.SeedIfNeeded(paths, !opt.NoSeedCache, msg => Console.WriteLine(msg));
                    if (!seed.Seeded && !string.IsNullOrWhiteSpace(seed.Detail) && !string.IsNullOrWhiteSpace(seed.Source))
                        Console.WriteLine($"cache: {seed.Detail}");

                    _ = ShaderHeap.Ensure(plan.EngineExe, msg => Console.WriteLine(msg), out _);
                }

                var run = launcher.Start(plan, msg => Console.WriteLine(msg));
                using var process = run.Process;
                if (opt.Detach)
                {
                    Console.WriteLine("detached; launcher will not wait for the game");
                    return 0;
                }
                if (plan.EngineMode == "native")
                {
                    Console.WriteLine("native engine starting; waiting for exit (Ctrl+C detaches, the game keeps running)");
                    var result = await EngineLauncher.WaitNativeAsync(run, onGameAttached: pid => Console.WriteLine($"native game: pid {pid}")).ConfigureAwait(false);
                    if (result.Error is not null)
                    {
                        Console.Error.WriteLine($"error: {result.Error}");
                        return result.ExitCode != 0 ? result.ExitCode : 1;
                    }
                    Console.WriteLine($"exit code: {result.ExitCode}");
                    return result.ExitCode == 0 ? 0 : 1;
                }
                Console.WriteLine($"log: {plan.LogPath}");
                Console.WriteLine($"frames: {plan.FramesPath}");
                Console.WriteLine("game running; waiting for exit (Ctrl+C detaches, the game keeps running)");
                process.WaitForExit();
                Console.WriteLine($"exit code: {process.ExitCode}");
                return process.ExitCode == 0 ? 0 : 1;
            }

            PrintHelp();
            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or FileNotFoundException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static string FormatHardware(HardwareReport r) => string.Join(Environment.NewLine, new[]
    {
        $"OS        : {r.Os} ({r.OsVersion})",
        $"CPU       : {r.Cpu} ({r.PhysicalCores} cores / {r.LogicalProcessors} threads)",
        $"RAM       : {r.RamMb} MB",
        $"GPU       : {r.GpuName} ({r.VramMb} MB VRAM) driver {r.GpuDriver}",
        $"D3D12     : {r.D3D12}",
        $"Displays  : {string.Join(", ", r.Displays)}",
        $"Profile   : {r.ProfileNote}",
    });

    private static void PrintHelp()
    {
        Console.WriteLine(
            $"""
            SuspicionLauncher {Version} - Suspicion VI own launcher (does not use Suspect-Launcher.exe)
            Engine: {EngineLauncher.EngineExeName} (our engine build; config Fidelity 30: best-picture settings, 30 fps cap, frame gen OFF)

            Usage:
              SuspicionLauncher.exe                     Open the launcher window
              SuspicionLauncher.exe --play [options]    Write config, seed cache if empty, launch our engine and wait
              SuspicionLauncher.exe --plan [options]    Print what --play would run, without launching
              SuspicionLauncher.exe --gpu [--json]      Print live hardware facts (GPU, VRAM, CPU, RAM, OS)
              SuspicionLauncher.exe --preflight [--json]  Run launch health checks; exit 1 when blocked
              SuspicionLauncher.exe --sessions [--json]   Print playtime totals and the last 10 runs
              SuspicionLauncher.exe --log-digest [--json] Print counts + top findings for the newest log
              SuspicionLauncher.exe --mods-conflicts [--json]  List files claimed by two or more mods
              SuspicionLauncher.exe --native-runtime-selftest  Check Native runtime parent/helper matching (upstream tuples)
              SuspicionLauncher.exe --list-presets      List built-in presets
              SuspicionLauncher.exe --write-config      Write the selected preset to %LOCALAPPDATA%\SuspicionVI\config\suspect.toml
              SuspicionLauncher.exe --version           Print launcher version

            Options:
              --preset <id>         Preset id (default {PresetCatalog.DefaultId}; also {PresetCatalog.UncappedId})
              --game-dir <path>     GTA6 folder (or its game\\ subfolder) holding {EngineLauncher.GameExeName} (default {LauncherSettings.DefaultGameDir})
              --engine <path>       Override {EngineLauncher.EngineExeName} (default: beside this launcher)
              --engine-mode <mode>  classic (SuspicionVI.exe, NVIDIA only) or native (Suspect Native, NVIDIA/AMD/Intel); run-only
              --frame-gen <on|off>  Frame generation 2x (experimental); default off, run-only
              --store <path>        Override store root (default %LOCALAPPDATA%\SuspicionVI)
              --no-seed-cache       Do not copy the existing reference shader cache on first run
              --no-mods             Start with SUSPECT_NO_MODS=1 and no mods folder
              --detach              With --play: return after starting the engine
              --json                With --plan/--gpu/--preflight/--sessions/--log-digest/--mods-conflicts: machine-readable output

            Store (%LOCALAPPDATA%\SuspicionVI):
              config\suspect.toml, config\launcher.json, cache\, native-cache\, data\, logs\, mods\, screenshots\, reports\, state\

            Engines (both run Fidelity 30, 30 fps cap, frame generation off by default):
              Classic  our SuspicionVI.exe fork (NVIDIA only), config fidelity30.toml, F10 overlay
              Native   installed Suspect Native starter (%LOCALAPPDATA%\Suspect\native\suspect-native.exe),
                       writes Fidelity 30 to its settings.ini/menu_style.ini, F1 menu. Override root with SUSPICION_NATIVE_ROOT (tests).
            """);
    }
}
