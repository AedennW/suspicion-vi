using System.Text.Json;
using System.Text.Json.Serialization;

namespace CompatLab.Core.Models;

/// <summary>
/// Versioned user configuration. Unknown JSON properties are preserved via extension data so a
/// newer build's settings are not destroyed by an older application version.
/// </summary>
public sealed partial class AppSettings
{
    public const int CurrentSchemaVersion = 2;

    [JsonIgnore]
    internal HashSet<string> ExplicitFields { get; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonIgnore]
    public IReadOnlyList<SettingsIssue> NormalizationIssues { get; set; } = [];

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public GeneralSettings General { get; set; } = new();
    public TargetSettings Target { get; set; } = new();
    public GraphicsSettings Graphics { get; set; } = new();
    public BenchmarkSettings Benchmark { get; set; } = new();
    public DiagnosticsSettings Diagnostics { get; set; } = new();
    public ExperimentalSettings Experimental { get; set; } = new();

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }

    public static AppSettings CreateDefault() => new();

    public AppSettings Clone()
    {
        var json = JsonSerializer.Serialize(this, SettingsJson.Options);
        var clone = JsonSerializer.Deserialize<AppSettings>(json, SettingsJson.Options) ?? CreateDefault();
        foreach (var field in ExplicitFields) clone.ExplicitFields.Add(field);
        return clone;
    }
}

public sealed class GeneralSettings
{
    public string StartPage { get; set; } = "overview";

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class TargetSettings
{
    /// <summary>User-chosen directory. Empty until the user explicitly selects a target.</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>Set only after the user confirms lawful authorization for read-only metadata inspection.</summary>
    public bool AuthorizationConfirmed { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class GraphicsSettings
{
    /// <summary>Only "d3d12-testbed" is a supported backend at this version.</summary>
    public string Backend { get; set; } = "d3d12-testbed";

    /// <summary>Null means automatic adapter selection (first hardware adapter).</summary>
    public int? AdapterIndex { get; set; }

    public bool VSync { get; set; } = true;

    /// <summary>0 disables the frame cap in the benchmark testbed.</summary>
    public int FrameCapFps { get; set; } = 0;

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class BenchmarkSettings
{
    public int WarmupSeconds { get; set; } = 2;
    public int DurationSeconds { get; set; } = 10;
    public int CapFrames { get; set; } = 3600;

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class DiagnosticsSettings
{
    public string MinimumLevel { get; set; } = "info";
    public int MaxLogBytes { get; set; } = 1_048_576;
    public int RetainedLogFiles { get; set; } = 5;

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class ExperimentalSettings
{
    /// <summary>Enables only isolated, self-contained experiments. Never unlocks unsupported graphics claims.</summary>
    public bool Enabled { get; set; }

    public string SelectedScene { get; set; } = "compat-scene-v1";

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public static class SettingsJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Converters = { new JsonStringEnumConverter() },
    };
}

public enum SettingsSeverity { Info, Warning, Error }

public sealed record SettingsIssue(string Path, SettingsSeverity Severity, string Message);

public enum SettingsLoadStatus
{
    Loaded,
    LoadedWithIssues,
    Migrated,
    RecoveredFromBackup,
    Failed,
}

public sealed record SettingsLoadResult(
    AppSettings Settings,
    SettingsLoadStatus Status,
    IReadOnlyList<SettingsIssue> Issues,
    string? BackupUsed,
    bool OriginalPreserved);

public sealed record SettingsSaveResult(bool Success, string? Error, string? BackupPath);

public enum SettingSource { Default, UserSelected, Detected, Unavailable }

public static class SettingsProvenance
{
    public static SettingSource SourceOf(AppSettings settings, string dottedPath)
    {
        var parts = dottedPath.Split('.');
        if (parts.Length != 2) return SettingSource.Default;
        var section = parts[0] switch
        {
            "general" => settings.General.ExtensionData,
            "target" => settings.Target.ExtensionData,
            "graphics" => settings.Graphics.ExtensionData,
            "benchmark" => settings.Benchmark.ExtensionData,
            "diagnostics" => settings.Diagnostics.ExtensionData,
            "experimental" => settings.Experimental.ExtensionData,
            _ => null,
        };
        _ = section; // Presence is tracked on the typed values through ExplicitFields below.
        return settings.ExplicitFields.Contains(dottedPath) ? SettingSource.UserSelected : SettingSource.Default;
    }
}
