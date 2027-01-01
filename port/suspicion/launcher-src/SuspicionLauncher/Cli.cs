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
        public bool CheckUpdates;
        public bool UpdateDownload;
        public bool UpdateApply;
        public bool Relaunch;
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
        public string? Target;
        public string? Staged;
        public string? Sums;
        public string? Sha256;
        public string? WaitPid;
        public string? Log;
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
                case "--check-updates": opt.CheckUpdates = true; break;
                case "--update-download": opt.UpdateDownload = true; break;
                case "--update-apply": opt.UpdateApply = true; break;
                case "--target": opt.Target = Next(a); break;
                case "--staged": opt.Staged = Next(a); break;
                case "--sums": opt.Sums = Next(a); break;
                case "--sha256": opt.Sha256 = Next(a); break;
                case "--wait-pid": opt.WaitPid = Next(a); break;
                case "--relaunch": opt.Relaunch = true; break;
                case "--log": opt.Log = Next(a); break;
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

            if (opt.CheckUpdates)
                return await RunCheckUpdatesAsync(opt.Json).ConfigureAwait(false);

            if (opt.UpdateApply)
            {
                int waitPid = 0;
                if (!string.IsNullOrWhiteSpace(opt.WaitPid) &&
                    (!int.TryParse(opt.WaitPid, NumberStyles.Integer, CultureInfo.InvariantCulture, out waitPid) || waitPid < 0))
                {
                    Console.Error.WriteLine("error: --wait-pid must be a non-negative integer");
                    return 2;
                }
                if (string.IsNullOrWhiteSpace(opt.Target))
                {
                    Console.Error.WriteLine("error: --update-apply needs --target <installDir>");
                    return 2;
                }
                var applyPaths = LauncherPaths.Create(opt.Store);
                return RunUpdateApply(applyPaths, opt, waitPid);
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

            if (opt.UpdateDownload)
                return await RunUpdateDownloadAsync(paths, opt.Json).ConfigureAwait(false);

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

    private sealed class UpdateCheckJson
    {
        public string Current { get; set; } = string.Empty;
        public string? Latest { get; set; }
        public bool Available { get; set; }
        public string Tag { get; set; } = string.Empty;
        public string Asset { get; set; } = string.Empty;
        public long Size { get; set; }
        public string Sha256 { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
    }

    private sealed class UpdateDownloadJson
    {
        public string State { get; set; } = string.Empty;
        public string Version { get; set; } = string.Empty;
        public string Zip { get; set; } = string.Empty;
        public string Sha256 { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
    }

    private sealed class UpdateApplyJson
    {
        public bool Ok { get; set; }
        public string Target { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
    }

    private static async Task<int> RunCheckUpdatesAsync(bool json)
    {
        // --check-updates is read-only: no store access, no cache, compared against the compiled-in version.
        var current = Brand.Version;
        UpdateCheck check;
        try
        {
            check = await Updater.CheckAsync(current, null, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or JsonException or HttpRequestException or FormatException or NotSupportedException or ArgumentException or OperationCanceledException)
        {
            check = new UpdateCheck(false, false, null, UpdateState.Failed, ex.Message, null);
        }
        if (!check.Ok || check.Info is null)
        {
            var msg = string.IsNullOrWhiteSpace(check.Message) ? "Update check failed." : check.Message;
            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new UpdateCheckJson
                {
                    Current = current,
                    Latest = null,
                    Available = false,
                    Tag = string.Empty,
                    Asset = string.Empty,
                    Size = 0,
                    Sha256 = string.Empty,
                    Message = msg,
                }, LauncherJson.Camel));
            }
            else
            {
                Console.Error.WriteLine($"error: {msg}");
            }
            return 1;
        }
        var info = check.Info;
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new UpdateCheckJson
            {
                Current = current,
                Latest = info.Version,
                Available = check.Available,
                Tag = info.Tag,
                Asset = info.Zip.Name,
                Size = info.Zip.Size,
                Sha256 = info.Sha256,
                Message = check.Message,
            }, LauncherJson.Camel));
        }
        else if (check.Available)
        {
            Console.WriteLine($"current {current} / latest {info.Version} / update available ({info.Zip.Name}, {info.Zip.Size} bytes)");
        }
        else
        {
            Console.WriteLine($"up to date ({current})");
        }
        return check.Available ? 10 : 0;
    }

    private static async Task<int> RunUpdateDownloadAsync(LauncherPaths paths, bool json)
    {
        var current = Updater.CurrentVersion();
        var state = "failed";
        var version = current;
        var zip = string.Empty;
        var sha = string.Empty;
        var message = string.Empty;
        var exit = 1;
        try
        {
            var cache = Updater.ReadCache(paths);
            var check = await Updater.CheckAsync(current, cache, CancellationToken.None).ConfigureAwait(false);
            if (!check.Ok || check.Info is null)
            {
                message = string.IsNullOrWhiteSpace(check.Message) ? "Update check failed." : check.Message;
            }
            else
            {
                var info = check.Info;
                Updater.WriteCache(paths, new UpdateCacheEntry(check.ETag, DateTime.UtcNow, info));
                if (!check.Available)
                {
                    state = "uptodate";
                    version = current;
                    message = $"You're on the latest version ({current}).";
                    exit = 0;
                }
                else
                {
                    version = info.Version;
                    var zipPath = Updater.StageZipPath(paths, info.Version);
                    var stageDir = Path.GetDirectoryName(zipPath)!;
                    Directory.CreateDirectory(stageDir);

                    var shaText = await Updater.DownloadTextAsync(info.ShaAsset, Updater.ShaCapBytes, CancellationToken.None).ConfigureAwait(false);
                    var hex = Updater.ReadSha256Asset(shaText);
                    if (!string.Equals(hex, info.Sha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Update checksums disagree — skipped.");
                    var sumsText = await Updater.DownloadTextAsync(info.SumsAsset, Updater.SumsCapBytes, CancellationToken.None).ConfigureAwait(false);
                    var sumsPath = Path.Combine(stageDir, "SHA256SUMS.txt");
                    var shaName = Path.GetFileName(info.ShaAsset.Name);
                    if (string.IsNullOrWhiteSpace(shaName) || shaName.IndexOfAny(['/', '\\']) >= 0 || shaName.Contains("..", StringComparison.Ordinal))
                        shaName = info.Zip.Name + ".sha256";
                    var shaAssetPath = Path.Combine(stageDir, shaName);
                    File.WriteAllText(sumsPath, sumsText, new System.Text.UTF8Encoding(false));
                    File.WriteAllText(shaAssetPath, shaText, new System.Text.UTF8Encoding(false));

                    await Updater.DownloadAsync(info, zipPath, null, CancellationToken.None).ConfigureAwait(false);
                    if (!await Updater.VerifySha256Async(zipPath, info.Sha256, CancellationToken.None).ConfigureAwait(false))
                    {
                        Updater.TryDeleteFile(zipPath);
                        throw new InvalidOperationException("Update file failed verification — discarded.");
                    }
                    Updater.WriteReady(paths, info, sumsPath, shaAssetPath);
                    state = "ready";
                    zip = zipPath;
                    sha = info.Sha256;
                    message = $"Update {info.Version} is ready — restart to install.";
                    exit = 0;
                }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or HttpRequestException or JsonException or FormatException or NotSupportedException or ArgumentException or OperationCanceledException)
        {
            state = "failed";
            message = string.IsNullOrWhiteSpace(ex.Message) ? "Update failed." : ex.Message;
            exit = 1;
        }
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new UpdateDownloadJson
            {
                State = state,
                Version = version,
                Zip = zip,
                Sha256 = sha,
                Message = message,
            }, LauncherJson.Camel));
        }
        else if (state == "ready")
        {
            Console.WriteLine($"ready {version} -> {zip}");
        }
        else if (state == "uptodate")
        {
            Console.WriteLine($"up to date ({current})");
        }
        else
        {
            Console.Error.WriteLine($"error: {message}");
        }
        return exit;
    }

    private static string? NewestStagedZip(LauncherPaths paths)
    {
        try
        {
            var updates = Updater.UpdatesDir(paths);
            if (!Directory.Exists(updates))
                return null;
            string? best = null;
            string? bestVersion = null;
            foreach (var dir in Directory.GetDirectories(updates))
            {
                var ver = Path.GetFileName(dir);
                try
                {
                    if (Updater.CompareVersions(ver, "0.0.0") < 0)
                        continue;
                }
                catch (FormatException)
                {
                    continue;
                }
                var candidate = Path.Combine(dir, $"SuspicionVI-{ver}-win-x64.zip");
                if (!File.Exists(candidate))
                    continue;
                if (bestVersion is null || Updater.CompareVersions(ver, bestVersion) > 0)
                {
                    bestVersion = ver;
                    best = candidate;
                }
            }
            return best;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static int RunUpdateApply(LauncherPaths paths, Options opt, int waitPid)
    {
        var target = opt.Target ?? string.Empty;
        string? staged;
        string sums;
        string logPath;
        try
        {
            if (!string.IsNullOrWhiteSpace(opt.Staged))
                staged = Path.GetFullPath(opt.Staged);
            else
                staged = NewestStagedZip(paths);
            if (string.IsNullOrWhiteSpace(staged) || !File.Exists(staged))
            {
                const string missing = "staged update was not found";
                if (opt.Json)
                    Console.WriteLine(JsonSerializer.Serialize(new UpdateApplyJson { Ok = false, Target = target, Message = missing }, LauncherJson.Camel));
                else
                    Console.Error.WriteLine($"error: {missing}");
                return 1;
            }
            sums = string.IsNullOrWhiteSpace(opt.Sums)
                ? Path.Combine(Path.GetDirectoryName(staged)!, "SHA256SUMS.txt")
                : Path.GetFullPath(opt.Sums);
            logPath = string.IsNullOrWhiteSpace(opt.Log)
                ? Path.Combine(paths.LogsDir, "update.log")
                : Path.GetFullPath(opt.Log);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            var msg = "invalid path: " + ex.Message;
            if (opt.Json)
                Console.WriteLine(JsonSerializer.Serialize(new UpdateApplyJson { Ok = false, Target = target, Message = msg }, LauncherJson.Camel));
            else
                Console.Error.WriteLine($"error: {msg}");
            return 2;
        }
        if (!File.Exists(sums))
        {
            const string missing = "SHA256SUMS.txt was not found";
            if (opt.Json)
                Console.WriteLine(JsonSerializer.Serialize(new UpdateApplyJson { Ok = false, Target = target, Message = missing }, LauncherJson.Camel));
            else
                Console.Error.WriteLine($"error: {missing}");
            return 1;
        }
        var code = Updater.Apply(staged, sums, target, waitPid, opt.Relaunch, logPath, noRelaunch: false, expectedSha: opt.Sha256);
        if (code == 0)
        {
            if (opt.Json)
                Console.WriteLine(JsonSerializer.Serialize(new UpdateApplyJson { Ok = true, Target = target, Message = "applied" }, LauncherJson.Camel));
            else
                Console.WriteLine($"applied to {target}");
        }
        else
        {
            var msg = string.IsNullOrWhiteSpace(Updater.LastApplyMessage) ? "update failed" : Updater.LastApplyMessage;
            if (opt.Json)
                Console.WriteLine(JsonSerializer.Serialize(new UpdateApplyJson { Ok = false, Target = target, Message = msg }, LauncherJson.Camel));
            else
                Console.Error.WriteLine($"error: {msg}");
        }
        return code;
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
              SuspicionLauncher.exe --check-updates [--json]  Check GitHub for a newer release (exit 10 = update available)
              SuspicionLauncher.exe --update-download [--json] Download, verify and stage the latest update in the store
              SuspicionLauncher.exe --update-apply --target <dir> [options]  Apply a staged update (update helper)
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
              --json                With --plan/--gpu/--preflight/--sessions/--log-digest/--mods-conflicts/--check-updates/--update-download/--update-apply: machine-readable output
              --target <dir>        With --update-apply: install folder to swap
              --staged <zip>        With --update-apply: staged update zip (default newest under the store's updates folder)
              --sums <file>         With --update-apply: SHA256SUMS.txt path (default beside the staged zip)
              --sha256 <hex>        With --update-apply: expected zip SHA-256 (default sibling ready.json or .sha256)
              --wait-pid <pid>      With --update-apply: wait for this launcher pid to exit before swapping
              --relaunch            With --update-apply: start the updated launcher after a successful swap
              --log <file>          With --update-apply: update.log path (default logs\update.log under the store)

            Store (%LOCALAPPDATA%\SuspicionVI):
              config\suspect.toml, config\launcher.json, cache\, native-cache\, data\, logs\, mods\, screenshots\, reports\, state\, updates\

            Engines (both run Fidelity 30, 30 fps cap, frame generation off by default):
              Classic  our SuspicionVI.exe fork (NVIDIA only), config fidelity30.toml, F10 overlay
              Native   installed Suspect Native starter (%LOCALAPPDATA%\Suspect\native\suspect-native.exe),
                       writes Fidelity 30 to its settings.ini/menu_style.ini, F1 menu. Override root with SUSPICION_NATIVE_ROOT (tests).
            """);
    }
}
