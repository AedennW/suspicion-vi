using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CompatLab.Core;
using CompatLab.Core.Benchmarks;
using CompatLab.Core.Capabilities;
using CompatLab.Core.Diagnostics;
using CompatLab.Core.Diff;
using CompatLab.Core.Logging;
using CompatLab.Core.Models;
using CompatLab.Core.Plugins;
using CompatLab.Core.Settings;
using CompatLab.Core.Targets;
using CompatLab.Core.Updates;
using CompatLab.Core.Workspace;
using CompatLab.Platform;

namespace CompatLab.Cli;

public static partial class Commands
{
    public static int Bootstrap(CliContext ctx)
    {
        var missing = new List<string>();
        foreach (var dir in ctx.Paths.StandardDirectories)
        {
            var check = ctx.Guard.ValidateUnderRoot(dir);
            if (!check.IsValid)
            {
                ctx.Error.WriteLine($"Rejected directory outside workspace: {dir}");
                return 1;
            }
            if (!Directory.Exists(dir)) missing.Add(Path.GetFileName(dir));
        }

        if (ctx.Json)
        {
            ctx.WriteJson(new
            {
                workspace = ctx.Paths.Root,
                marker = File.Exists(Path.Combine(ctx.Paths.Root, WorkspacePaths.MarkerFileName)),
                directories = ctx.Paths.StandardDirectories.Select(d => ctx.Guard.RedactPath(d)).ToList(),
                missing,
            });
        }
        else
        {
            ctx.Output.WriteLine($"Workspace ready: {ctx.Paths.Root}");
            ctx.Output.WriteLine($"Marker present: {File.Exists(Path.Combine(ctx.Paths.Root, WorkspacePaths.MarkerFileName))}");
            ctx.Output.WriteLine($"Standard directories: {ctx.Paths.StandardDirectories.Count}");
            ctx.Output.WriteLine(missing.Count == 0 ? "All standard directories exist." : "Missing: " + string.Join(", ", missing));
        }
        return missing.Count == 0 ? 0 : 1;
    }

    public static int Env(CliContext ctx)
    {
        var snapshot = ProbeHardware(ctx);
        if (ctx.Json)
        {
            ctx.WriteJson(snapshot);
            return 0;
        }

        ctx.Output.WriteLine($"Hardware snapshot ({snapshot.ProbeVersion}) at {snapshot.CapturedUtc:O}");
        ctx.Output.WriteLine($"OS: {snapshot.OsCaption} ({snapshot.OsVersion}) {snapshot.Architecture}");
        ctx.Output.WriteLine($"CPU: {snapshot.CpuName} — {snapshot.PhysicalCores} cores / {snapshot.LogicalProcessors} logical");
        ctx.Output.WriteLine($"Memory: {FormatBytes(snapshot.TotalMemoryBytes)}");
        foreach (var gpu in snapshot.Gpus)
        {
            ctx.Output.WriteLine($"GPU {gpu.Index}: {gpu.Name} [vendor 0x{gpu.VendorId:X4}, device 0x{gpu.DeviceId:X4}] driver {gpu.DriverVersion}; dedicated {FormatBytes(gpu.DedicatedVideoMemoryBytes)}{(gpu.IsSoftware ? " (software adapter)" : string.Empty)}");
        }
        if (snapshot.Gpus.Count == 0) ctx.Output.WriteLine("GPU: none reported");
        foreach (var display in snapshot.Displays)
        {
            ctx.Output.WriteLine($"Display {display.DeviceName}: {display.Width}x{display.Height} @ {display.RefreshRateHz} Hz, DPI {display.Dpi}{(display.IsPrimary ? ", primary" : string.Empty)}");
        }
        var api = snapshot.GraphicsApis;
        ctx.Output.WriteLine($"Direct3D 12: runtime={api.D3D12RuntimeAvailable}; feature level tested={api.D3D12FeatureLevelTested}; device created={api.D3D12DeviceCreated?.ToString() ?? "not tested"}; {api.D3D12Detail}");
        ctx.Output.WriteLine($"Vulkan: loader present={api.VulkanLoaderPresent}; {api.VulkanDetail}");
        ctx.Output.WriteLine($"Direct3D 11 runtime present: {api.D3D11RuntimePresent}; DXGI present: {api.DxgiPresent}");
        ctx.Output.WriteLine($"Power: {snapshot.Power.PowerStateText()}; {snapshot.Power.ThermalNote}");
        foreach (var sensor in snapshot.Sensors)
            ctx.Output.WriteLine($"Sensor {sensor.Name}: {sensor.Value} {sensor.Unit} [{sensor.Source}] — {sensor.Note}");
        ctx.Output.WriteLine();
        PrintCapabilities(ctx, snapshot.Capabilities);
        return 0;
    }

