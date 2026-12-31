using CompatLab.Core.Benchmarks;
using CompatLab.Core.Capabilities;
using CompatLab.Core.Models;
using CompatLab.Core.Settings;
using CompatLab.Core.Targets;

namespace CompatLab.Core.Compatibility;

public sealed record CompatibilityCheck(string Id, string Title, StatusIndicator Status, string Message, string Detail);

public sealed record CompatibilitySummary(
    StatusIndicator OverallStatus,
    string Headline,
    string Detail,
    IReadOnlyList<CompatibilityCheck> Checks);

public static class CompatibilityEvaluator
{
    public static CompatibilitySummary Evaluate(
        HardwareSnapshot snapshot,
        AppSettings settings,
        IReadOnlyList<SettingsIssue> settingsIssues,
        TargetValidationResult target,
        bool testbedPresent,
        bool testbedVerifiedThisSession)
    {
        var checks = new List<CompatibilityCheck>();
        var configErrors = settingsIssues.Where(i => i.Severity == SettingsSeverity.Error).ToList();
        checks.Add(new("config", "Configuration",
            configErrors.Count == 0 ? (settingsIssues.Any(i => i.Severity == SettingsSeverity.Warning) ? StatusIndicator.NeedsAttention : StatusIndicator.Ready) : StatusIndicator.NeedsAttention,
            configErrors.Count == 0 ? (settingsIssues.Any(i => i.Severity == SettingsSeverity.Warning) ? "Loaded with warnings." : "Configuration is valid.") : "Configuration has errors.",
            configErrors.Count == 0 ? $"schema {settings.SchemaVersion}" : string.Join(" ", configErrors.Take(2).Select(e => e.Message))));

        var d3d12 = snapshot.GraphicsApis.D3D12DeviceCreated;
        checks.Add(new("d3d12", "Direct3D 12 device probe",
            d3d12 == true ? StatusIndicator.Ready : d3d12 == false ? StatusIndicator.Unsupported : StatusIndicator.Unknown,
            d3d12 == true ? "Default adapter supports D3D12 device creation." : d3d12 == false ? "D3D12 device creation failed on this system." : "D3D12 was not probed.",
            snapshot.GraphicsApis.D3D12Detail));

        checks.Add(new("testbed", "Graphics testbed binary",
            !testbedPresent ? StatusIndicator.Missing : testbedVerifiedThisSession ? StatusIndicator.Ready : StatusIndicator.Experimental,
            !testbedPresent ? "Testbed is not built. Run scripts/build.ps1." : testbedVerifiedThisSession ? "Testbed passed its latest check in this session." : "Testbed binary exists; self-test not verified in this session.",
            CapabilityEvaluator.TestbedRelativePath));

        checks.Add(new("target", "Authorized target",
            target.Status,
            target.Message,
            target.Details.FirstOrDefault() ?? "(read-only metadata scope)"));

        checks.Add(new("compat.launch", "Game launch",
            StatusIndicator.Unsupported,
            "Launching or injecting into an external game is not implemented.",
            "No DRM, anti-cheat, authentication, or platform protection bypass exists in this project."));

        checks.Add(new("compat.upscaling", "Upscaling and frame generation",
            StatusIndicator.Unsupported,
            "No vendor upscaling or frame-generation API is integrated. Generated frames are never labelled native.",
            "FrameGenerationPolicy: off only; 2x/3x/4x are not exposed."));

        var overall = checks.Any(c => c.Status == StatusIndicator.Unsupported && c.Id is "compat.launch") &&
                      configErrors.Count == 0 && target.Status is StatusIndicator.Ready or StatusIndicator.Experimental or StatusIndicator.Missing
            ? (target.Status == StatusIndicator.Missing ? StatusIndicator.Experimental : StatusIndicator.Experimental)
            : configErrors.Count > 0 ? StatusIndicator.NeedsAttention : StatusIndicator.Experimental;

        var headline = target.Status is StatusIndicator.Ready or StatusIndicator.Experimental
            ? "Research environment ready; game launch is unsupported"
            : target.Status == StatusIndicator.Missing
                ? "Research environment ready; no target selected"
                : "Research environment needs attention";

        var detail = "Implemented: settings, diagnostics, hardware probing, local benchmark analysis, isolated D3D12 testbed, offline verification. " +
                     "Unsupported: external game launch, DRM/anti-cheat interaction, vendor upscaling, frame generation, plugin execution, online updates.";
        return new(overall, headline, detail, checks);
    }
}

public sealed record NavPage(string Id, string Title, string Description, int? ShortcutNumber);

public static class NavigationModel
{
    public static readonly IReadOnlyList<NavPage> Pages =
    [
        new("overview", "Overview", "Status, capabilities, and quick actions.", 1),
        new("target", "Target", "Choose and validate an authorized folder (read-only metadata only).", 2),
        new("graphics", "Graphics", "Backend preferences and truthful capability gates.", 3),
        new("compatibility", "Compatibility", "Checks with evidence and explicit unsupported items.", 4),
        new("diagnostics", "Diagnostics", "Sanitized system report with field exclusions.", 5),
        new("benchmarks", "Benchmarks", "Run, import, compare, and export local benchmark records.", 6),
        new("logs", "Logs", "Bounded structured log viewer.", 7),
        new("plugins", "Plugins", "Manifest validation only; plugin code is never loaded.", 8),
        new("updates", "Updates", "Offline manifest verification and artifact staging.", 9),
        new("settings", "Settings", "Preferences, backups, and reset-to-default.", 0),
    ];

    public static int IndexOf(string? id) =>
        Pages.Select((p, i) => (p, i)).FirstOrDefault(x => string.Equals(x.p.Id, id, StringComparison.OrdinalIgnoreCase), (null!, -1)).Item2;
}

/// <summary>Keyboard-navigation state machine kept UI-independent so it can be unit tested.</summary>
public sealed class NavigationState
{
    private readonly IReadOnlyList<NavPage> _pages;

    public NavigationState(IReadOnlyList<NavPage> pages, int initialIndex = 0)
    {
        if (pages.Count == 0) throw new ArgumentException("At least one page is required.", nameof(pages));
        _pages = pages;
        CurrentIndex = Math.Clamp(initialIndex, 0, pages.Count - 1);
    }

    public int CurrentIndex { get; private set; }
    public NavPage CurrentPage => _pages[CurrentIndex];

    public bool Select(string id)
    {
        for (var i = 0; i < _pages.Count; i++)
        {
            if (string.Equals(_pages[i].Id, id, StringComparison.OrdinalIgnoreCase))
            {
                CurrentIndex = i;
                return true;
            }
        }
        return false;
    }

    public void MoveNext() => CurrentIndex = (CurrentIndex + 1) % _pages.Count;
    public void MovePrevious() => CurrentIndex = (CurrentIndex - 1 + _pages.Count) % _pages.Count;

    public bool ActivateShortcut(int number)
    {
        for (var i = 0; i < _pages.Count; i++)
        {
            if (_pages[i].ShortcutNumber == number)
            {
                CurrentIndex = i;
                return true;
            }
        }
        return false;
    }
}
