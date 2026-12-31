namespace CompatLab.Core.Models;

/// <summary>Honest feature status vocabulary used across UI, CLI, reports, and docs.</summary>
public enum FeatureStatus
{
    Implemented,
    Experimental,
    Unsupported,
    Planned,
    Unknown,
}

public enum StatusIndicator
{
    Ready,
    Missing,
    Unsupported,
    Experimental,
    NeedsAttention,
    Unknown,
}

public enum DataSourceKind
{
    Detected,
    UserSelected,
    Default,
    Unavailable,
}

public static class StatusLabels
{
    public static string ToDisplay(FeatureStatus status) => status switch
    {
        FeatureStatus.Implemented => "Implemented",
        FeatureStatus.Experimental => "Experimental",
        FeatureStatus.Unsupported => "Unsupported",
        FeatureStatus.Planned => "Planned",
        FeatureStatus.Unknown => "Unknown",
        _ => "Unknown",
    };

    public static string ToDisplay(StatusIndicator status) => status switch
    {
        StatusIndicator.Ready => "Ready",
        StatusIndicator.Missing => "Missing",
        StatusIndicator.Unsupported => "Unsupported",
        StatusIndicator.Experimental => "Experimental",
        StatusIndicator.NeedsAttention => "Needs attention",
        StatusIndicator.Unknown => "Unknown",
        _ => "Unknown",
    };
}

/// <summary>A capability or check result carrying evidence instead of a bare boolean.</summary>
public sealed record CapabilityResult(
    string Id,
    string Title,
    FeatureStatus Status,
    string Summary,
    string Evidence,
    string? Requirement = null);

public sealed record StatusMessage(
    string Code,
    string UserText,
    string? TechnicalDetail = null,
    string? Recovery = null,
    string? Component = null);
