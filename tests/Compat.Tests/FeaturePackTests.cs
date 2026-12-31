using System.Text;
using System.Text.Json;
using CompatLab.Core;
using CompatLab.Core.Advice;
using CompatLab.Core.Capabilities;
using CompatLab.Core.Diagnostics;
using CompatLab.Core.Diff;
using CompatLab.Core.Logging;
using CompatLab.Core.Models;
using CompatLab.Core.Plugins;
using CompatLab.Core.Reporting;
using CompatLab.Core.Settings;
using CompatLab.Core.Workspace;

namespace CompatLab.Tests;

public static class AdviceEngineTests
{
    private const ulong GiB = 1024UL * 1024UL * 1024UL;

    private static HardwareSnapshot Hardware(ulong vram = 8 * GiB, ulong ram = 16 * GiB, bool runtime = true, bool? device = true, bool softwareOnly = false, string cpu = "Test CPU")
    {
        var gpus = softwareOnly
            ? new List<GpuAdapterInfo> { new(0, "Software Renderer", 0x1414, 0x008C, "Unavailable", 0, true) }
            : new List<GpuAdapterInfo> { new(0, Synthetic.GpuName, 0x10DE, 0x0001, Synthetic.DriverVersion, vram, false) };
        return Synthetic.Hardware(runtime, device) with
        {
            CpuName = cpu,
            TotalMemoryBytes = ram,
            Gpus = gpus,
        };
    }

    [Fact]
    public static void Advice_HighSpecMachineReceivesFidelity30()
    {
        var recommendation = AdviceEngine.Recommend(Hardware());

        Assert.Equal(AdviceEngine.Fidelity30, recommendation.Profile);
        Assert.Equal("Fidelity 30", recommendation.DisplayName);
        Assert.Equal(AdviceConfidence.High, recommendation.Confidence);
        Assert.True(recommendation.Reasons.Count >= 3);
        Assert.True(recommendation.Caveats.Count >= 1);
        Assert.True(recommendation.Reasons.Contains("Direct3D 12 device creation succeeded."));
        Assert.Contains("no game benchmark", string.Join(" ", recommendation.Caveats).ToLowerInvariant());

        var first = JsonSerializer.Serialize(recommendation);
        var second = JsonSerializer.Serialize(AdviceEngine.Recommend(Hardware()));
        Assert.Equal(first, second);
    }

    [Fact]
    public static void Advice_LowVramOrRamReceivesConservative()
    {
        var lowVram = AdviceEngine.Recommend(Hardware(vram: 4 * GiB));
        Assert.Equal(AdviceEngine.Conservative, lowVram.Profile);
        Assert.Equal(AdviceConfidence.High, lowVram.Confidence);
        Assert.Contains("below the 7.5 GiB threshold", string.Join(" ", lowVram.Reasons));

        var lowRam = AdviceEngine.Recommend(Hardware(ram: 8 * GiB));
        Assert.Equal(AdviceEngine.Conservative, lowRam.Profile);
        Assert.Contains("below the 15.0 GiB threshold", string.Join(" ", lowRam.Reasons));
    }

    [Fact]
    public static void Advice_ReportedCapacityBelowBadgeStillReceivesFidelity30()
    {
        // Marketing numbers are rounded up: an 8 GB card / 16 GB kit reports 7.7 GiB / 15.5 GiB.
        var reference = AdviceEngine.Recommend(Hardware(vram: (ulong)(7.7 * GiB), ram: (ulong)(15.5 * GiB)));
        Assert.Equal(AdviceEngine.Fidelity30, reference.Profile);
        Assert.Contains("7.5 GiB", reference.Summary);
        Assert.Contains("15.0 GiB", reference.Summary);

        var underVram = AdviceEngine.Recommend(Hardware(vram: 7680UL * 1024 * 1024 - 1, ram: 16 * GiB));
        Assert.Equal(AdviceEngine.Conservative, underVram.Profile);

        var underRam = AdviceEngine.Recommend(Hardware(vram: 8 * GiB, ram: 15UL * 1024 * 1024 * 1024 - 1));
        Assert.Equal(AdviceEngine.Conservative, underRam.Profile);
    }

    [Fact]
    public static void Advice_MissingOrFailedD3d12ReceivesLite()
    {
        var failed = AdviceEngine.Recommend(Hardware(device: false));
        Assert.Equal(AdviceEngine.Lite, failed.Profile);
        Assert.Equal(AdviceConfidence.High, failed.Confidence);
        Assert.Contains("device creation failed", string.Join(" ", failed.Reasons));

        var unknown = AdviceEngine.Recommend(Hardware(device: null));
        Assert.Equal(AdviceEngine.Lite, unknown.Profile);
        Assert.Equal(AdviceConfidence.Medium, unknown.Confidence);

        var noRuntime = AdviceEngine.Recommend(Hardware(runtime: false));
        Assert.Equal(AdviceEngine.Lite, noRuntime.Profile);
        Assert.Equal(AdviceConfidence.High, noRuntime.Confidence);

        var softwareOnly = AdviceEngine.Recommend(Hardware(softwareOnly: true));
        Assert.Equal(AdviceEngine.Lite, softwareOnly.Profile);
        Assert.Equal(AdviceConfidence.High, softwareOnly.Confidence);
    }