    public static int Capabilities(CliContext ctx)
    {
        var snapshot = ProbeHardware(ctx);
        if (ctx.Json)
        {
            ctx.WriteJson(snapshot.Capabilities);
            return 0;
        }
        PrintCapabilities(ctx, snapshot.Capabilities);
        return 0;
    }

    private static HardwareSnapshot ProbeHardware(CliContext ctx)
    {
        var testbedPresent = TestbedLocator.Exists(ctx.Paths.Root);
        var probe = new WindowsSystemProbe(() => testbedPresent);
        return probe.Collect();
    }

    private static void PrintCapabilities(CliContext ctx, IReadOnlyList<CapabilityResult> capabilities)
    {
        ctx.Output.WriteLine("Capabilities:");
        foreach (var cap in capabilities)
        {
            ctx.Output.WriteLine($"  [{StatusLabels.ToDisplay(cap.Status)}] {cap.Title} ({cap.Id})");
            ctx.Output.WriteLine($"      {cap.Summary}");
            ctx.Output.WriteLine($"      Evidence: {cap.Evidence}");
        }
    }

    public static int Audit(CliContext ctx)
    {
        var result = RepositoryAuditor.Audit(ctx.Paths.Root, ctx.Clock);
        if (ctx.Json)
        {
            ctx.WriteJson(result);
            return 0;
        }
        ctx.Output.WriteLine($"Workspace audit: {result.Root}");
        ctx.Output.WriteLine($"Exists: {result.Exists}; git repository: {result.IsGitRepository}; files: {result.TopLevelFileCount}; directories: {result.TopLevelDirectoryCount}");
        foreach (var entry in result.Entries)
            ctx.Output.WriteLine($"  {entry.Kind,-18} {entry.Name}{(entry.SizeBytes is { } size ? $" ({size} bytes)" : string.Empty)}{(entry.Note is null ? string.Empty : " — " + entry.Note)}");
        foreach (var observation in result.Observations)
            ctx.Output.WriteLine("  note: " + observation);
        return 0;
    }

    public static int Target(CliContext ctx, List<string> args)
    {
        if (args.Count == 0)
        {
            ctx.Error.WriteLine("Usage: target validate <path> [--authorized] | target inspect <path> --authorized");
            return 2;
        }
        var sub = args[0].ToLowerInvariant();
        var authorized = args.Skip(1).Any(a => a is "--authorized" or "--confirm-authorized");
        var path = args.Skip(1).FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        if (path is null)
        {
            ctx.Error.WriteLine("A target folder path is required.");
            return 2;
        }

        if (sub == "validate")
        {
            var result = TargetValidator.Validate(path, authorized);
            ctx.Logger.Log(LogLevel.Info, "target", "validate", new Dictionary<string, string?>
            {
                ["status"] = result.Status.ToString(),
                ["authorized"] = authorized.ToString(),
            });
            if (ctx.Json) ctx.WriteJson(result);
            else
            {
                ctx.Output.WriteLine($"Target: {result.SanitizedDisplayPath}");
                ctx.Output.WriteLine($"Status: {StatusLabels.ToDisplay(result.Status)}");
                ctx.Output.WriteLine(result.Message);
                foreach (var detail in result.Details) ctx.Output.WriteLine("  - " + detail);
                ctx.Output.WriteLine($"Safe for read-only metadata: {result.SafeForReadOnlyMetadata}");
            }
            return result.IsSelectable ? 0 : 1;
        }

        if (sub == "inspect")
        {
            var service = new TargetService(new FileMetadataInspector(), ctx.Paths, ctx.Guard, ctx.Clock, ctx.Logger);
            var (success, inspection, storedPath, message) = service.InspectReadOnly(path, authorized);
            if (ctx.Json)
            {
                ctx.WriteJson(new
                {
                    success,
                    message,
                    storedPath = storedPath is null ? null : ctx.Guard.RedactPath(storedPath),
                    inspection,
                });
            }
            else
            {
                ctx.Output.WriteLine(message);
                if (inspection is not null)
                {
                    ctx.Output.WriteLine($"Target: {inspection.SanitizedTarget}");
                    ctx.Output.WriteLine($"Top-level entries: {inspection.TopLevelEntryCount}; returned: {inspection.ReturnedEntries}; truncated: {inspection.Truncated}");
                    foreach (var entry in inspection.Entries)
                        ctx.Output.WriteLine($"  {(entry.IsDirectory ? "dir " : "file")} {entry.Name}  {entry.SizeBytes?.ToString(CultureInfo.InvariantCulture) ?? "-"} bytes  {entry.Attributes}");
                    ctx.Output.WriteLine(inspection.Disclaimer);
                }
                if (storedPath is not null) ctx.Output.WriteLine("Stored metadata cache: " + ctx.Guard.RedactPath(storedPath));
            }
            return success ? 0 : 1;
        }

        ctx.Error.WriteLine($"Unknown target subcommand '{sub}'.");
        return 2;
    }

