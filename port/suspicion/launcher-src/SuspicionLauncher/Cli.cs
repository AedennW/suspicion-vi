using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Suspicion.Launcher;

/// <summary>Command-line mode for automation and diagnostics; no arguments opens the GUI.</summary>
public static class Cli
{
    public const string Version = "3.0.0";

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
        public bool Json;
        public bool Detach;
        public bool NoSeedCache;
        public bool NoMods;
        public string? Preset;
        public string? GameDir;
        public string? Engine;
        public string? Store;
    }

    public static int Run(string[] args)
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
                case "--json": opt.Json = true; break;
                case "--detach": opt.Detach = true; break;
                case "--no-seed-cache": opt.NoSeedCache = true; break;
                case "--no-mods": opt.NoMods = true; break;
                case "--preset": opt.Preset = Next(a); break;
                case "--game-dir": opt.GameDir = Next(a); break;
                case "--engine": opt.Engine = Next(a); break;
                case "--store": opt.Store = Next(a); break;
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

            if (opt.Preflight)
            {
                if (opt.GameDir is not null)
                    settings.GameDir = gameDir;
                var report = Preflight.Run(paths, settings);
                Console.WriteLine(opt.Json ? report.ToJson() : Preflight.FormatText(report));
                return report.Blockers == 0 ? 0 : 1;
            }

            if (opt.WriteConfig && !opt.Plan && !opt.Play)
            {
                paths.EnsureDirectories();
                EngineLauncher.WriteConfig(preset, paths.ConfigFile);
                Console.WriteLine($"Wrote {paths.ConfigFile} (preset {preset.Id})");
                return 0;
            }

            if (opt.Plan || opt.Play)
            {
                var launcher = new EngineLauncher(paths);
                var plan = launcher.BuildPlan(preset, gameDir, opt.Engine, opt.NoMods, opt.NoSeedCache, seasonalFx: settings.SeasonalFx, seasonMode: settings.SeasonMode);
                if (opt.Plan)
                {
                    Console.WriteLine(opt.Json ? plan.ToJson() : plan.ToText());
                    return 0;
                }

                // --play
                foreach (var note in plan.Notes)
                    Console.WriteLine($"note: {note}");
                var seed = CacheSeeder.SeedIfNeeded(paths, !opt.NoSeedCache, msg => Console.WriteLine(msg));
                if (!seed.Seeded && !string.IsNullOrWhiteSpace(seed.Detail) && !string.IsNullOrWhiteSpace(seed.Source))
                    Console.WriteLine($"cache: {seed.Detail}");

                _ = ShaderHeap.Ensure(plan.EngineExe, msg => Console.WriteLine(msg), out _);

                var run = launcher.Start(plan, msg => Console.WriteLine(msg));
                Console.WriteLine($"log: {plan.LogPath}");
                Console.WriteLine($"frames: {plan.FramesPath}");
                using var process = run.Process;
                if (opt.Detach)
                {
                    Console.WriteLine("detached; launcher will not wait for the game");
                    return 0;
                }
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
              SuspicionLauncher.exe --list-presets      List built-in presets
              SuspicionLauncher.exe --write-config      Write the selected preset to %LOCALAPPDATA%\SuspicionVI\config\suspect.toml
              SuspicionLauncher.exe --version           Print launcher version

            Options:
              --preset <id>         Preset id (default {PresetCatalog.DefaultId}; also {PresetCatalog.UncappedId})
              --game-dir <path>     GTA6 folder (or its game\\ subfolder) holding {EngineLauncher.GameExeName} (default {LauncherSettings.DefaultGameDir})
              --engine <path>       Override {EngineLauncher.EngineExeName} (default: beside this launcher)
              --store <path>        Override store root (default %LOCALAPPDATA%\SuspicionVI)
              --no-seed-cache       Do not copy the existing reference shader cache on first run
              --no-mods             Start with SUSPECT_NO_MODS=1 and no mods folder
              --detach              With --play: return after starting the engine
              --json                With --plan/--gpu/--preflight/--sessions/--log-digest/--mods-conflicts: machine-readable output

            Store (%LOCALAPPDATA%\SuspicionVI):
              config\suspect.toml, config\launcher.json, cache\, data\, logs\, mods\, screenshots\, reports\, state\
            """);
    }
}