    [Fact]
    public static void Advice_CapabilityResultsOverrideSnapshotDeviceFlag()
    {
        IReadOnlyList<CapabilityResult> unsupported =
        [
            new("graphics.d3d12", "Direct3D 12", FeatureStatus.Unsupported, "No device.", "Device creation failed."),
        ];
        var lite = AdviceEngine.Recommend(Hardware(device: null), unsupported);
        Assert.Equal(AdviceEngine.Lite, lite.Profile);
        Assert.Equal(AdviceConfidence.High, lite.Confidence);

        IReadOnlyList<CapabilityResult> implemented =
        [
            new("graphics.d3d12", "Direct3D 12", FeatureStatus.Implemented, "Device created.", "Accepted adapter."),
        ];
        var fidelity = AdviceEngine.Recommend(Hardware(device: null), implemented);
        Assert.Equal(AdviceEngine.Fidelity30, fidelity.Profile);
    }
}

public static class WorkspaceDoctorTests
{
    private const string ValidManifest = """
        {
          "schemaVersion": 1,
          "id": "compat.sample-plugin",
          "name": "Sample Plugin",
          "version": "1.0.0",
          "minLauncherVersion": "0.1.0",
          "description": "A synthetic manifest used only by validator tests.",
          "permissions": ["read-own-config"]
        }
        """;

    private const string InvalidManifest = """
        {
          "schemaVersion": 1,
          "id": "compat.bad-plugin",
          "name": "Bad Plugin",
          "version": "1.0.0",
          "minLauncherVersion": "0.1.0",
          "description": "Forbidden permission.",
          "permissions": ["read-credentials"]
        }
        """;

    [Fact]
    public static void Doctor_HealthyWorkspacePassesAllChecks()
    {
        using var sandbox = new TestSandbox();
        var report = WorkspaceDoctor.Run(sandbox.Paths, sandbox.Guard, AppInfo.Version);

        Assert.Equal(8, report.Checks.Count);
        Assert.Equal(8, report.Passed);
        Assert.Equal(0, report.Failed);
        Assert.Equal(0, report.Warnings);
        Assert.Equal("pass", report.Overall);
        Assert.True(report.Healthy);
    }

    [Fact]
    public static void Doctor_EmptyDirectoryFailsMarkerDirectoriesAndProbes()
    {
        using var sandbox = new TestSandbox();
        var root = Path.Combine(sandbox.Root, "empty-workspace");
        Directory.CreateDirectory(root);
        var paths = WorkspacePaths.FromRoot(root);
        var report = WorkspaceDoctor.Run(paths, new PathGuard(root), AppInfo.Version);

        Assert.True(report.Failed > 0);
        Assert.Equal("fail", report.Overall);
        Assert.False(report.Healthy);
        Assert.Contains(report.Checks, c => c.Id == "workspace.marker" && c.Status == "fail");
        Assert.Contains(report.Checks, c => c.Id == "workspace.directories" && c.Status == "fail");
        Assert.Contains(report.Checks, c => c.Id == "workspace.temp" && c.Status == "fail");
        Assert.Contains(report.Checks, c => c.Id == "workspace.reports" && c.Status == "fail");
        Assert.Contains(report.Checks, c => c.Id == "workspace.plugins" && c.Status == "fail");
    }

    [Fact]
    public static void Doctor_InvalidSettingsFailsAndWarningSettingsWarn()
    {
        using var sandbox = new TestSandbox();
        File.WriteAllText(sandbox.Paths.SettingsFile, "{ not valid json");
        var failed = WorkspaceDoctor.Run(sandbox.Paths, sandbox.Guard, AppInfo.Version);
        Assert.Contains(failed.Checks, c => c.Id == "workspace.settings" && c.Status == "fail");
        Assert.False(failed.Healthy);

        File.WriteAllText(sandbox.Paths.SettingsFile, "{\"schemaVersion\":2,\"graphics\":{\"frameCapFps\":5}}");
        var warned = WorkspaceDoctor.Run(sandbox.Paths, sandbox.Guard, AppInfo.Version);
        Assert.Contains(warned.Checks, c => c.Id == "workspace.settings" && c.Status == "warn");
        Assert.Equal(0, warned.Failed);
        Assert.True(warned.Warnings >= 1);
        Assert.Equal("warn", warned.Overall);
        Assert.True(warned.Healthy);
    }