    public static int Diagnose(CliContext ctx, List<string> args)
    {
        string? outputPath = null;
        var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? format = null;
        string? targetPath = null;
        var authorized = false;

        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--output":
                    if (++i >= args.Count) { ctx.Error.WriteLine("--output requires a file path."); return 2; }
                    outputPath = args[i];
                    break;
                case "--exclude":
                    if (++i >= args.Count) { ctx.Error.WriteLine("--exclude requires a comma-separated list of keys."); return 2; }
                    foreach (var key in args[i].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        excluded.Add(key);
                    break;
                case "--format":
                    if (++i >= args.Count) { ctx.Error.WriteLine("--format requires text or json."); return 2; }
                    format = args[i].ToLowerInvariant();
                    if (format is not ("text" or "json")) { ctx.Error.WriteLine("--format must be text or json."); return 2; }
                    break;
                case "--target":
                    if (++i >= args.Count) { ctx.Error.WriteLine("--target requires a folder path."); return 2; }
                    targetPath = args[i];
                    break;
                case "--authorized":
                    authorized = true;
                    break;
                default:
                    ctx.Error.WriteLine($"Unknown option '{arg}'.");
                    return 2;
            }
        }

        var store = ctx.CreateSettingsStore();
        var settings = ctx.LoadSettings(store);
        var hardware = ProbeHardware(ctx);
        var capabilities = hardware.Capabilities.Count > 0
            ? hardware.Capabilities
            : CapabilityEvaluator.Evaluate(hardware, TestbedLocator.Exists(ctx.Paths.Root));
        var benchStore = new BenchmarkStore(ctx.Paths, ctx.Guard, ctx.Clock, ctx.Logger);
        var library = benchStore.LoadLibrary();
        var latest = library.Records.OrderByDescending(r => r.TimestampUtc).FirstOrDefault();

        TargetMetadataInspection? metadata = null;
        if (targetPath is not null)
        {
            var service = new TargetService(new FileMetadataInspector(), ctx.Paths, ctx.Guard, ctx.Clock, ctx.Logger);
            var (ok, inspection, _, _) = service.InspectReadOnly(targetPath, authorized);
            if (ok) metadata = inspection;
            else ctx.Error.WriteLine("Target metadata was not included: confirm authorization and the folder path.");
        }

        var report = DiagnosticReportBuilder.Build(new DiagnosticInput(
            hardware,
            settings.Settings,
            capabilities,
            library.Records.Count,
            latest,
            metadata,
            ctx.Logger.ReadTail(50),
            ctx.Paths.Root,
            AppInfo.Version), ctx.Clock);

