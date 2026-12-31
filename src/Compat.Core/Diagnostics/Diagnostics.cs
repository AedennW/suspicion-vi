using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CompatLab.Core.Capabilities;
using CompatLab.Core.Logging;
using CompatLab.Core.Models;
using CompatLab.Core.Settings;
using CompatLab.Core.Targets;
using CompatLab.Core.Workspace;

namespace CompatLab.Core.Diagnostics;

public sealed class DiagnosticReport
{
    public int SchemaVersion { get; set; } = 1;
    public DateTimeOffset GeneratedUtc { get; set; }
    public string AppVersion { get; set; } = string.Empty;
    public string Notice { get; set; } = "Locally generated sanitized report. Nothing is uploaded automatically.";
    public List<DiagnosticSection> Sections { get; set; } = [];
}

public sealed class DiagnosticSection
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public List<DiagnosticField> Fields { get; set; } = [];
}

public sealed class DiagnosticField
{
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}

public sealed record DiagnosticInput(
    HardwareSnapshot? Hardware,
    AppSettings Settings,
    IReadOnlyList<CapabilityResult> Capabilities,
    int BenchmarkCount,
    BenchmarkRecord? LatestBenchmark,
    TargetMetadataInspection? TargetMetadata,
    IReadOnlyList<LogEntry> RecentLogs,
    string? WorkspaceRoot,
    string AppVersion);