    [Fact]
    public static void Doctor_ValidSettingsAndPluginManifestPass()
    {
        using var sandbox = new TestSandbox();
        var store = new SettingsStore(sandbox.Paths, sandbox.Guard, sandbox.Clock);
        Assert.True(store.Save(AppSettings.CreateDefault()).Success);
        File.WriteAllText(Path.Combine(sandbox.Paths.PluginsDir, "good.json"), ValidManifest);

        var report = WorkspaceDoctor.Run(sandbox.Paths, sandbox.Guard, AppInfo.Version);
        Assert.Equal(0, report.Failed);
        Assert.Equal("pass", report.Overall);
        Assert.Contains(report.Checks, c => c.Id == "workspace.settings" && c.Status == "pass");
        Assert.Contains(report.Checks, c => c.Id == "workspace.plugins" && c.Status == "pass" && c.Detail.Contains("1 plugin manifest(s) valid", StringComparison.Ordinal));
    }

    [Fact]
    public static void Doctor_InvalidPluginManifestFails()
    {
        using var sandbox = new TestSandbox();
        File.WriteAllText(Path.Combine(sandbox.Paths.PluginsDir, "bad.json"), InvalidManifest);

        var report = WorkspaceDoctor.Run(sandbox.Paths, sandbox.Guard, AppInfo.Version);
        Assert.Contains(report.Checks, c => c.Id == "workspace.plugins" && c.Status == "fail" && c.Detail.Contains("bad.json", StringComparison.Ordinal));
        Assert.True(report.Failed > 0);
        Assert.False(report.Healthy);
    }

    [Fact]
    public static void Doctor_MissingTempDirectoryFailsProbe()
    {
        using var sandbox = new TestSandbox();
        Directory.Delete(sandbox.Paths.TempDir);
        File.WriteAllText(sandbox.Paths.TempDir, "not a directory");

        var report = WorkspaceDoctor.Run(sandbox.Paths, sandbox.Guard, AppInfo.Version);
        Assert.Contains(report.Checks, c => c.Id == "workspace.temp" && c.Status == "fail");
        Assert.Contains(report.Checks, c => c.Id == "workspace.directories" && c.Status == "fail" && c.Detail.Contains("temp", StringComparison.Ordinal));
        Assert.False(report.Healthy);
    }
}

public static class JsonDiffTests
{
    [Fact]
    public static void JsonDiff_ReportsAddedRemovedChangedWithPointerPaths()
    {
        var left = "{\"name\":\"a\",\"count\":1,\"remove\":true,\"nested\":{\"x\":1,\"y\":[1,2]}}";
        var right = "{\"name\":\"a\",\"count\":2,\"add\":null,\"nested\":{\"x\":1,\"y\":[1,2,3]}}";
        var result = JsonDiff.CompareJson(left, right);

        Assert.True(result.Success);
        Assert.Equal(2, result.Summary.Added);
        Assert.Equal(1, result.Summary.Removed);
        Assert.Equal(1, result.Summary.Changed);
        Assert.Equal(4, result.Summary.Total);
        Assert.Equal(4, result.Changes.Count);

        Assert.Contains(result.Changes, c => c.Path == "/add" && c.Kind == "added" && c.NewValue == "null" && c.OldValue is null);
        Assert.Contains(result.Changes, c => c.Path == "/count" && c.Kind == "changed" && c.OldValue == "1" && c.NewValue == "2");
        Assert.Contains(result.Changes, c => c.Path == "/remove" && c.Kind == "removed" && c.OldValue == "true" && c.NewValue is null);
        Assert.Contains(result.Changes, c => c.Path == "/nested/y/2" && c.Kind == "added" && c.NewValue == "3");
    }

    [Fact]
    public static void JsonDiff_IdenticalDocumentsHaveNoChanges()
    {
        var result = JsonDiff.CompareJson("{\"a\":1,\"b\":[1,2]}", "{ \"b\": [1, 2], \"a\": 1.0 }");
        Assert.True(result.Success);
        Assert.Equal(0, result.Summary.Total);
        Assert.Equal(0, result.Changes.Count);
    }

    [Fact]
    public static void JsonDiff_ArrayAndRootTypeChanges()
    {
        var arrays = JsonDiff.CompareJson("[1,2,3]", "[1,9]");
        Assert.True(arrays.Success);
        Assert.Equal(1, arrays.Summary.Changed);
        Assert.Equal(1, arrays.Summary.Removed);
        Assert.Contains(arrays.Changes, c => c.Path == "/1" && c.Kind == "changed" && c.OldValue == "2" && c.NewValue == "9");
        Assert.Contains(arrays.Changes, c => c.Path == "/2" && c.Kind == "removed" && c.OldValue == "3");

        var types = JsonDiff.CompareJson("1", "\"1\"");
        Assert.True(types.Success);
        Assert.Equal(1, types.Changes.Count);
        Assert.Equal(string.Empty, types.Changes[0].Path);
        Assert.Equal("changed", types.Changes[0].Kind);
    }

