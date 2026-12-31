using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using CompatLab.Core;
using CompatLab.Core.Capabilities;
using CompatLab.Core.Diagnostics;
using CompatLab.Core.Logging;
using CompatLab.Core.Models;
using CompatLab.Core.Targets;
using CompatLab.Platform;

namespace CompatLab.Tests;

public static class TargetTests
{
    private static string NewTarget(TestSandbox sandbox, string name, bool selfTestMarker = false)
    {
        var dir = Path.Combine(sandbox.Root, "targets", name);
        Directory.CreateDirectory(dir);
        if (selfTestMarker) File.WriteAllText(Path.Combine(dir, TargetValidator.SelfTestMarker), "selftest");
        return dir;
    }

    private static string CreateJunction(TestSandbox sandbox, string linkName, string targetDir)
    {
        var link = Path.Combine(sandbox.Root, "targets", linkName);
        var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{targetDir}\"")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        using var process = Process.Start(psi);
        Assert.NotNull(process);
        var stderr = process!.StandardError.ReadToEnd();
        process.WaitForExit(10_000);
        Assert.Equal(0, process.ExitCode, "mklink /J failed: " + stderr);
        return link;
    }

    [Fact]
    public static void TargetValidator_RejectsInvalidInputsAndUnsafeLocations()
    {
        using var sandbox = new TestSandbox();
        Assert.Equal(StatusIndicator.Missing, TargetValidator.Validate(null, true).Status);
        Assert.Equal(StatusIndicator.Missing, TargetValidator.Validate("", true).Status);
        Assert.Equal(StatusIndicator.NeedsAttention, TargetValidator.Validate("relative\\folder", true).Status);
        Assert.Equal(StatusIndicator.Unsupported, TargetValidator.Validate("C:\\", true).Status);
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        Assert.Equal(StatusIndicator.Unsupported, TargetValidator.Validate(windows, true).Status);
        Assert.Equal(StatusIndicator.Missing, TargetValidator.Validate(Path.Combine(sandbox.Root, "does-not-exist"), true).Status);

        var target = NewTarget(sandbox, "normal-target");
        var noAuth = TargetValidator.Validate(target, false);
        Assert.Equal(StatusIndicator.NeedsAttention, noAuth.Status);
        Assert.False(noAuth.SafeForReadOnlyMetadata);
        var yesAuth = TargetValidator.Validate(target, true);
        Assert.Equal(StatusIndicator.Experimental, yesAuth.Status);
        Assert.True(yesAuth.SafeForReadOnlyMetadata);
        Assert.True(yesAuth.IsSelectable);
    }

    [Fact]
    public static void TargetValidator_SelfTestMarkerIsReadyAndPathIsSanitized()
    {
        using var sandbox = new TestSandbox();
        var target = NewTarget(sandbox, "selftest-target", selfTestMarker: true);
        var result = TargetValidator.Validate(target, true);
        Assert.Equal(StatusIndicator.Ready, result.Status);
        Assert.True(result.SafeForReadOnlyMetadata);
        Assert.True(result.IsSelectable);
        Assert.Contains("…", result.SanitizedDisplayPath);
        Assert.Contains("selftest-target", result.SanitizedDisplayPath);
        Assert.DoesNotContain("test-", result.SanitizedDisplayPath.Replace("selftest-target", string.Empty, StringComparison.Ordinal));

        Assert.Equal("C:\\…\\My Game", TargetValidator.SanitizeDisplayPath("C:\\Games\\My Game\\"));
        Assert.Equal("C:\\…\\My Game", TargetValidator.SanitizeDisplayPath("C:\\Games\\Secret Stuff\\My Game"));
    }

    [Fact]
    public static void TargetValidator_RejectsJunctionTarget()
    {
        using var sandbox = new TestSandbox();
        var real = NewTarget(sandbox, "real-target");
        var link = CreateJunction(sandbox, "junction-target", real);
        try
        {
            var result = TargetValidator.Validate(link, true);
            Assert.Equal(StatusIndicator.NeedsAttention, result.Status);
            Assert.Contains("reparse", result.Message, StringComparison.OrdinalIgnoreCase);
            Assert.False(result.SafeForReadOnlyMetadata);
        }
        finally
        {
            try { Directory.Delete(link); } catch (IOException) { }
        }
    }

    [Fact]
    public static void TargetService_InspectReadOnlyNeverModifiesTarget()
    {
        using var sandbox = new TestSandbox();
        using var logger = sandbox.CreateLogger();
        var target = NewTarget(sandbox, "inspect-target");
        File.WriteAllText(Path.Combine(target, "alpha.bin"), "SECRET-CONTENT-ALPHA");
        File.WriteAllText(Path.Combine(target, "beta.txt"), "hello");
        Directory.CreateDirectory(Path.Combine(target, "sub"));

        string Fingerprint()
        {
            var parts = new List<string>();
            foreach (var entry in Directory.EnumerateFileSystemEntries(target, "*", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                var attrs = File.GetAttributes(entry);
                if ((attrs & FileAttributes.Directory) != 0)
                {
                    parts.Add($"D|{entry}|{Directory.GetLastWriteTimeUtc(entry):O}");
                }
                else
                {
                    var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(entry)));
                    parts.Add($"F|{entry}|{new FileInfo(entry).Length}|{File.GetLastWriteTimeUtc(entry):O}|{hash}");
                }
            }
            return string.Join("\n", parts);
        }

        var before = Fingerprint();
        var service = new TargetService(new FileMetadataInspector(), sandbox.Paths, sandbox.Guard, sandbox.Clock, logger);

        var unauthorized = service.InspectReadOnly(target, false);
        Assert.False(unauthorized.Success);
        Assert.Null(unauthorized.Inspection);
        Assert.Null(unauthorized.StoredPath);

        var (success, inspection, storedPath, message) = service.InspectReadOnly(target, true);
        Assert.True(success, message);
        Assert.NotNull(inspection);
        Assert.Equal(3, inspection!.TopLevelEntryCount);
        Assert.Equal(3, inspection.ReturnedEntries);
        Assert.False(inspection.Truncated);
        Assert.Equal(3, inspection.Entries.Count);
        var alpha = inspection.Entries.Single(e => e.Name == "alpha.bin");
        Assert.False(alpha.IsDirectory);
        Assert.Equal("SECRET-CONTENT-ALPHA".Length, alpha.SizeBytes);
        var sub = inspection.Entries.Single(e => e.Name == "sub");
        Assert.True(sub.IsDirectory);
        Assert.Null(sub.SizeBytes);
        Assert.Equal(TargetMetadataPolicy.Disclaimer, inspection.Disclaimer);
        Assert.SequenceEqual(["alpha.bin", "beta.txt", "sub"], inspection.Entries.Select(e => e.Name));

        Assert.NotNull(storedPath);
        Assert.True(File.Exists(storedPath));
        Assert.True(storedPath!.StartsWith(sandbox.Paths.CacheDir, StringComparison.OrdinalIgnoreCase));
        Assert.Equal("target-metadata-20261229T120000000Z.json", Path.GetFileName(storedPath));
        var cacheText = File.ReadAllText(storedPath);
        Assert.DoesNotContain("SECRET-CONTENT-ALPHA", cacheText);
        Assert.DoesNotContain(target, cacheText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("inspect-target", cacheText);
        Assert.Contains("…", cacheText);

        var after = Fingerprint();
        Assert.Equal(before, after);
    }

    [Fact]
    public static void TargetService_TruncatesLargeListingAndCopiesNothing()
    {
        using var sandbox = new TestSandbox();
        var target = NewTarget(sandbox, "many-files");
        for (var i = 0; i < 105; i++)
            File.WriteAllText(Path.Combine(target, $"file-{i:000}.txt"), "x");
        var service = new TargetService(new FileMetadataInspector(), sandbox.Paths, sandbox.Guard, sandbox.Clock);
        var (success, inspection, _, _) = service.InspectReadOnly(target, true);
        Assert.True(success);
        Assert.NotNull(inspection);
        Assert.Equal(105, inspection!.TopLevelEntryCount);
        Assert.Equal(100, inspection.ReturnedEntries);
        Assert.True(inspection.Truncated);
        Assert.Equal(105, Directory.EnumerateFiles(target).Count());
    }
}