public static class DiagnosticReportBuilder
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static DiagnosticReport Build(DiagnosticInput input, ISystemClock? clock = null)
    {
        var report = new DiagnosticReport
        {
            GeneratedUtc = (clock ?? new SystemClock()).UtcNow,
            AppVersion = input.AppVersion,
        };

        var system = new DiagnosticSection { Id = "system", Title = "System and graphics capabilities" };
        if (input.Hardware is { } hw)
        {
            Add(system, "system.os", "Operating system", $"{hw.OsCaption} ({hw.OsVersion}) {hw.Architecture}");
            Add(system, "system.cpu", "CPU", $"{hw.CpuName}; {hw.PhysicalCores} cores / {hw.LogicalProcessors} logical processors");
            Add(system, "system.memory", "System memory", FormatGiB(hw.TotalMemoryBytes));
            for (var i = 0; i < hw.Gpus.Count; i++)
            {
                var gpu = hw.Gpus[i];
                var number = i + 1;
                Add(system, $"system.gpu.{number}", $"GPU {number}", $"{gpu.Name}; vendor 0x{gpu.VendorId:X4}, device 0x{gpu.DeviceId:X4}; driver {gpu.DriverVersion}; dedicated memory reported {FormatGiB(gpu.DedicatedVideoMemoryBytes)}{(gpu.IsSoftware ? " (software adapter)" : string.Empty)}");
            }
            if (hw.Gpus.Count == 0) Add(system, "system.gpu", "GPU", "Unavailable — no adapter reported by detection.");
            foreach (var d in hw.Displays)
            {
                Add(system, $"system.display.{d.DeviceName}", $"Display {d.DeviceName}", $"{d.Width}x{d.Height} @ {d.RefreshRateHz} Hz; DPI {d.Dpi}; primary={d.IsPrimary}");
            }
            if (hw.Displays.Count == 0) Add(system, "system.display", "Displays", "Unavailable — no active display reported.");
            Add(system, "graphics.d3d12", "Direct3D 12 runtime probe", $"Runtime DLL={hw.GraphicsApis.D3D12RuntimeAvailable}; device created={hw.GraphicsApis.D3D12DeviceCreated?.ToString() ?? "not tested"}; {hw.GraphicsApis.D3D12Detail}");
            Add(system, "graphics.vulkan", "Vulkan loader", $"present={hw.GraphicsApis.VulkanLoaderPresent}; {hw.GraphicsApis.VulkanDetail}");
            Add(system, "power.state", "Power state", $"{hw.Power.PowerStateText()}; {hw.Power.ThermalNote}");
            foreach (var sensor in hw.Sensors)
                Add(system, $"sensor.{sensor.Name}", $"Sensor: {sensor.Name}", $"{sensor.Value} {sensor.Unit} [{sensor.Source}] — {sensor.Note}");
            Add(system, "system.probe", "Probe", $"{hw.ProbeVersion} at {hw.CapturedUtc:O}");
        }
        else
        {
            Add(system, "system.unavailable", "Hardware snapshot", "Unavailable — detection did not complete.");
        }
        report.Sections.Add(system);

        var caps = new DiagnosticSection { Id = "capabilities", Title = "Capability matrix" };
        foreach (var c in input.Capabilities)
        {
            Add(caps, $"cap.{c.Id}", c.Title, $"{StatusLabels.ToDisplay(c.Status)} — {c.Summary} Evidence: {c.Evidence}");
        }
        Add(caps, "cap.framegen.policy", "Frame generation policy",
            string.Join(" | ", FrameGenerationPolicy.Modes.Select(m => $"{m.Mode}: {m.Explanation}")));
        report.Sections.Add(caps);

        var config = new DiagnosticSection { Id = "settings", Title = "Settings (sanitized)" };
        var s = input.Settings;
        AddSetting(config, s, "general.startPage", "Start page", s.General.StartPage);
        AddSetting(config, s, "target.path", "Target folder", string.IsNullOrEmpty(s.Target.Path) ? "(none)" : TargetValidator.SanitizeDisplayPath(s.Target.Path));
        AddSetting(config, s, "target.authorizationConfirmed", "Read-only authorization confirmed", s.Target.AuthorizationConfirmed.ToString());
        AddSetting(config, s, "graphics.backend", "Graphics backend", s.Graphics.Backend);
        AddSetting(config, s, "graphics.adapterIndex", "Adapter index", s.Graphics.AdapterIndex?.ToString(CultureInfo.InvariantCulture) ?? "auto");
        AddSetting(config, s, "graphics.vsync", "V-Sync", s.Graphics.VSync.ToString());
        AddSetting(config, s, "graphics.frameCapFps", "Frame cap", s.Graphics.FrameCapFps.ToString(CultureInfo.InvariantCulture));
        AddSetting(config, s, "benchmark.warmupSeconds", "Benchmark warm-up (s)", s.Benchmark.WarmupSeconds.ToString(CultureInfo.InvariantCulture));
        AddSetting(config, s, "benchmark.durationSeconds", "Benchmark duration (s)", s.Benchmark.DurationSeconds.ToString(CultureInfo.InvariantCulture));
        AddSetting(config, s, "benchmark.capFrames", "Benchmark frame cap", s.Benchmark.CapFrames.ToString(CultureInfo.InvariantCulture));
        AddSetting(config, s, "diagnostics.minimumLevel", "Log level", s.Diagnostics.MinimumLevel);
        AddSetting(config, s, "diagnostics.maxLogBytes", "Log rotation size", s.Diagnostics.MaxLogBytes.ToString(CultureInfo.InvariantCulture));
        AddSetting(config, s, "diagnostics.retainedLogFiles", "Retained log files", s.Diagnostics.RetainedLogFiles.ToString(CultureInfo.InvariantCulture));
        AddSetting(config, s, "experimental.enabled", "Experimental flags", s.Experimental.Enabled.ToString());
        AddSetting(config, s, "experimental.selectedScene", "Experimental scene", s.Experimental.SelectedScene);
        report.Sections.Add(config);

        var bench = new DiagnosticSection { Id = "benchmarks", Title = "Benchmark summary" };
        Add(bench, "benchmark.count", "Stored valid records", input.BenchmarkCount.ToString(CultureInfo.InvariantCulture));
        if (input.LatestBenchmark is { Summary: { } sum } latest)
        {
            Add(bench, "benchmark.latest", "Latest run", $"{latest.TimestampUtc:O}; scene {latest.SceneId} v{latest.SceneVersion}; {latest.Width}x{latest.Height}; average {sum.AverageFps:F2} FPS; 1% low {sum.OnePercentLowFps:F2} FPS; 99th percentile frame time {sum.P99FrameTimeMs:F3} ms; samples {sum.SampleCount}; complete={latest.Validity?.Complete}");
        }
        else
        {
            Add(bench, "benchmark.latest", "Latest run", "None recorded.");
        }
        report.Sections.Add(bench);

        var target = new DiagnosticSection { Id = "target", Title = "Target metadata summary" };
        if (input.TargetMetadata is { } meta)
        {
            Add(target, "target.summary", "Target", $"{meta.SanitizedTarget}; top-level entries {meta.TopLevelEntryCount}; returned {meta.ReturnedEntries}; truncated={meta.Truncated}; inspected {meta.InspectedUtc:O}");
            Add(target, "target.disclaimer", "Disclaimer", meta.Disclaimer);
        }
        else
        {
            Add(target, "target.summary", "Target", "No metadata inspection result available.");
        }
        report.Sections.Add(target);

        var logs = new DiagnosticSection { Id = "logs", Title = "Recent warnings and errors" };
        var selected = input.RecentLogs.Where(l => l.Level is "warn" or "error").TakeLast(20).ToList();
        if (selected.Count == 0) Add(logs, "logs.recent", "Recent issues", "No warnings or errors in the log tail.");
        for (var i = 0; i < selected.Count; i++)
        {
            var l = selected[i];
            var fields = l.Fields is null ? string.Empty : string.Join(" ", l.Fields.Select(kv => $"{kv.Key}={LogRedactor.RedactText(kv.Value)}"));
            Add(logs, $"logs.recent.{i}", "Log entry", $"{l.Timestamp:O} [{l.Level}] {l.Component}/{l.Event} {LogRedactor.RedactText(fields)}".Trim());
        }
        report.Sections.Add(logs);
        return report;
    }

    private static void Add(DiagnosticSection section, string key, string label, string value) =>
        section.Fields.Add(new DiagnosticField { Key = key, Label = label, Value = LogRedactor.RedactText(value) });

    private static void AddSetting(DiagnosticSection section, AppSettings settings, string path, string label, string value)
    {
        var source = SettingsProvenance.SourceOf(settings, path);
        section.Fields.Add(new DiagnosticField { Key = "settings." + path, Label = label, Value = $"{value} [source: {source}]" });
    }

    private static string FormatGiB(ulong bytes) =>
        bytes == 0 ? "unavailable/0" : $"{bytes / (1024.0 * 1024.0 * 1024.0):F1} GiB";

    public static DiagnosticReport ApplyExclusions(DiagnosticReport report, ISet<string> excludedKeys)
    {
        var copy = Clone(report);
        foreach (var section in copy.Sections)
            section.Fields.RemoveAll(f => excludedKeys.Contains(f.Key));
        copy.Sections.RemoveAll(s => s.Fields.Count == 0);
        return copy;
    }

    private static DiagnosticReport Clone(DiagnosticReport report)
    {
        var json = JsonSerializer.Serialize(report, SerializerOptions);
        return JsonSerializer.Deserialize<DiagnosticReport>(json, SerializerOptions) ?? new DiagnosticReport();
    }

    public static string RenderJson(DiagnosticReport report) => JsonSerializer.Serialize(report, SerializerOptions);

    public static string RenderText(DiagnosticReport report, ISet<string>? excludedKeys = null)
    {
        var filtered = excludedKeys is { Count: > 0 } ? ApplyExclusions(report, excludedKeys) : report;
        var sb = new StringBuilder();
        sb.AppendLine($"CompatLab VI diagnostic report (schema {filtered.SchemaVersion})");
        sb.AppendLine($"Generated: {filtered.GeneratedUtc:O}");
        sb.AppendLine($"App version: {filtered.AppVersion}");
        sb.AppendLine(filtered.Notice);
        sb.AppendLine();
        foreach (var section in filtered.Sections)
        {
            sb.AppendLine($"## {section.Title}");
            foreach (var field in section.Fields)
                sb.AppendLine($"- {field.Label}: {LogRedactor.RedactText(field.Value)}");
            sb.AppendLine();
        }
        return sb.ToString();
    }

    public static (bool Success, string? Path, string? Error) Export(DiagnosticReport report, ISet<string> excludedKeys, string outputPath, IPathGuard guard)
    {
        var check = guard.ValidateUnderRoot(outputPath, allowRoot: false);
        if (!check.IsValid)
            return (false, null, "Diagnostic reports can only be exported inside the project workspace: " + (check.Message ?? "path rejected"));
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
            var filtered = ApplyExclusions(report, excludedKeys);
            File.WriteAllText(outputPath, RenderJson(filtered), new UTF8Encoding(false));
            return (true, outputPath, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (false, null, "Report could not be written: " + ex.Message);
        }
    }
}