    [Fact]
    public static void JsonDiff_HandlesMissingMalformedOversizeFiles()
    {
        using var sandbox = new TestSandbox();
        var missing = Path.Combine(sandbox.Paths.TempDir, "nope.json");
        var valid = Path.Combine(sandbox.Paths.TempDir, "valid.json");
        File.WriteAllText(valid, "{\"a\":1}");
        var missingResult = JsonDiff.CompareFiles(missing, valid);
        Assert.False(missingResult.Success);
        Assert.Contains("was not found", missingResult.Error);

        var malformed = Path.Combine(sandbox.Paths.TempDir, "bad.json");
        File.WriteAllText(malformed, "{ broken");
        var malformedResult = JsonDiff.CompareFiles(valid, malformed);
        Assert.False(malformedResult.Success);
        Assert.Contains("not valid", malformedResult.Error);

        var oversize = Path.Combine(sandbox.Paths.TempDir, "huge.json");
        File.WriteAllBytes(oversize, new byte[JsonDiff.MaxFileBytes + 1]);
        var oversizeResult = JsonDiff.CompareFiles(oversize, valid);
        Assert.False(oversizeResult.Success);
        Assert.Contains("exceeds", oversizeResult.Error);
    }

    [Fact]
    public static void JsonDiff_ComparesFilesSuccessfully()
    {
        using var sandbox = new TestSandbox();
        var left = Path.Combine(sandbox.Paths.TempDir, "left.json");
        var right = Path.Combine(sandbox.Paths.TempDir, "right.json");
        File.WriteAllText(left, "{\"a\":1,\"same\":true}");
        File.WriteAllText(right, "{\"a\":2,\"same\":true,\"b\":\"x\"}");
        var result = JsonDiff.CompareFiles(left, right);
        Assert.True(result.Success);
        Assert.Equal(1, result.Summary.Changed);
        Assert.Equal(1, result.Summary.Added);
        Assert.Equal(0, result.Summary.Removed);
    }
}

public static class PluginScannerTests
{
    private const string ValidManifest = """
        {
          "schemaVersion": 1,
          "id": "compat.sample-plugin",
          "name": "Sample Plugin",
          "version": "1.0.0",
          "minLauncherVersion": "0.1.0",
          "description": "A synthetic manifest used only by validator tests.",
          "permissions": ["read-own-config"]
        }
        """;

    private const string InvalidManifest = """
        {
          "schemaVersion": 1,
          "id": "compat.bad-plugin",
          "name": "Bad Plugin",
          "version": "1.0.0",
          "minLauncherVersion": "0.1.0",
          "description": "Forbidden permission.",
          "permissions": ["read-credentials"]
        }
        """;

    [Fact]
    public static void PluginScanner_ReportsValidInvalidAndSkipsNonJson()
    {
        using var sandbox = new TestSandbox();
        var dir = sandbox.SubDir("scan-plugins");
        File.WriteAllText(Path.Combine(dir, "a-good.json"), ValidManifest);
        File.WriteAllText(Path.Combine(dir, "b-bad.json"), InvalidManifest);
        File.WriteAllText(Path.Combine(dir, "readme.txt"), "ignored");

        var result = PluginScanner.Scan(dir, "0.1.0");
        Assert.Null(result.Error);
        Assert.Equal(2, result.Total);
        Assert.Equal(1, result.Valid);
        Assert.Equal(1, result.Invalid);
        Assert.False(result.Truncated);
        Assert.Equal("a-good.json", result.Files[0].FileName);
        Assert.True(result.Files[0].IsValid);
        Assert.Equal("compat.sample-plugin", result.Files[0].Id);
        Assert.Equal("Sample Plugin", result.Files[0].Name);
        Assert.Equal("1.0.0", result.Files[0].Version);
        Assert.Equal("b-bad.json", result.Files[1].FileName);
        Assert.False(result.Files[1].IsValid);
        Assert.True(result.Files[1].Errors.Count > 0);
    }

    [Fact]
    public static void PluginScanner_HandlesMissingDirectoryAndOversizeManifest()
    {
        using var sandbox = new TestSandbox();
        var missing = PluginScanner.Scan(Path.Combine(sandbox.Root, "missing-plugins"), "0.1.0");
        Assert.NotNull(missing.Error);
        Assert.Equal(0, missing.Total);
        Assert.Equal(0, missing.Invalid);

        var dir = sandbox.SubDir("oversize-plugins");
        File.WriteAllText(Path.Combine(dir, "big.json"), new string(' ', PluginManifestValidator.MaxManifestBytes + 64));
        var oversize = PluginScanner.Scan(dir, "0.1.0");
        Assert.Equal(1, oversize.Total);
        Assert.Equal(1, oversize.Invalid);
        Assert.Contains("exceeds", oversize.Files[0].Errors[0]);
    }
}

public static class LogSummarizerTests
{
    private static string Line(DateTimeOffset timestamp, string level, string component, string eventName, Dictionary<string, string?>? fields = null) =>
        JsonSerializer.Serialize(new LogEntry(timestamp, level, component, eventName, fields ?? new Dictionary<string, string?>()));