        if (outputPath is not null)
        {
            var full = Path.IsPathFullyQualified(outputPath) ? outputPath : Path.Combine(ctx.Paths.Root, outputPath);
            var (success, path, error) = DiagnosticReportBuilder.Export(report, excluded, full, ctx.Guard);
            if (ctx.Json)
                ctx.WriteJson(new { success, path = path is null ? null : ctx.Guard.RedactPath(path), error, excluded = excluded.Count });
            else if (success)
            {
                ctx.Output.WriteLine("Diagnostic report exported: " + ctx.Guard.RedactPath(path));
                if (excluded.Count > 0) ctx.Output.WriteLine($"Excluded fields: {excluded.Count}");
                ctx.Output.WriteLine("Nothing was uploaded. The file stays inside the project workspace.");
            }
            else ctx.Error.WriteLine(error);
            ctx.Logger.Log(success ? LogLevel.Info : LogLevel.Warn, "diagnostics", "export", new Dictionary<string, string?> { ["success"] = success.ToString(), ["excluded"] = excluded.Count.ToString() });
            return success ? 0 : 1;
        }

        var wantJson = ctx.Json || format == "json";
        if (wantJson)
        {
            var filtered = excluded.Count > 0 ? DiagnosticReportBuilder.ApplyExclusions(report, excluded) : report;
            ctx.Output.WriteLine(DiagnosticReportBuilder.RenderJson(filtered));
            return 0;
        }