public static class PowerStateExtensions
{
    public static string PowerStateText(this PowerStateInfo power) =>
        power.OnAcPower ? (power.BatteryPercent is null ? "AC power" : $"AC power; battery {power.BatteryPercent}%") : "On battery";
}

public sealed record SanitizedReportCheck(bool ContainsUserProfile, bool ContainsExternalAbsolutePath, bool ContainsSecretPattern, IReadOnlyList<string> Findings);

public static class ReportSanitizer
{
    public static SanitizedReportCheck Inspect(string text)
    {
        var findings = new List<string>();
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var user = Environment.UserName;
        var containsProfile = !string.IsNullOrEmpty(profile) && text.Contains(profile, StringComparison.OrdinalIgnoreCase);
        if (containsProfile) findings.Add("User profile path detected.");
        if (!string.IsNullOrEmpty(user) && System.Text.RegularExpressions.Regex.IsMatch(text, $@"(?i)\b{System.Text.RegularExpressions.Regex.Escape(user)}\b"))
            findings.Add("Account name token detected.");
        var externalPath = System.Text.RegularExpressions.Regex.IsMatch(text, @"(?i)\b[A-Z]:\\(?!…|Users\\|Windows|Program)");
        if (externalPath) findings.Add("External absolute path pattern detected.");
        var secret = System.Text.RegularExpressions.Regex.IsMatch(text, @"(?i)\b(password|token|secret|api[_-]?key)\b\s*[=:]\s*(?!\[REDACTED\])\S+");
        if (secret) findings.Add("Unredacted secret pattern detected.");
        return new(containsProfile, externalPath, secret, findings);
    }
}