    private static readonly DateTimeOffset BaseTime = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public static void LogSummarizer_CountsLevelsComponentsEventsAndTimestamps()
    {
        using var sandbox = new TestSandbox();
        File.WriteAllLines(Path.Combine(sandbox.Paths.LogsDir, "app.jsonl"),
        [
            Line(BaseTime, "info", "core", "start"),
            Line(BaseTime.AddSeconds(5), "warn", "core", "slow"),
            Line(BaseTime.AddSeconds(10), "error", "net", "timeout"),
            Line(BaseTime.AddSeconds(15), "info", "cli", "done"),
        ]);

        var summary = LogSummarizer.Summarize(sandbox.Paths);
        Assert.Equal(1, summary.FilesScanned);
        Assert.Equal(4, summary.Entries);
        Assert.Equal(4, summary.EntriesRead);
        Assert.Equal(0, summary.MalformedLines);
        Assert.Equal(BaseTime, summary.FirstTimestamp);
        Assert.Equal(BaseTime.AddSeconds(15), summary.LastTimestamp);
        Assert.Equal(2, summary.Levels["info"]);
        Assert.Equal(1, summary.Levels["warn"]);
        Assert.Equal(1, summary.Levels["error"]);
        Assert.Equal(2, summary.Components["core"]);
        Assert.Equal(1, summary.Components["net"]);
        Assert.Equal(1, summary.Events["timeout"]);
        Assert.Equal(1, summary.Errors.Count);
        Assert.Equal("timeout", summary.Errors[0].Event);
    }

    [Fact]
    public static void LogSummarizer_NeverExposesErrorFieldValues()
    {
        using var sandbox = new TestSandbox();
        var secretPath = Path.Combine(sandbox.Root, "private", "notes.txt");
        File.WriteAllLines(Path.Combine(sandbox.Paths.LogsDir, "app.jsonl"),
        [
            Line(BaseTime, "error", "auth", "failed", new Dictionary<string, string?>
            {
                ["password"] = "hunter2",
                ["token"] = "abc.def",
                ["path"] = secretPath,
                ["note"] = "failed reading D:\\Private\\save.dat Authorization: Bearer abc.def.ghi",
                ["attempt"] = "3",
            }),
        ]);

        var summary = LogSummarizer.Summarize(sandbox.Paths, LogSummarizer.DefaultLimit, sandbox.Guard.RedactPath);
        Assert.Equal(1, summary.Errors.Count);
        var error = summary.Errors[0];
        Assert.Equal("auth", error.Component);
        Assert.Equal("failed", error.Event);
        var json = JsonSerializer.Serialize(summary);
        Assert.DoesNotContain("hunter2", json);
        Assert.DoesNotContain("abc.def", json);
        Assert.DoesNotContain("D:\\\\Private", json);
        Assert.DoesNotContain("notes.txt", json);
        Assert.DoesNotContain("hunter2", error.ToString());
    }

    [Fact]
    public static void LogSummarizer_NewestFilesGetBudgetAndSurviveFileCap()
    {
        using var sandbox = new TestSandbox();
        var logs = sandbox.Paths.LogsDir;
        // Five files each over the 2 MiB per-file cap: newest four consume the 8 MiB total; oldest is skipped.
        for (var i = 4; i >= 1; i--)
        {
            var sb = new StringBuilder();
            for (var n = 0; n < 60000; n++)
                sb.Append(Line(BaseTime.AddMinutes(-i), "info", "core", "old-" + i)).Append('\n');
            if (i == 4) sb.Append(Line(BaseTime.AddMinutes(-4), "error", "old", "oldest-error")).Append('\n');
            Assert.True(sb.Length > LogSummarizer.MaxBytesPerFile);
            var path = Path.Combine(logs, $"app.{i}.jsonl");
            File.WriteAllText(path, sb.ToString());
            File.SetLastWriteTimeUtc(path, BaseTime.UtcDateTime.AddMinutes(-i));
        }
        var newest = new StringBuilder();
        for (var n = 0; n < 60000; n++)
            newest.Append(Line(BaseTime, "info", "core", "newest-tick-" + n)).Append('\n');
        newest.Append(Line(BaseTime, "error", "new", "newest-error")).Append('\n');
        Assert.True(newest.Length > LogSummarizer.MaxBytesPerFile);
        var newestPath = Path.Combine(logs, "app.jsonl");
        File.WriteAllText(newestPath, newest.ToString());
        File.SetLastWriteTimeUtc(newestPath, BaseTime.UtcDateTime);

        var summary = LogSummarizer.Summarize(sandbox.Paths, 20);
        Assert.True(summary.Truncated);
        Assert.Equal(4, summary.FilesScanned);
        Assert.Equal(1, summary.FilesSkipped);
        Assert.True(summary.Errors.Any(e => e.Event == "newest-error"));
        Assert.False(summary.Errors.Any(e => e.Event == "oldest-error"));
    }