public static class DiagnosticsTests
{
    private static DiagnosticInput BuildInput(TestSandbox sandbox, HardwareSnapshot hardware)
    {
        var settings = AppSettings.CreateDefault();
        settings.Target.Path = "C:\\Games\\ExampleGame";
        settings.Target.AuthorizationConfirmed = true;
        var capabilities = CapabilityEvaluator.Evaluate(hardware, testbedBinaryPresent: true);
        var logs = new List<LogEntry>
        {
            new(new DateTimeOffset(2026, 12, 29, 11, 0, 0, TimeSpan.Zero), "error", "unit", "leak.test", new Dictionary<string, string?>
            {
                ["password"] = "supersecret",
                ["note"] = "token=abc123",
            }),
            new(new DateTimeOffset(2026, 12, 29, 11, 1, 0, TimeSpan.Zero), "warn", "unit", "plain.warn", new Dictionary<string, string?> { ["detail"] = "nothing sensitive" }),
            new(new DateTimeOffset(2026, 12, 29, 11, 2, 0, TimeSpan.Zero), "info", "unit", "ignored.info", new Dictionary<string, string?>()),
        };
        var metadata = new TargetMetadataInspection(
            new DateTimeOffset(2026, 12, 29, 11, 0, 0, TimeSpan.Zero),
            "C:\\…\\ExampleGame", 2, 2, false,
            [new TargetMetadataEntry("readme.txt", false, 10, null, "Archive"), new TargetMetadataEntry("data", true, null, null, "Directory")],
            TargetMetadataPolicy.Disclaimer);
        return new DiagnosticInput(
            hardware,
            settings,
            capabilities,
            1,
            Synthetic.Benchmark(testId: "diag-run"),
            metadata,
            logs,
            sandbox.Root,
            AppInfo.Version);
    }

