using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CompatLab.Core.Advice;
using CompatLab.Core.Capabilities;
using CompatLab.Core.Logging;
using CompatLab.Core.Models;
using CompatLab.Core.Workspace;

namespace CompatLab.Core.Reporting;

public sealed class ReportField
{
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}

public sealed class ReportSection
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public List<ReportField> Fields { get; set; } = [];
}

/// <summary>Sanitized compatibility report combining hardware/capabilities, advice, and workspace health.</summary>
public sealed class CompatibilityReport
{
    public int SchemaVersion { get; set; } = 1;
    public DateTimeOffset GeneratedUtc { get; set; }
    public string AppVersion { get; set; } = string.Empty;
    public string Notice { get; set; } = "Locally generated sanitized compatibility report. Nothing is uploaded automatically.";
    public List<ReportSection> Sections { get; set; } = [];
    public TuningRecommendation? Advice { get; set; }
    public DoctorReport? WorkspaceHealth { get; set; }
}

public static class CompatibilityReportBuilder
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Converters = { new JsonStringEnumConverter() },
    };

    public static CompatibilityReport Build(
        HardwareSnapshot hardware,
        WorkspacePaths paths,
        IPathGuard guard,
        ISystemClock? clock = null,
        string? appVersion = null)
    {
        ArgumentNullException.ThrowIfNull(hardware);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(guard);
        var capabilities = hardware.Capabilities.Count > 0
            ? hardware.Capabilities
            : CapabilityEvaluator.Evaluate(hardware, testbedBinaryPresent: TestbedExists(paths.Root));
        var advice = AdviceEngine.Recommend(hardware, capabilities);
        var doctor = WorkspaceDoctor.Run(paths, guard, appVersion ?? AppInfo.Version);
        return Build(hardware, capabilities, advice, doctor, appVersion ?? AppInfo.Version, clock);
    }

    public static CompatibilityReport Build(
        HardwareSnapshot? hardware,
        IReadOnlyList<CapabilityResult> capabilities,
        TuningRecommendation advice,
        DoctorReport workspaceHealth,
        string appVersion,
        ISystemClock? clock = null)
    {
        ArgumentNullException.ThrowIfNull(capabilities);
        ArgumentNullException.ThrowIfNull(advice);
        ArgumentNullException.ThrowIfNull(workspaceHealth);

        var report = new CompatibilityReport
        {
            GeneratedUtc = (clock ?? new SystemClock()).UtcNow,
            AppVersion = appVersion,
            Advice = SanitizeAdvice(advice),
            WorkspaceHealth = SanitizeDoctor(workspaceHealth),
        };

        var hardwareSection = new ReportSection { Id = "hardware", Title = "Hardware and graphics capabilities" };
        if (hardware is null)
        {
            Add(hardwareSection, "system.unavailable", "Hardware snapshot", "Unavailable — detection did not complete.");
        }
        else
        {
            Add(hardwareSection, "system.os", "Operating system", $"{hardware.OsCaption} ({hardware.OsVersion}) {hardware.Architecture}");
            Add(hardwareSection, "system.cpu", "CPU", $"{hardware.CpuName}; {hardware.PhysicalCores} cores / {hardware.LogicalProcessors} logical processors");
            Add(hardwareSection, "system.memory", "System memory", FormatGiB(hardware.TotalMemoryBytes));
            for (var i = 0; i < hardware.Gpus.Count; i++)
            {
                var gpu = hardware.Gpus[i];
                var number = i + 1;
                Add(hardwareSection, $"system.gpu.{number}", $"GPU {number}",
                    $"{gpu.Name}; vendor 0x{gpu.VendorId:X4}, device 0x{gpu.DeviceId:X4}; driver {gpu.DriverVersion}; dedicated memory {FormatGiB(gpu.DedicatedVideoMemoryBytes)}{(gpu.IsSoftware ? " (software adapter)" : string.Empty)}");
            }
            if (hardware.Gpus.Count == 0)
                Add(hardwareSection, "system.gpu", "GPU", "Unavailable — no adapter reported by detection.");
            foreach (var display in hardware.Displays)
            {
                Add(hardwareSection, $"system.display.{display.DeviceName}", $"Display {display.DeviceName}",
                    $"{display.Width}x{display.Height} @ {display.RefreshRateHz} Hz; DPI {display.Dpi}; primary={display.IsPrimary}");
            }
            if (hardware.Displays.Count == 0)
                Add(hardwareSection, "system.display", "Displays", "Unavailable — no active display reported.");
            Add(hardwareSection, "graphics.d3d12", "Direct3D 12",
                $"Runtime available={hardware.GraphicsApis.D3D12RuntimeAvailable}; feature level={hardware.GraphicsApis.D3D12FeatureLevelTested}; device created={hardware.GraphicsApis.D3D12DeviceCreated?.ToString() ?? "not tested"}; {hardware.GraphicsApis.D3D12Detail}");
            Add(hardwareSection, "graphics.vulkan", "Vulkan",
                $"Loader present={hardware.GraphicsApis.VulkanLoaderPresent}; {hardware.GraphicsApis.VulkanDetail}");
            Add(hardwareSection, "graphics.d3d11", "Direct3D 11 runtime", hardware.GraphicsApis.D3D11RuntimePresent.ToString());
            Add(hardwareSection, "graphics.dxgi", "DXGI", hardware.GraphicsApis.DxgiPresent.ToString());
            Add(hardwareSection, "power.state", "Power state",
                $"On AC power={hardware.Power.OnAcPower}; battery={(hardware.Power.BatteryPercent?.ToString(CultureInfo.InvariantCulture) ?? "unavailable")}%; scheme={hardware.Power.PowerScheme ?? "unknown"}; {hardware.Power.ThermalNote}");
            foreach (var sensor in hardware.Sensors)
                Add(hardwareSection, $"sensor.{sensor.Name}", $"Sensor: {sensor.Name}", $"{sensor.Value} {sensor.Unit} [{sensor.Source}] — {sensor.Note}");
            Add(hardwareSection, "system.probe", "Probe", $"{hardware.ProbeVersion} at {hardware.CapturedUtc:O}");
        }
        report.Sections.Add(hardwareSection);

        var capabilitySection = new ReportSection { Id = "capabilities", Title = "Capability matrix" };
        foreach (var capability in capabilities)
        {
            Add(capabilitySection, $"cap.{capability.Id}", capability.Title,
                $"{StatusLabels.ToDisplay(capability.Status)} — {capability.Summary} Evidence: {capability.Evidence}");
        }
        Add(capabilitySection, "cap.framegen.policy", "Frame generation policy",
            string.Join(" | ", FrameGenerationPolicy.Modes.Select(m => $"{m.Mode}: {m.Explanation}")));
        report.Sections.Add(capabilitySection);

        var adviceSection = new ReportSection { Id = "advice", Title = "Recommended tuning" };
        Add(adviceSection, "advice.profile", "Recommended profile", $"{advice.Profile} ({advice.DisplayName})");
        Add(adviceSection, "advice.confidence", "Confidence", advice.Confidence.ToString());
        Add(adviceSection, "advice.summary", "Summary", advice.Summary);
        for (var i = 0; i < advice.Reasons.Count; i++)
            Add(adviceSection, $"advice.reason.{i + 1}", $"Reason {i + 1}", advice.Reasons[i]);
        for (var i = 0; i < advice.Caveats.Count; i++)
            Add(adviceSection, $"advice.caveat.{i + 1}", $"Caveat {i + 1}", advice.Caveats[i]);
        report.Sections.Add(adviceSection);

        var workspaceSection = new ReportSection { Id = "workspace", Title = "Workspace health" };
        Add(workspaceSection, "workspace.overall", "Overall",
            $"{workspaceHealth.Overall.ToUpperInvariant()} (pass {workspaceHealth.Passed}, warn {workspaceHealth.Warnings}, fail {workspaceHealth.Failed})");
        foreach (var check in workspaceHealth.Checks)
            Add(workspaceSection, $"workspace.{check.Id}", check.Title, $"[{check.Status}] {check.Detail}");
        report.Sections.Add(workspaceSection);

        return report;
    }

    public static string Render(CompatibilityReport report, string format)
    {
        ArgumentNullException.ThrowIfNull(report);
        return (format ?? string.Empty).ToLowerInvariant() switch
        {
            "markdown" or "md" => RenderMarkdown(report),
            "json" => RenderJson(report),
            "html" => RenderHtml(report),
            _ => throw new ArgumentException($"Unsupported report format '{format}'. Expected markdown, json, or html.", nameof(format)),
        };
    }

    public static string RenderJson(CompatibilityReport report) => JsonSerializer.Serialize(report, JsonOptions);

    public static string RenderMarkdown(CompatibilityReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var sb = new StringBuilder();
        sb.AppendLine("# CompatLab VI compatibility report");
        sb.AppendLine();
        sb.AppendLine($"- Schema version: {report.SchemaVersion.ToString(CultureInfo.InvariantCulture)}");
        sb.AppendLine($"- Generated (UTC): {report.GeneratedUtc:O}");
        sb.AppendLine($"- App version: {report.AppVersion}");
        sb.AppendLine();
        sb.AppendLine(report.Notice);
        sb.AppendLine();
        foreach (var section in report.Sections)
        {
            sb.AppendLine($"## {section.Title}");
            sb.AppendLine();
            foreach (var field in section.Fields)
                sb.AppendLine($"- **{field.Label}** (`{field.Key}`): {SingleLine(field.Value)}");
            sb.AppendLine();
        }
        return sb.ToString();
    }

    public static string RenderHtml(CompatibilityReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"en\">");
        sb.AppendLine("<head>");
        sb.AppendLine("<meta charset=\"utf-8\">");
        sb.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
        sb.AppendLine($"<title>{Encode("CompatLab VI compatibility report")}</title>");
        sb.AppendLine("<style>body{font-family:system-ui,Segoe UI,Arial,sans-serif;max-width:960px;margin:2rem auto;padding:0 1rem;color:#1d232b;line-height:1.45}h1{font-size:1.5rem}h2{margin-top:1.75rem;border-bottom:1px solid #d6dbe1;padding-bottom:.25rem}dl{display:grid;grid-template-columns:minmax(12rem,18rem) 1fr;gap:.35rem 1rem}dt{font-weight:600}dd{margin:0;overflow-wrap:anywhere}.meta{color:#4a5561;font-size:.9rem}</style>");
        sb.AppendLine("</head>");
        sb.AppendLine("<body>");
        sb.AppendLine($"<h1>{Encode("CompatLab VI compatibility report")}</h1>");
        sb.AppendLine($"<p class=\"meta\">Schema {report.SchemaVersion.ToString(CultureInfo.InvariantCulture)} · Generated {Encode(report.GeneratedUtc.ToString("O", CultureInfo.InvariantCulture))} · App version {Encode(report.AppVersion)}</p>");
        sb.AppendLine($"<p>{Encode(report.Notice)}</p>");
        foreach (var section in report.Sections)
        {
            sb.AppendLine($"<section id=\"{Encode(section.Id)}\">");
            sb.AppendLine($"<h2>{Encode(section.Title)}</h2>");
            sb.AppendLine("<dl>");
            foreach (var field in section.Fields)
            {
                sb.AppendLine($"<dt>{Encode(field.Label)} <code>{Encode(field.Key)}</code></dt>");
                sb.AppendLine($"<dd>{Encode(field.Value)}</dd>");
            }
            sb.AppendLine("</dl>");
            sb.AppendLine("</section>");
        }
        sb.AppendLine("</body>");
        sb.AppendLine("</html>");
        return sb.ToString();
    }

    public static (bool Success, string? Path, string? Error) Export(CompatibilityReport report, string format, string outputPath, IPathGuard guard, bool allowOverwrite = false)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(guard);
        string content;
        try
        {
            content = Render(report, format);
        }
        catch (ArgumentException ex)
        {
            return (false, null, ex.Message);
        }
        return Export(content, outputPath, guard, allowOverwrite);
    }

    public static (bool Success, string? Path, string? Error) Export(string content, string outputPath, IPathGuard guard, bool allowOverwrite = false)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(guard);
        var check = guard.ValidateUnderRoot(outputPath, allowRoot: false);
        if (!check.IsValid)
            return (false, null, "Compatibility reports can only be exported inside the project workspace: " + (check.Message ?? "path rejected"));
        if (File.Exists(outputPath) && !allowOverwrite)
            return (false, null, "A file already exists at that path; pass --yes to overwrite it.");
        try
        {
            var directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            File.WriteAllText(outputPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return (true, outputPath, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (false, null, "Compatibility report could not be written: " + ex.Message);
        }
    }

    // The structured copies are serialized to JSON as-is, so they get the same redaction as section fields.
    private static TuningRecommendation SanitizeAdvice(TuningRecommendation advice) => new(
        Clean(advice.Profile),
        Clean(advice.DisplayName),
        Clean(advice.Summary),
        advice.Confidence,
        advice.Reasons.Select(Clean).ToList(),
        advice.Caveats.Select(Clean).ToList());

    private static DoctorReport SanitizeDoctor(DoctorReport doctor) => new()
    {
        Checks = doctor.Checks.Select(check => new DoctorCheck(Clean(check.Id), Clean(check.Title), Clean(check.Status), Clean(check.Detail))).ToList(),
    };

    private static string Clean(string? value) => SingleLine(LogRedactor.RedactText(value));

    private static bool TestbedExists(string root) =>
        File.Exists(Path.Combine(root, "artifacts", "bin", "Compat.GraphicsTestbed.exe"));

    private static void Add(ReportSection section, string key, string label, string value)
    {
        section.Fields.Add(new ReportField
        {
            Key = key,
            Label = SingleLine(LogRedactor.RedactText(label)),
            Value = SingleLine(LogRedactor.RedactText(value)),
        });
    }

    private static string SingleLine(string? value) =>
        (value ?? string.Empty).Replace("\r\n", " ", StringComparison.Ordinal).Replace('\r', ' ').Replace('\n', ' ').Trim();

    private static string Encode(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

    private static string FormatGiB(ulong bytes) =>
        bytes == 0 ? "unavailable/0" : (bytes / (1024.0 * 1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " GiB";
}