    [Fact]
    public static void LogSummarizer_FileCapKeepsNewestByModifiedTime()
    {
        using var sandbox = new TestSandbox();
        var logs = sandbox.Paths.LogsDir;
        for (var i = 0; i < 70; i++)
        {
            var path = Path.Combine(logs, $"base{i:D2}.jsonl");
            File.WriteAllText(path, Line(BaseTime.AddMinutes(i), "info", "core", "evt-" + i) + "\n");
            File.SetLastWriteTimeUtc(path, BaseTime.UtcDateTime.AddMinutes(i));
        }
        var summary = LogSummarizer.Summarize(sandbox.Paths, 10);
        Assert.True(summary.Truncated);
        Assert.Equal(LogSummarizer.MaxFiles, summary.FilesScanned);
        Assert.Equal(6, summary.FilesSkipped);
        Assert.True(summary.Events.ContainsKey("evt-69"));
        Assert.False(summary.Events.ContainsKey("evt-0"));
    }

    [Fact]
    public static void LogSummarizer_HandlesMissingCorruptAndRotatedFiles()
    {
        using var sandbox = new TestSandbox();
        var missing = LogSummarizer.SummarizeDirectory(Path.Combine(sandbox.Root, "no-logs"));
        Assert.Equal(0, missing.FilesScanned);
        Assert.Equal(0, missing.Entries);
        Assert.Equal(0, missing.Errors.Count);

        var logs = sandbox.Paths.LogsDir;
        File.WriteAllLines(Path.Combine(logs, "app.2.jsonl"), [Line(BaseTime, "info", "core", "oldest")]);
        File.WriteAllLines(Path.Combine(logs, "app.1.jsonl"), [Line(BaseTime.AddMinutes(1), "info", "core", "middle"), "corrupt line"]);
        File.WriteAllLines(Path.Combine(logs, "app.jsonl"), [Line(BaseTime.AddMinutes(2), "error", "core", "newest")]);

        var summary = LogSummarizer.Summarize(sandbox.Paths);
        Assert.Equal(3, summary.FilesScanned);
        Assert.Equal(3, summary.Entries);
        Assert.Equal(1, summary.MalformedLines);
        Assert.Equal(BaseTime, summary.FirstTimestamp);
        Assert.Equal(BaseTime.AddMinutes(2), summary.LastTimestamp);
        Assert.Equal(1, summary.Errors.Count);
        Assert.Equal("newest", summary.Errors[0].Event);
    }

    [Fact]
    public static void LogSummarizer_LimitKeepsMostRecentEntries()
    {
        using var sandbox = new TestSandbox();
        File.WriteAllLines(Path.Combine(sandbox.Paths.LogsDir, "app.jsonl"),
        [
            Line(BaseTime, "info", "core", "one"),
            Line(BaseTime.AddSeconds(1), "warn", "core", "two"),
            Line(BaseTime.AddSeconds(2), "error", "core", "three"),
        ]);

        var summary = LogSummarizer.Summarize(sandbox.Paths, 2);
        Assert.Equal(2, summary.Entries);
        Assert.Equal(3, summary.EntriesRead);
        Assert.Equal(BaseTime.AddSeconds(1), summary.FirstTimestamp);
        Assert.Equal(BaseTime.AddSeconds(2), summary.LastTimestamp);
        Assert.Equal(1, summary.Levels["warn"]);
        Assert.Equal(1, summary.Levels["error"]);
        Assert.Equal(0, summary.Levels.GetValueOrDefault("info"));
        Assert.Equal(1, summary.Errors.Count);
        Assert.Equal("three", summary.Errors[0].Event);
    }

    [Fact]
    public static void LogSummarizer_ByteBoundTruncatesLargeLogs()
    {
        using var sandbox = new TestSandbox();
        var builder = new StringBuilder();
        for (var i = 0; i < 30000; i++)
            builder.Append(Line(BaseTime.AddMilliseconds(i), "info", "core", "tick")).Append('\n');
        Assert.True(builder.Length > LogSummarizer.MaxBytesPerFile);
        File.WriteAllText(Path.Combine(sandbox.Paths.LogsDir, "app.jsonl"), builder.ToString());

        var summary = LogSummarizer.Summarize(sandbox.Paths, LogSummarizer.DefaultLimit);
        Assert.True(summary.Truncated);
        Assert.Equal(1, summary.FilesScanned);
        Assert.Equal(summary.Limit, summary.Entries);
        Assert.True(summary.EntriesRead >= summary.Limit);
        Assert.Equal(0, summary.MalformedLines);
    }
}

public static class CompatibilityReportTests
{
    private static HardwareSnapshot MaliciousHardware() => Synthetic.Hardware() with
    {
        CpuName = "<script>alert(\"x\")</script> & Co",
        Gpus =
        [
            new GpuAdapterInfo(0, "<b>GPU \"quoted\"</b>", 0x10DE, 0x0001, "1.2.3", 8UL * 1024 * 1024 * 1024, false),
        ],
    };