    [Fact]
    public static void Report_BuildsAllSectionsAndSanitizesSensitiveData()
    {
        using var sandbox = new TestSandbox();
        var hardware = Synthetic.Hardware(includeSoftwareAdapter: true);
        var input = BuildInput(sandbox, hardware);
        var report = DiagnosticReportBuilder.Build(input, sandbox.Clock);
        Assert.Equal("0.1.0", report.AppVersion);
        Assert.Equal(sandbox.Clock.UtcNow, report.GeneratedUtc);
        Assert.SequenceEqual(["system", "capabilities", "settings", "benchmarks", "target", "logs"], report.Sections.Select(s => s.Id));
        Assert.All(report.Sections, s => Assert.True(s.Fields.Count > 0, "Empty section " + s.Id));
        Assert.All(report.Sections.SelectMany(s => s.Fields), f =>
        {
            Assert.False(string.IsNullOrWhiteSpace(f.Key));
            Assert.False(string.IsNullOrWhiteSpace(f.Label));
            Assert.False(string.IsNullOrWhiteSpace(f.Value));
        });

        var text = DiagnosticReportBuilder.RenderText(report);
        Assert.Contains("CompatLab VI diagnostic report", text);
        Assert.Contains("Windows 11 Test", text);
        Assert.Contains("Test GPU RTX 0000", text);
        Assert.Contains("C:\\…\\ExampleGame", text);
        Assert.DoesNotContain("C:\\Games\\ExampleGame", text);
        Assert.DoesNotContain("supersecret", text);
        Assert.DoesNotContain("abc123", text);
        Assert.Contains("[REDACTED]", text);
        Assert.DoesNotContain("ignored.info", text);
        Assert.Contains("plain.warn", text);
        Assert.Contains("Native frames only", text);
        var check = ReportSanitizer.Inspect(text);
        Assert.False(check.ContainsUserProfile, string.Join(" ", check.Findings));
        Assert.False(check.ContainsExternalAbsolutePath, string.Join(" ", check.Findings));
        Assert.False(check.ContainsSecretPattern, string.Join(" ", check.Findings));
        Assert.Equal(0, check.Findings.Count);

        var json = DiagnosticReportBuilder.RenderJson(report);
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("0.1.0", doc.RootElement.GetProperty("appVersion").GetString());
        Assert.Equal(6, doc.RootElement.GetProperty("sections").GetArrayLength());
        Assert.DoesNotContain("supersecret", json);
        Assert.DoesNotContain("C:\\\\Games\\\\ExampleGame", json);
    }