        var text = DiagnosticReportBuilder.RenderText(report, excluded);
        var check = ReportSanitizer.Inspect(text);
        if (check.Findings.Count > 0)
            ctx.Error.WriteLine("Sanitizer warning: " + string.Join(" ", check.Findings));
        ctx.Output.Write(text);
        return 0;
    }

    public static int Logs(CliContext ctx, List<string> args)
    {
        if (args.Count >= 1 && args[0].Equals("summary", StringComparison.OrdinalIgnoreCase))
            return LogsSummary(ctx, args.Skip(1).ToList());
        var count = 50;
        if (args.Count >= 1 && args[0].Equals("tail", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Count >= 2 && int.TryParse(args[1], out var parsed)) count = parsed;
        }
        else if (args.Count >= 1 && int.TryParse(args[0], out var parsedDirect))
        {
            count = parsedDirect;
        }
        else if (args.Count > 0)
        {
            ctx.Error.WriteLine("Usage: logs tail [count] | logs summary [--limit N]");
            return 2;
        }
        count = Math.Clamp(count, 1, 500);
        var entries = ctx.Logger.ReadTail(count);
        if (ctx.Json)
        {
            ctx.WriteJson(entries);
            return 0;
        }
        if (entries.Count == 0)
        {
            ctx.Output.WriteLine("No log entries.");
            return 0;
        }
        foreach (var entry in entries)
        {
            var fields = string.Join(" ", entry.Fields.Select(kv => $"{kv.Key}={kv.Value}"));
            ctx.Output.WriteLine($"{entry.Timestamp:O} [{entry.Level}] {entry.Component}/{entry.Event} {fields}".TrimEnd());
        }
        return 0;
    }

    public static int Testbed(CliContext ctx, List<string> args)
    {
        var exe = TestbedLocator.ResolvePath(ctx.Paths.Root);
        var sub = args.Count > 0 ? args[0].ToLowerInvariant() : "path";
        if (sub == "path")
        {
            var exists = File.Exists(exe);
            if (ctx.Json) ctx.WriteJson(new { path = ctx.Guard.RedactPath(exe), exists });
            else ctx.Output.WriteLine($"Graphics testbed: {ctx.Guard.RedactPath(exe)} (present={exists})");
            return 0;
        }
        if (sub != "run")
        {
            ctx.Error.WriteLine("Usage: testbed path | testbed run [testbed arguments...]");
            return 2;
        }
        if (!File.Exists(exe))
        {
            ctx.Error.WriteLine($"Testbed binary is missing at {ctx.Guard.RedactPath(exe)}. Build it with scripts/build.ps1.");
            return 1;
        }

        var passThrough = args.Skip(1).ToList();
        var psi = new ProcessStartInfo(exe)
        {
            WorkingDirectory = ctx.Paths.Root,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var arg in passThrough) psi.ArgumentList.Add(arg);
        using var process = Process.Start(psi);
        if (process is null)
        {
            ctx.Error.WriteLine("The testbed process could not be started.");
            return 1;
        }
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(180_000))
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            ctx.Error.WriteLine("The testbed did not finish within 180 seconds and was stopped.");
            return 1;
        }
        ctx.Output.Write(stdout.GetAwaiter().GetResult());
        ctx.Error.Write(stderr.GetAwaiter().GetResult());
        ctx.Logger.Log(process.ExitCode == 0 ? LogLevel.Info : LogLevel.Warn, "testbed", "run", new Dictionary<string, string?>
        {
            ["exitCode"] = process.ExitCode.ToString(CultureInfo.InvariantCulture),
            ["args"] = string.Join(" ", passThrough.Where(a => !a.StartsWith("--output", StringComparison.Ordinal))),
        });
        return process.ExitCode;
    }

    public static int SelfTest(CliContext ctx)
    {
        var checks = new List<(string Name, Func<(bool Ok, string Detail)> Run)>
        {
            ("path-guard-rejects-traversal", () =>
            {
                var candidate = Path.Combine(ctx.Paths.Root, "..", "escape.txt");
                var result = ctx.Guard.ValidateUnderRoot(candidate);
                return (!result.IsValid, result.Issue.ToString());
            }),
            ("settings-memory-roundtrip", () =>
            {
                var json = JsonSerializer.Serialize(AppSettings.CreateDefault(), SettingsJson.Options);
                var decoded = SettingsCodec.Decode(json);
                return (decoded.Success && !SettingsValidator.HasErrors(decoded.Issues), decoded.Error ?? $"issues={decoded.Issues.Count}");
            }),
            ("benchmark-synthetic-60fps", () =>
            {
                var samples = Enumerable.Repeat(1000.0 / 60.0, 60).ToList();
                var analysis = FrameTimeAnalyzer.Analyze(samples);
                var ok = analysis.Valid && analysis.Summary is { } s &&
                         s.AverageFps is > 59.9 and < 60.1 &&
                         s.OnePercentLowFps is > 59.9 and < 60.1;
                return (ok, analysis.Summary is { } sum ? $"avg={sum.AverageFps:F2} p99={sum.P99FrameTimeMs:F3}ms" : string.Join("; ", analysis.Issues));
            }),
            ("framegen-policy-no-4x", () =>
            {
                var ok = !FrameGenerationPolicy.IsExposed("2x") && !FrameGenerationPolicy.IsExposed("3x") &&
                         !FrameGenerationPolicy.IsExposed("4x") && FrameGenerationPolicy.IsExposed("off");
                return (ok, $"exposed={string.Join(",", FrameGenerationPolicy.Modes.Where(m => m.ExposedInUi).Select(m => m.Mode))}");
            }),
            ("plugin-validator", () =>
            {
                const string valid = """
                    {"schemaVersion":1,"id":"compat.selftest","name":"Self-test plugin","version":"1.0.0","minLauncherVersion":"0.1.0","description":"Synthetic validation check","permissions":["read-own-config"]}
                    """;
                var good = PluginManifestValidator.ValidateJson(valid, AppInfo.Version);
                var bad = PluginManifestValidator.ValidateJson(valid.Replace("read-own-config", "execute-shell", StringComparison.Ordinal), AppInfo.Version);
                return (good.IsValid && !bad.IsValid && !good.RuntimeSupported, $"valid={good.IsValid} forbiddenRejected={!bad.IsValid}");
            }),
            ("update-verifier-offline", () =>
            {
                using var temp = new TempWorkspace(ctx.Paths, ctx.Guard, "selftest");
                var artifact = temp.CreateFile("artifact.bin");
                var bytes = Encoding.UTF8.GetBytes("test");
                File.WriteAllBytes(artifact, bytes);
                var goodHash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
                var manifestJson = $$"""
                    {"schemaVersion":1,"version":"9.9.9","channel":"experimental","releaseNotes":"selftest","artifactFileName":"artifact.bin","sha256":"{{goodHash}}","sizeBytes":{{bytes.Length}},"publishedUtc":"2026-01-01T00:00:00Z"}
                    """;
                var verified = UpdateManifestVerifier.VerifyManifestAndArtifact(manifestJson, artifact, AppInfo.Version);
                var badManifest = manifestJson.Replace(goodHash, new string('0', 64), StringComparison.Ordinal);
                var mismatch = UpdateManifestVerifier.VerifyManifestAndArtifact(badManifest, artifact, AppInfo.Version);
                return (verified.IsVerified && mismatch.Status == UpdateVerificationStatus.HashMismatch,
                    $"verified={verified.Status}; tampered={mismatch.Status}");
            }),
            ("diagnostic-report-sanitized", () =>
            {
                var report = DiagnosticReportBuilder.Build(new DiagnosticInput(
                    null, AppSettings.CreateDefault(), [], 0, null, null, [], ctx.Paths.Root, AppInfo.Version), ctx.Clock);
                var text = DiagnosticReportBuilder.RenderText(report);
                var check = ReportSanitizer.Inspect(text);
                var jsonOk = true;
                try { using var _ = JsonDocument.Parse(DiagnosticReportBuilder.RenderJson(report)); }
                catch (JsonException) { jsonOk = false; }
                return (check.Findings.Count == 0 && jsonOk,
                    check.Findings.Count == 0 ? "clean text and JSON" : string.Join(" ", check.Findings));
            }),
            ("json-diff-summary", () =>
            {
                var diff = JsonDiff.CompareJson("{\"a\":1,\"b\":2}", "{\"a\":1,\"b\":3,\"c\":4}");
                return (diff.Success && diff.Summary.Added == 1 && diff.Summary.Removed == 0 && diff.Summary.Changed == 1,
                    $"added={diff.Summary.Added} removed={diff.Summary.Removed} changed={diff.Summary.Changed}");
            }),
            ("log-summarizer-redaction", () =>
            {
                using var temp = new TempWorkspace(ctx.Paths, ctx.Guard, "selftest");
                var file = temp.CreateFile("selftest.jsonl");
                File.WriteAllLines(file,
                [
                    "{\"Timestamp\":\"2026-12-29T12:00:00+00:00\",\"Level\":\"info\",\"Component\":\"selftest\",\"Event\":\"ok\",\"Fields\":{}}",
                    "{\"Timestamp\":\"2026-12-29T12:00:01+00:00\",\"Level\":\"error\",\"Component\":\"selftest\",\"Event\":\"fail\",\"Fields\":{\"password\":\"hunter2\"}}",
                    "not json",
                ]);
                var summary = LogSummarizer.SummarizeDirectory(temp.DirectoryPath, 10, ctx.Guard.RedactPath);
                var ok = summary.Entries == 2 && summary.MalformedLines == 1 && summary.Errors.Count == 1 &&
                         summary.Errors[0].Event == "fail" &&
                         !JsonSerializer.Serialize(summary).Contains("hunter2", StringComparison.Ordinal);
                return (ok, $"entries={summary.Entries} malformed={summary.MalformedLines} errors={summary.Errors.Count}");
            }),
            ("workspace-doctor-healthy", () =>
            {
                var root = Path.Combine(ctx.Paths.TempDir, "selftest-doctor-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var paths = WorkspacePaths.FromRoot(root);
                    var guard = new PathGuard(root);
                    var bootstrap = WorkspaceBootstrap.Ensure(paths, guard);
                    if (!bootstrap.Success) return (false, bootstrap.Error ?? "bootstrap failed");
                    var doctor = WorkspaceDoctor.Run(paths, guard, AppInfo.Version);
                    return (doctor.Failed == 0 && doctor.Passed == 8, $"overall={doctor.Overall} pass={doctor.Passed} fail={doctor.Failed}");
                }
                finally
                {
                    try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
            }),
        };

        var results = new List<object>();
        var failures = 0;
        foreach (var (name, run) in checks)
        {
            bool ok;
            string detail;
            try
            {
                (ok, detail) = run();
            }
            catch (Exception ex)
            {
                ok = false;
                detail = ex.GetType().Name + ": " + ex.Message;
            }
            if (!ok) failures++;
            results.Add(new { name, passed = ok, detail });
            if (!ctx.Json) ctx.Output.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name} — {detail}");
        }
        if (ctx.Json) ctx.WriteJson(new { passed = checks.Count - failures, failed = failures, checks = results });
        else ctx.Output.WriteLine($"\n{checks.Count - failures}/{checks.Count} checks passed.");
        return failures == 0 ? 0 : 1;
    }

    private static string FormatBytes(ulong bytes)
    {
        if (bytes == 0) return "unavailable";
        var gb = bytes / (1024.0 * 1024.0 * 1024.0);
        return gb >= 1.0 ? $"{gb:F1} GiB ({bytes} bytes)" : $"{bytes / (1024.0 * 1024.0):F1} MiB ({bytes} bytes)";
    }
}
