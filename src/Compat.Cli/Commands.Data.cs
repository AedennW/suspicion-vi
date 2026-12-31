using System.Globalization;
using System.Text.Json;
using CompatLab.Core;
using CompatLab.Core.Benchmarks;
using CompatLab.Core.Logging;
using CompatLab.Core.Models;
using CompatLab.Core.Plugins;
using CompatLab.Core.Settings;
using CompatLab.Core.Updates;
using CompatLab.Core.Workspace;

namespace CompatLab.Cli;

public static partial class Commands
{
    public static int Settings(CliContext ctx, List<string> args)
    {
        if (args.Count == 0)
        {
            ctx.Error.WriteLine("Usage: settings show | validate <file> | backup | list-backups | restore <name> | reset --yes");
            return 2;
        }

        var store = ctx.CreateSettingsStore();
        var sub = args[0].ToLowerInvariant();
        switch (sub)
        {
            case "path":
            {
                if (ctx.Json)
                    ctx.WriteJson(new { settingsFile = ctx.Guard.RedactPath(ctx.Paths.SettingsFile), backups = ctx.Guard.RedactPath(ctx.Paths.BackupsDir) });
                else
                {
                    ctx.Output.WriteLine("Settings file: " + ctx.Guard.RedactPath(ctx.Paths.SettingsFile));
                    ctx.Output.WriteLine("Backups folder: " + ctx.Guard.RedactPath(ctx.Paths.BackupsDir));
                }
                return 0;
            }
            case "show":
            {
                var result = ctx.LoadSettings(store);
                if (ctx.Json)
                {
                    ctx.WriteJson(new
                    {
                        status = result.Status.ToString(),
                        backupUsed = result.BackupUsed is null ? null : Path.GetFileName(result.BackupUsed),
                        originalPreserved = result.OriginalPreserved,
                        issues = result.Issues,
                        settings = result.Settings,
                    });
                }
                else
                {
                    ctx.Output.WriteLine($"Settings status: {result.Status}");
                    if (result.BackupUsed is not null) ctx.Output.WriteLine("Recovered from backup: " + Path.GetFileName(result.BackupUsed));
                    if (result.OriginalPreserved) ctx.Output.WriteLine("Original file preserved: yes");
                    foreach (var issue in result.Issues)
                        ctx.Output.WriteLine($"  [{issue.Severity}] {issue.Path}: {issue.Message}");
                    ctx.Output.WriteLine();
                    ctx.Output.WriteLine(JsonSerializer.Serialize(result.Settings, SettingsJson.Options));
                }
                return result.Status is SettingsLoadStatus.Failed or SettingsLoadStatus.LoadedWithIssues ? 1 : 0;
            }
            case "validate":
            {
                if (args.Count < 2) { ctx.Error.WriteLine("Usage: settings validate <file>"); return 2; }
                if (!File.Exists(args[1])) { ctx.Error.WriteLine("Settings file was not found."); return 1; }
                SettingsCodecResult decoded;
                try
                {
                    var info = new FileInfo(args[1]);
                    if (info.Length > 1024 * 1024) { ctx.Error.WriteLine("Settings file exceeds the 1 MiB validation cap."); return 1; }
                    decoded = SettingsCodec.Decode(File.ReadAllText(args[1]));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    ctx.Error.WriteLine("Settings file could not be read: " + ex.Message);
                    return 1;
                }
                var hasErrors = SettingsValidator.HasErrors(decoded.Issues);
                if (ctx.Json)
                {
                    ctx.WriteJson(new
                    {
                        success = decoded.Success && !hasErrors,
                        decoded.Migrated,
                        decoded.Error,
                        issues = decoded.Issues,
                        schemaVersion = decoded.Settings.SchemaVersion,
                    });
                }
                else
                {
                    ctx.Output.WriteLine(decoded.Success && !hasErrors
                        ? $"Valid settings ({decoded.Issues.Count} informational issue(s), migrated={decoded.Migrated})."
                        : $"Invalid settings: {decoded.Error ?? "validation failed"}");
                    foreach (var issue in decoded.Issues)
                        ctx.Output.WriteLine($"  [{issue.Severity}] {issue.Path}: {issue.Message}");
                }
                return decoded.Success && !hasErrors ? 0 : 1;
            }
            case "backup":
            {
                var loaded = ctx.LoadSettings(store);
                if (loaded.Status is SettingsLoadStatus.Failed)
                {
                    ctx.Error.WriteLine("The current settings file is invalid and was not overwritten. Restore a valid backup or run 'settings reset --yes' instead.");
                    return 1;
                }
                var saved = store.Save(loaded.Settings);
                if (ctx.Json)
                    ctx.WriteJson(new { success = saved.Success, error = saved.Error, backupPath = saved.BackupPath is null ? null : ctx.Guard.RedactPath(saved.BackupPath) });
                else if (saved.Success)
                {
                    ctx.Output.WriteLine("Settings validated and saved atomically.");
                    ctx.Output.WriteLine(saved.BackupPath is null ? "No previous settings file existed, so no backup was needed." : "Previous settings backed up: " + Path.GetFileName(saved.BackupPath));
                }
                else ctx.Error.WriteLine("Settings could not be saved: " + saved.Error);
                return saved.Success ? 0 : 1;
            }
            case "list-backups":
            {
                var backups = store.ListBackups();
                if (ctx.Json)
                    ctx.WriteJson(backups.Select(b => new { fileName = b.FileName, sizeBytes = b.SizeBytes, modifiedUtc = b.ModifiedUtc, valid = b.Valid, note = b.Note }).ToList());
                else if (backups.Count == 0) ctx.Output.WriteLine("No settings backups exist yet.");
                else
                {
                    foreach (var b in backups)
                        ctx.Output.WriteLine($"{b.FileName}  {b.SizeBytes} bytes  {b.ModifiedUtc:O}  valid={b.Valid}  {b.Note}");
                }
                return 0;
            }
            case "restore":
            {
                if (args.Count < 2) { ctx.Error.WriteLine("Usage: settings restore <backup-file-name>"); return 2; }
                var restored = store.RestoreBackup(args[1]);
                if (ctx.Json)
                    ctx.WriteJson(new { success = restored.Success, error = restored.Error, backupPath = restored.BackupPath is null ? null : ctx.Guard.RedactPath(restored.BackupPath) });
                else if (restored.Success)
                    ctx.Output.WriteLine($"Restored '{args[1]}' atomically. Previous live settings were backed up first.");
                else ctx.Error.WriteLine("Restore failed: " + restored.Error);
                return restored.Success ? 0 : 1;
            }
            case "reset":
            {
                if (!args.Contains("--yes", StringComparer.OrdinalIgnoreCase))
                {
                    ctx.Error.WriteLine("Reset replaces your settings with documented defaults. Re-run with --yes to confirm.");
                    return 2;
                }
                var saved = store.Save(AppSettings.CreateDefault());
                if (ctx.Json) ctx.WriteJson(new { success = saved.Success, error = saved.Error, backupPath = saved.BackupPath is null ? null : ctx.Guard.RedactPath(saved.BackupPath) });
                else if (saved.Success)
                {
                    ctx.Output.WriteLine("Settings reset to defaults and saved atomically.");
                    if (saved.BackupPath is not null) ctx.Output.WriteLine("Previous settings backed up: " + Path.GetFileName(saved.BackupPath));
                }
                else ctx.Error.WriteLine("Reset failed: " + saved.Error);
                return saved.Success ? 0 : 1;
            }
            default:
                ctx.Error.WriteLine($"Unknown settings subcommand '{sub}'.");
                return 2;
        }
    }