    [Fact]
    public static void Report_ExclusionsRemoveFieldsAndEmptySections()
    {
        using var sandbox = new TestSandbox();
        var report = DiagnosticReportBuilder.Build(BuildInput(sandbox, Synthetic.Hardware()), sandbox.Clock);
        ISet<string> excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "logs.recent.0", "logs.recent.1", "system.gpu.0", "settings.general.startPage",
        };
        var filtered = DiagnosticReportBuilder.ApplyExclusions(report, excluded);
        Assert.False(filtered.Sections.Any(s => s.Id == "logs"));
        Assert.False(filtered.Sections.SelectMany(s => s.Fields).Any(f => f.Key is "system.gpu.0" or "settings.general.startPage"));
        Assert.True(report.Sections.Any(s => s.Id == "logs"), "Original report must not be mutated.");
        var text = DiagnosticReportBuilder.RenderText(report, excluded);
        Assert.DoesNotContain("GPU 0", text);
        Assert.DoesNotContain("plain.warn", text);
        Assert.Contains("Capability matrix", text);
    }

    [Fact]
    public static void Report_ExportStaysInsideWorkspace()
    {
        using var sandbox = new TestSandbox();
        var report = DiagnosticReportBuilder.Build(BuildInput(sandbox, Synthetic.Hardware()), sandbox.Clock);
        ISet<string> excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "logs.recent.0", "logs.recent.1", "system.gpu.0" };

        var destination = Path.Combine(sandbox.Paths.ReportsDir, "nested", "diag-report.json");
        var ok = DiagnosticReportBuilder.Export(report, excluded, destination, sandbox.Guard);
        Assert.True(ok.Success, ok.Error);
        Assert.Equal(destination, ok.Path);
        Assert.True(File.Exists(destination));
        var exported = File.ReadAllText(destination);
        Assert.DoesNotContain("supersecret", exported);
        Assert.DoesNotContain("system.gpu.0", exported);
        Assert.Contains("system.gpu.1", exported);
        using var doc = JsonDocument.Parse(exported);
        Assert.Equal(1, doc.RootElement.GetProperty("schemaVersion").GetInt32());

        var outside = Path.Combine(Path.GetTempPath(), "compatlab-escape-" + Guid.NewGuid().ToString("N") + ".json");
        var bad = DiagnosticReportBuilder.Export(report, excluded, outside, sandbox.Guard);
        Assert.False(bad.Success);
        Assert.Contains("inside the project workspace", bad.Error ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(outside));

        var traversal = DiagnosticReportBuilder.Export(report, excluded, Path.Combine(sandbox.Paths.ReportsDir, "..", "..", "escape.json"), sandbox.Guard);
        Assert.False(traversal.Success);
    }

    [Fact]
    public static void Report_HandlesMissingHardwareAndEmptyData()
    {
        using var sandbox = new TestSandbox();
        var report = DiagnosticReportBuilder.Build(new DiagnosticInput(
            null, AppSettings.CreateDefault(), [], 0, null, null, [], sandbox.Root, AppInfo.Version), sandbox.Clock);
        var text = DiagnosticReportBuilder.RenderText(report);
        Assert.Contains("Hardware snapshot: Unavailable", text);
        Assert.Contains("None recorded", text);
        Assert.Contains("No metadata inspection result available", text);
        Assert.Contains("No warnings or errors", text);
        var check = ReportSanitizer.Inspect(text);
        Assert.Equal(0, check.Findings.Count);
    }

    [Fact]
    public static void ReportSanitizer_DetectsProfilePathsAndSecrets()
    {
        var clean = ReportSanitizer.Inspect("CompatLab diagnostic report. GPU: Test GPU. Target: C:\\…\\Game.");
        Assert.False(clean.ContainsUserProfile);
        Assert.False(clean.ContainsExternalAbsolutePath);
        Assert.False(clean.ContainsSecretPattern);

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var profile = ReportSanitizer.Inspect("Settings live at " + home + "\\Documents\\settings.json");
        Assert.True(profile.ContainsUserProfile);

        var external = ReportSanitizer.Inspect("Found D:\\Games\\Hidden\\file.pak");
        Assert.True(external.ContainsExternalAbsolutePath);

        var secret = ReportSanitizer.Inspect("api_key = sk-live-12345");
        Assert.True(secret.ContainsSecretPattern);

        var redacted = ReportSanitizer.Inspect("api_key = [REDACTED]");
        Assert.False(redacted.ContainsSecretPattern);
    }
}