    [Fact]
    public static void Report_BuildsSectionsAdviceAndJson()
    {
        using var sandbox = new TestSandbox();
        var hardware = Synthetic.Hardware();
        var report = CompatibilityReportBuilder.Build(hardware, sandbox.Paths, sandbox.Guard, sandbox.Clock, AppInfo.Version);

        Assert.Equal(1, report.SchemaVersion);
        Assert.Equal(sandbox.Clock.UtcNow, report.GeneratedUtc);
        Assert.Equal(AppInfo.Version, report.AppVersion);
        Assert.SequenceEqual(["hardware", "capabilities", "advice", "workspace"], report.Sections.Select(s => s.Id));
        Assert.NotNull(report.Advice);
        Assert.Equal(AdviceEngine.Fidelity30, report.Advice!.Profile);
        Assert.NotNull(report.WorkspaceHealth);
        Assert.Equal("pass", report.WorkspaceHealth!.Overall);
        Assert.True(report.Sections.All(s => s.Fields.Count > 0));

        var json = CompatibilityReportBuilder.Render(report, "json");
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(1, doc.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("fidelity30", doc.RootElement.GetProperty("advice").GetProperty("profile").GetString());
        Assert.Equal("pass", doc.RootElement.GetProperty("workspaceHealth").GetProperty("overall").GetString());
        Assert.Contains("\"generatedUtc\"", json);

        var markdown = CompatibilityReportBuilder.Render(report, "markdown");
        Assert.Contains("# CompatLab VI compatibility report", markdown);
        Assert.Contains("## Recommended tuning", markdown);
        Assert.Contains("fidelity30", markdown);
        Assert.Throws<ArgumentException>(() => CompatibilityReportBuilder.Render(report, "pdf"));
    }

    [Fact]
    public static void Report_HtmlRendersEscapedValuesAndDoctorDetails()
    {
        using var sandbox = new TestSandbox();
        File.WriteAllText(
            Path.Combine(sandbox.Paths.PluginsDir, "bad.json"),
            "{\"schemaVersion\":1,\"id\":\"compat.bad-plugin\",\"name\":\"Bad Plugin\",\"version\":\"1.0.0\",\"minLauncherVersion\":\"0.1.0\",\"description\":\"Forbidden permission.\",\"permissions\":[\"<img src=x onerror=alert(1)>\"]}");
        var report = CompatibilityReportBuilder.Build(MaliciousHardware(), sandbox.Paths, sandbox.Guard, sandbox.Clock, AppInfo.Version);
        var html = CompatibilityReportBuilder.Render(report, "html");

        Assert.Contains("<!DOCTYPE html>", html);
        Assert.Contains("&lt;script&gt;alert(&quot;x&quot;)&lt;/script&gt; &amp; Co", html);
        Assert.Contains("&lt;img src=x onerror=alert(1)&gt;", html);
        Assert.DoesNotContain("<script>alert", html);
        Assert.DoesNotContain("<img src=x", html);
        Assert.Contains("&lt;b&gt;GPU &quot;quoted&quot;&lt;/b&gt;", html);
    }

    [Fact]
    public static void Report_SanitizesPersonalPathsBeforeRendering()
    {
        using var sandbox = new TestSandbox();
        var hardware = Synthetic.Hardware() with { CpuName = "C:\\Users\\Alice\\secret\\cpu" };
        var report = CompatibilityReportBuilder.Build(hardware, sandbox.Paths, sandbox.Guard, sandbox.Clock, AppInfo.Version);
        var json = CompatibilityReportBuilder.RenderJson(report);
        var markdown = CompatibilityReportBuilder.RenderMarkdown(report);
        var html = CompatibilityReportBuilder.RenderHtml(report);

        Assert.DoesNotContain("Alice", json);
        Assert.DoesNotContain("Alice", markdown);
        Assert.DoesNotContain("Alice", html);
        Assert.Contains("%USERPROFILE%", json);
        Assert.Equal(0, ReportSanitizer.Inspect(markdown).Findings.Count);
    }

    [Fact]
    public static void Report_RedactsStructuredAdviceAndDoctorAndPlantedSecrets()
    {
        using var sandbox = new TestSandbox();
        // Low-VRAM hardware puts the GPU adapter name into advice.reasons, which JSON serializes directly.
        var hardware = Synthetic.Hardware() with
        {
            TotalMemoryBytes = 8UL * 1024 * 1024 * 1024,
            Gpus = [new GpuAdapterInfo(0, "C:\\Users\\Alice\\secret\\gpu", 0x10DE, 0x0001, "1.2.3", 4UL * 1024 * 1024 * 1024, false)],
        };
        var doctor = new DoctorReport
        {
            Checks = [new DoctorCheck("workspace.root", "Root", "pass", "Loaded token=supersecret from internal cache")],
        };
        var advice = new TuningRecommendation("conservative", "Conservative", "token=planted123", AdviceConfidence.High, ["C:\\Users\\Alice\\reason"], ["api_key=leaked456"]);
        var report = CompatibilityReportBuilder.Build(hardware, [], advice, doctor, AppInfo.Version, sandbox.Clock);
        var json = CompatibilityReportBuilder.RenderJson(report);
        var markdown = CompatibilityReportBuilder.RenderMarkdown(report);

        foreach (var content in new[] { json, markdown })
        {
            Assert.DoesNotContain("Alice", content);
            Assert.DoesNotContain("supersecret", content);
            Assert.DoesNotContain("planted123", content);
            Assert.DoesNotContain("leaked456", content);
            Assert.Equal(0, ReportSanitizer.Inspect(content).Findings.Count);
        }
        Assert.Contains("%USERPROFILE%", json);

        // The fail-closed gate catches what redaction could not strip (external absolute path, bare secret).
        var planted = ReportSanitizer.Inspect("failed reading D:\\Private\\save.dat token=unredacted-value");
        Assert.True(planted.Findings.Count >= 2);
        Assert.True(planted.ContainsExternalAbsolutePath);
        Assert.True(planted.ContainsSecretPattern);

        var externalHardware = Synthetic.Hardware() with
        {
            TotalMemoryBytes = 8UL * 1024 * 1024 * 1024,
            Gpus = [new GpuAdapterInfo(0, "D:\\Private\\gpu", 0x10DE, 0x0001, "1.2.3", 4UL * 1024 * 1024 * 1024, false)],
        };
        var externalReport = CompatibilityReportBuilder.Build(externalHardware, [], advice, doctor, AppInfo.Version, sandbox.Clock);
        Assert.True(ReportSanitizer.Inspect(CompatibilityReportBuilder.RenderJson(externalReport)).ContainsExternalAbsolutePath);
    }

    [Fact]
    public static void Report_FallbackCapabilitiesUseTestbedLocator()
    {
        using var sandbox = new TestSandbox();
        var testbed = Path.Combine(sandbox.Paths.Root, "artifacts", "bin", "Compat.GraphicsTestbed.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(testbed)!);
        File.WriteAllText(testbed, "stub");
        var hardware = Synthetic.Hardware() with { Capabilities = [] };
        var report = CompatibilityReportBuilder.Build(hardware, sandbox.Paths, sandbox.Guard, sandbox.Clock, AppInfo.Version);
        var section = report.Sections.Single(s => s.Id == "capabilities");
        Assert.Contains(section.Fields, f => f.Key == "cap.graphics.d3d12.testbed" && f.Value.Contains("binary present=True", StringComparison.Ordinal));
    }

    [Fact]
    public static void Report_ExportRefusesExistingFileWithoutAllowOverwrite()
    {
        using var sandbox = new TestSandbox();
        var report = CompatibilityReportBuilder.Build(Synthetic.Hardware(), sandbox.Paths, sandbox.Guard, sandbox.Clock, AppInfo.Version);
        var target = Path.Combine(sandbox.Paths.ReportsDir, "existing.md");
        Directory.CreateDirectory(sandbox.Paths.ReportsDir);
        File.WriteAllText(target, "keep me");

        var refused = CompatibilityReportBuilder.Export(report, "markdown", target, sandbox.Guard);
        Assert.False(refused.Success);
        Assert.Contains("--yes", refused.Error);
        Assert.Equal("keep me", File.ReadAllText(target));

        var allowed = CompatibilityReportBuilder.Export(report, "markdown", target, sandbox.Guard, allowOverwrite: true);
        Assert.True(allowed.Success);
        Assert.Contains("# CompatLab VI compatibility report", File.ReadAllText(target));
    }

    [Fact]
    public static void Report_ExportValidatesWorkspacePath()
    {
        using var sandbox = new TestSandbox();
        var report = CompatibilityReportBuilder.Build(Synthetic.Hardware(), sandbox.Paths, sandbox.Guard, sandbox.Clock, AppInfo.Version);
        var inside = Path.Combine(sandbox.Paths.ReportsDir, "nested", "compat.html");
        var exported = CompatibilityReportBuilder.Export(report, "html", inside, sandbox.Guard);
        Assert.True(exported.Success);
        Assert.Equal(inside, exported.Path);
        Assert.True(File.Exists(inside));
        Assert.Contains("<!DOCTYPE html>", File.ReadAllText(inside));

        var outside = Path.Combine(Path.GetDirectoryName(sandbox.Root)!, "escape-report.html");
        var rejected = CompatibilityReportBuilder.Export(report, "html", outside, sandbox.Guard);
        Assert.False(rejected.Success);
        Assert.Contains("inside the project workspace", rejected.Error);
        Assert.False(File.Exists(outside));

        var traversal = Path.Combine(sandbox.Root, "reports", "..", "..", "escape-report.html");
        var rejectedTraversal = CompatibilityReportBuilder.Export("<p>x</p>", traversal, sandbox.Guard);
        Assert.False(rejectedTraversal.Success);
        Assert.False(File.Exists(Path.GetFullPath(traversal)));
    }
}