    private static bool TryLoadBenchmark(string path, out BenchmarkRecord? record, out string error)
    {
        record = null;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            error = "Benchmark file was not found.";
            return false;
        }
        try
        {
            var info = new FileInfo(path);
            if (info.Length > 64L * 1024 * 1024)
            {
                error = "Benchmark file exceeds the 64 MiB read cap.";
                return false;
            }
            var text = File.ReadAllText(path);
            record = JsonSerializer.Deserialize<BenchmarkRecord>(text, BenchmarkJson.Options);
            if (record is null)
            {
                error = "Benchmark file did not contain a record.";
                return false;
            }
            return true;
        }
        catch (JsonException ex)
        {
            error = "Benchmark file is not valid: " + ex.Message;
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = "Benchmark file could not be read: " + ex.Message;
            return false;
        }
    }

    private static void PrintBenchmarkValidity(CliContext ctx, BenchmarkRecord record)
    {
        var analysis = FrameTimeAnalyzer.Analyze(record.FrameTimesMs ?? []);
        var validation = BenchmarkValidator.Validate(record);
        if (ctx.Json)
        {
            ctx.WriteJson(new
            {
                valid = analysis.Valid && validation.IsValid,
                analysis,
                validation,
                record,
            });
            return;
        }
        ctx.Output.WriteLine($"Test: {record.TestId}  scene {record.SceneId} v{record.SceneVersion}  {record.Width}x{record.Height}  backend {record.Backend}");
        ctx.Output.WriteLine($"Timestamp: {record.TimestampUtc:O}  V-Sync={record.VSync}  frameCap={record.FrameCapFps}");
        ctx.Output.WriteLine($"Hardware: {record.Hardware.Gpu} / {record.Hardware.Cpu} ({record.Hardware.LogicalProcessors} logical) / driver {record.Driver.Version}");
        if (analysis.Summary is { } s)
        {
            ctx.Output.WriteLine($"Samples: {s.SampleCount} over {s.DurationSeconds:F2} s");
            ctx.Output.WriteLine($"Average: {s.AverageFps:F2} FPS ({s.AverageFrameTimeMs:F3} ms)");
            ctx.Output.WriteLine($"1% low: {s.OnePercentLowFps:F2} FPS (P99 {s.P99FrameTimeMs:F3} ms); 0.1% low: {s.ZeroPointOnePercentLowFps:F2} FPS (P99.9 {s.P999FrameTimeMs:F3} ms)");
            ctx.Output.WriteLine($"Median: {s.MedianFrameTimeMs:F3} ms; P95: {s.P95FrameTimeMs:F3} ms; min/max: {s.MinFrameTimeMs:F3}/{s.MaxFrameTimeMs:F3} ms; stddev: {s.FrameTimeStdDevMs:F3} ms");
        }
        else
        {
            ctx.Output.WriteLine("Frame samples are not analysable:");
            foreach (var issue in analysis.Issues) ctx.Output.WriteLine("  - " + issue);
        }
        ctx.Output.WriteLine(validation.IsValid ? "Validation: valid" : "Validation: INVALID");
        foreach (var e in validation.Errors) ctx.Output.WriteLine("  error: " + e);
        foreach (var w in validation.Warnings.Concat(analysis.Issues)) ctx.Output.WriteLine("  warning: " + w);
        ctx.Output.WriteLine("Note: FPS describes only this synthetic testbed scene on this machine; it is not a game performance prediction.");
    }

    public static int Bench(CliContext ctx, List<string> args)
    {
        if (args.Count == 0)
        {
            ctx.Error.WriteLine("Usage: bench analyze <file> | import <file> | list | compare <a> <b> | csv <file> | summary-csv");
            return 2;
        }
        var store = new BenchmarkStore(ctx.Paths, ctx.Guard, ctx.Clock, ctx.Logger);
        var sub = args[0].ToLowerInvariant();
        switch (sub)
        {
            case "analyze":
            {
                if (args.Count < 2) { ctx.Error.WriteLine("Usage: bench analyze <file>"); return 2; }
                if (!TryLoadBenchmark(args[1], out var record, out var error) || record is null)
                {
                    ctx.Error.WriteLine(error);
                    return 1;
                }
                PrintBenchmarkValidity(ctx, record);
                var analysis = FrameTimeAnalyzer.Analyze(record.FrameTimesMs ?? []);
                var validation = BenchmarkValidator.Validate(record);
                return analysis.Valid && validation.IsValid ? 0 : 1;
            }
            case "import":
            {
                if (args.Count < 2) { ctx.Error.WriteLine("Usage: bench import <file>"); return 2; }
                var result = store.ImportFile(args[1]);
                if (ctx.Json)
                {
                    ctx.WriteJson(new
                    {
                        success = result.Success,
                        storedPath = result.StoredPath is null ? null : ctx.Guard.RedactPath(result.StoredPath),
                        errors = result.Errors,
                        warnings = result.Warnings,
                        record = result.Record,
                    });
                }
                else if (result.Success)
                {
                    ctx.Output.WriteLine("Benchmark imported: " + ctx.Guard.RedactPath(result.StoredPath ?? string.Empty));
                    if (result.Record?.Summary is { } s)
                        ctx.Output.WriteLine($"Samples: {s.SampleCount}; average {s.AverageFps:F2} FPS; 1% low {s.OnePercentLowFps:F2} FPS");
                    foreach (var w in result.Warnings) ctx.Output.WriteLine("  warning: " + w);
                }
                else
                {
                    ctx.Error.WriteLine("Benchmark import failed. The source file was not modified.");
                    foreach (var e in result.Errors) ctx.Error.WriteLine("  - " + e);
                    foreach (var w in result.Warnings) ctx.Error.WriteLine("  warning: " + w);
                }
                return result.Success ? 0 : 1;
            }
            case "list":
            {
                var library = store.LoadLibrary();
                if (ctx.Json)
                {
                    ctx.WriteJson(new { records = library.Records, unreadableFiles = library.UnreadableFiles.Select(f => ctx.Guard.RedactPath(f)).ToList() });
                }
                else
                {
                    if (library.Records.Count == 0) ctx.Output.WriteLine("No stored benchmark records.");
                    var index = 0;
                    foreach (var r in library.Records.OrderByDescending(r => r.TimestampUtc))
                    {
                        var avg = r.Summary?.AverageFps ?? 0;
                        var low = r.Summary?.OnePercentLowFps ?? 0;
                        ctx.Output.WriteLine($"{++index,2}. {r.TestId}  {r.TimestampUtc:yyyy-MM-dd HH:mm:ss}Z  avg={avg:F2} FPS  1%low={low:F2} FPS  {r.Width}x{r.Height}  complete={r.Validity.Complete}");
                    }
                    if (library.UnreadableFiles.Count > 0)
                        ctx.Output.WriteLine($"Unreadable files preserved untouched: {library.UnreadableFiles.Count}");
                }
                return 0;
            }
            case "compare":
            {
                if (args.Count < 3) { ctx.Error.WriteLine("Usage: bench compare <a.json> <b.json>"); return 2; }
                if (!TryLoadBenchmark(args[1], out var a, out var errorA) || a is null) { ctx.Error.WriteLine("A: " + errorA); return 1; }
                if (!TryLoadBenchmark(args[2], out var b, out var errorB) || b is null) { ctx.Error.WriteLine("B: " + errorB); return 1; }
                var result = BenchmarkComparer.Compare(a, b);
                if (ctx.Json) ctx.WriteJson(result);
                else
                {
                    ctx.Output.WriteLine($"Comparable: {result.IsComparable}");
                    if (result.IsComparable)
                    {
                        ctx.Output.WriteLine($"Average FPS delta (B - A): {result.AverageFpsDelta:+0.00;-0.00;0.00}");
                        ctx.Output.WriteLine($"1% low FPS delta (B - A): {result.OnePercentLowDelta:+0.00;-0.00;0.00}");
                    }
                    foreach (var d in result.BlockingDifferences) ctx.Output.WriteLine("  blocking: " + d);
                    foreach (var d in result.AdvisoryDifferences) ctx.Output.WriteLine("  advisory: " + d);
                    if (!result.IsComparable) ctx.Output.WriteLine("Records differ in blocking conditions; deltas are withheld.");
                }
                return 0;
            }
            case "csv":
            {
                if (args.Count < 2) { ctx.Error.WriteLine("Usage: bench csv <file>"); return 2; }
                if (!TryLoadBenchmark(args[1], out var record, out var error) || record is null) { ctx.Error.WriteLine(error); return 1; }
                ctx.Output.Write(BenchmarkStore.ToCsv(record));
                return 0;
            }
            case "summary-csv":
            {
                var library = store.LoadLibrary();
                ctx.Output.Write(BenchmarkStore.SummaryToCsv(library.Records));
                return 0;
            }
            default:
                ctx.Error.WriteLine($"Unknown bench subcommand '{sub}'.");
                return 2;
        }
    }

    public static int Plugin(CliContext ctx, List<string> args)
    {
        if (args.Count == 0)
        {
            ctx.Error.WriteLine("Usage: plugin validate <manifest.json> | plugin list [--dir <path>]");
            return 2;
        }
        if (args[0].Equals("list", StringComparison.OrdinalIgnoreCase))
            return PluginList(ctx, args.Skip(1).ToList());
        if (args.Count < 2 || !args[0].Equals("validate", StringComparison.OrdinalIgnoreCase))
        {
            ctx.Error.WriteLine("Usage: plugin validate <manifest.json> | plugin list [--dir <path>]");
            return 2;
        }
        var path = args[1];
        if (!File.Exists(path))
        {
            ctx.Error.WriteLine("Plugin manifest was not found.");
            return 1;
        }
        string json;
        try
        {
            var info = new FileInfo(path);
            if (info.Length > 1024 * 1024)
            {
                ctx.Error.WriteLine("Plugin manifest exceeds the 1 MiB read cap.");
                return 1;
            }
            json = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ctx.Error.WriteLine("Plugin manifest could not be read: " + ex.Message);
            return 1;
        }

        var result = PluginManifestValidator.ValidateJson(json, AppInfo.Version);
        ctx.Logger.Log(LogLevel.Info, "plugins", "validate", new Dictionary<string, string?> { ["valid"] = result.IsValid.ToString() });
        if (ctx.Json) ctx.WriteJson(result);
        else
        {
            ctx.Output.WriteLine(result.IsValid ? "Plugin manifest is valid." : "Plugin manifest is INVALID.");
            if (result.Manifest is { } m)
                ctx.Output.WriteLine($"Plugin: {m.Name} ({m.Id}) v{m.Version}; requires launcher {m.MinLauncherVersion}; entry point: {m.EntryPoint ?? "(none declared)"}");
            foreach (var e in result.Errors) ctx.Output.WriteLine("  error: " + e);
            foreach (var w in result.Warnings) ctx.Output.WriteLine("  warning: " + w);
            foreach (var p in result.ApprovedSafePermissions) ctx.Output.WriteLine("  safe: " + p + " — " + PluginPermissions.Describe(p));
            foreach (var p in result.PendingElevatedPermissions) ctx.Output.WriteLine("  elevated (requires approval; runtime not implemented): " + p + " — " + PluginPermissions.Describe(p));
            foreach (var p in result.ForbiddenPermissions) ctx.Output.WriteLine("  forbidden: " + p + " — " + PluginPermissions.Describe(p));
            ctx.Output.WriteLine(result.RuntimeNote);
        }
        return result.IsValid ? 0 : 1;
    }

    public static int Update(CliContext ctx, List<string> args)
    {
        if (args.Count < 2)
        {
            ctx.Error.WriteLine("Usage: update verify <manifest.json> [--artifact <file>] | update stage <manifest.json> --artifact <file> --yes");
            return 2;
        }
        var sub = args[0].ToLowerInvariant();
        var manifestPath = args[1];
        string? artifactPath = null;
        var confirmed = false;
        for (var i = 2; i < args.Count; i++)
        {
            if (args[i] == "--artifact" && i + 1 < args.Count) artifactPath = args[++i];
            else if (args[i] == "--yes") confirmed = true;
            else { ctx.Error.WriteLine($"Unknown option '{args[i]}'."); return 2; }
        }
        if (!File.Exists(manifestPath))
        {
            ctx.Error.WriteLine("Update manifest was not found.");
            return 1;
        }
        string manifestJson;
        try
        {
            if (new FileInfo(manifestPath).Length > 1024 * 1024)
            {
                ctx.Error.WriteLine("Update manifest exceeds the 1 MiB read cap.");
                return 1;
            }
            manifestJson = File.ReadAllText(manifestPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ctx.Error.WriteLine("Update manifest could not be read: " + ex.Message);
            return 1;
        }

        var verification = UpdateManifestVerifier.VerifyManifestAndArtifact(manifestJson, artifactPath, AppInfo.Version);
        if (sub == "verify")
        {
            ctx.Logger.Log(LogLevel.Info, "updates", "verify", new Dictionary<string, string?> { ["status"] = verification.Status.ToString(), ["verified"] = verification.IsVerified.ToString() });
            if (ctx.Json) ctx.WriteJson(verification);
            else
            {
                ctx.Output.WriteLine($"Verification status: {verification.Status} (verified={verification.IsVerified})");
                ctx.Output.WriteLine(verification.Message);
                foreach (var issue in verification.Issues) ctx.Output.WriteLine("  - " + issue);
                if (verification.ComputedSha256 is not null) ctx.Output.WriteLine("Computed SHA-256: " + verification.ComputedSha256);
                ctx.Output.WriteLine("Offline only: no network request was made and nothing was downloaded.");
            }
            return verification.IsVerified ? 0 : 1;
        }

        if (sub == "stage")
        {
            if (artifactPath is null)
            {
                ctx.Error.WriteLine("update stage requires --artifact <file>.");
                return 2;
            }
            if (!confirmed)
            {
                ctx.Error.WriteLine("Staging copies the verified artifact into artifacts/updates/<version>/. Re-run with --yes to confirm.");
                return 2;
            }
            var staged = UpdateManifestVerifier.Stage(verification, artifactPath, ctx.Paths, ctx.Guard);
            ctx.Logger.Log(staged.Success ? LogLevel.Info : LogLevel.Warn, "updates", "stage", new Dictionary<string, string?> { ["success"] = staged.Success.ToString() });
            if (ctx.Json)
                ctx.WriteJson(new { success = staged.Success, message = staged.Message, stagedPath = staged.StagedPath is null ? null : ctx.Guard.RedactPath(staged.StagedPath), verification = verification.Status.ToString() });
            else
            {
                ctx.Output.WriteLine(staged.Message);
                if (staged.StagedPath is not null) ctx.Output.WriteLine("Staged at: " + ctx.Guard.RedactPath(staged.StagedPath));
            }
            return staged.Success ? 0 : 1;
        }

        ctx.Error.WriteLine($"Unknown update subcommand '{sub}'.");
        return 2;
    }
}
