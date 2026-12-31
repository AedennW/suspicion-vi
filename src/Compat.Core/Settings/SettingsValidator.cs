using CompatLab.Core.Models;

namespace CompatLab.Core.Settings;

public static class SettingsValidator
{
    public static readonly string[] KnownPages =
    [
        "overview", "target", "graphics", "compatibility", "diagnostics",
        "benchmarks", "logs", "plugins", "updates", "settings",
    ];

    public static readonly string[] SupportedBackends = ["d3d12-testbed"];
    public static readonly string[] SupportedLogLevels = ["debug", "info", "warn", "error"];
    public static readonly string[] SupportedScenes = ["compat-scene-v1"];

    /// <summary>Validates without mutating. Structural errors make a save unsafe; warnings are informational.</summary>
    public static IReadOnlyList<SettingsIssue> Validate(AppSettings settings)
    {
        var issues = new List<SettingsIssue>();

        if (settings.SchemaVersion < 1)
            issues.Add(new("schemaVersion", SettingsSeverity.Error, "Schema version must be at least 1."));
        else if (settings.SchemaVersion > AppSettings.CurrentSchemaVersion)
            issues.Add(new("schemaVersion", SettingsSeverity.Warning, $"Configuration schema {settings.SchemaVersion} is newer than this application ({AppSettings.CurrentSchemaVersion}). Unknown fields will be preserved."));
        else if (settings.SchemaVersion < AppSettings.CurrentSchemaVersion)
            issues.Add(new("schemaVersion", SettingsSeverity.Error, "Configuration requires migration before saving."));

        if (!KnownPages.Contains(settings.General.StartPage, StringComparer.OrdinalIgnoreCase))
            issues.Add(new("general.startPage", SettingsSeverity.Error, $"Unknown start page '{settings.General.StartPage}'."));

        var targetPath = settings.Target.Path ?? string.Empty;
        if (targetPath.Length > 1024)
            issues.Add(new("target.path", SettingsSeverity.Error, "Target path exceeds 1024 characters."));
        if (targetPath.Contains('\0'))
            issues.Add(new("target.path", SettingsSeverity.Error, "Target path contains a NUL character."));
        if (targetPath.Length > 0 && !Path.IsPathFullyQualified(targetPath))
            issues.Add(new("target.path", SettingsSeverity.Error, "Target path must be absolute or empty."));

        if (!SupportedBackends.Contains(settings.Graphics.Backend, StringComparer.Ordinal))
            issues.Add(new("graphics.backend", SettingsSeverity.Error, $"Unsupported graphics backend '{settings.Graphics.Backend}'."));
        if (settings.Graphics.AdapterIndex is < 0 or > 63)
            issues.Add(new("graphics.adapterIndex", SettingsSeverity.Error, "Adapter index must be between 0 and 63, or empty for automatic."));
        if (settings.Graphics.FrameCapFps != 0 && settings.Graphics.FrameCapFps is < 15 or > 1000)
            issues.Add(new("graphics.frameCapFps", SettingsSeverity.Error, "Frame cap must be 0 (off) or between 15 and 1000 FPS."));

        if (settings.Benchmark.WarmupSeconds is < 0 or > 30)
            issues.Add(new("benchmark.warmupSeconds", SettingsSeverity.Error, "Warm-up must be between 0 and 30 seconds."));
        if (settings.Benchmark.DurationSeconds is < 1 or > 120)
            issues.Add(new("benchmark.durationSeconds", SettingsSeverity.Error, "Duration must be between 1 and 120 seconds."));
        if (settings.Benchmark.CapFrames is < 30 or > 216_000)
            issues.Add(new("benchmark.capFrames", SettingsSeverity.Error, "Frame cap must be between 30 and 216000 frames."));

        if (!SupportedLogLevels.Contains(settings.Diagnostics.MinimumLevel, StringComparer.OrdinalIgnoreCase))
            issues.Add(new("diagnostics.minimumLevel", SettingsSeverity.Error, $"Unknown log level '{settings.Diagnostics.MinimumLevel}'."));
        if (settings.Diagnostics.MaxLogBytes is < 4096 or > 67_108_864)
            issues.Add(new("diagnostics.maxLogBytes", SettingsSeverity.Error, "Max log size must be between 4 KiB and 64 MiB."));
        if (settings.Diagnostics.RetainedLogFiles is < 1 or > 50)
            issues.Add(new("diagnostics.retainedLogFiles", SettingsSeverity.Error, "Retained log count must be between 1 and 50."));

        if (!SupportedScenes.Contains(settings.Experimental.SelectedScene, StringComparer.Ordinal))
            issues.Add(new("experimental.selectedScene", SettingsSeverity.Error, $"Unknown experimental scene '{settings.Experimental.SelectedScene}'."));

        return issues;
    }

    public static bool HasErrors(IReadOnlyList<SettingsIssue> issues) =>
        issues.Any(i => i.Severity == SettingsSeverity.Error);

    /// <summary>Repairs warning-level and out-of-range values to documented defaults, reporting each change.</summary>
    public static AppSettings Normalize(AppSettings settings)
    {
        var normalized = settings.Clone();
        var defaults = AppSettings.CreateDefault();
        var repairs = new List<SettingsIssue>();

        string FixString(string path, string value, string fallback, Func<string, bool> valid)
        {
            if (valid(value)) return value;
            repairs.Add(new(path, SettingsSeverity.Warning, $"Invalid value '{value}' replaced with default '{fallback}'."));
            return fallback;
        }

        normalized.General.StartPage = FixString("general.startPage", normalized.General.StartPage, defaults.General.StartPage,
            v => KnownPages.Contains(v, StringComparer.OrdinalIgnoreCase)).ToLowerInvariant();
        normalized.Graphics.Backend = FixString("graphics.backend", normalized.Graphics.Backend, defaults.Graphics.Backend,
            v => SupportedBackends.Contains(v, StringComparer.Ordinal));
        normalized.Diagnostics.MinimumLevel = FixString("diagnostics.minimumLevel", normalized.Diagnostics.MinimumLevel, defaults.Diagnostics.MinimumLevel,
            v => SupportedLogLevels.Contains(v, StringComparer.OrdinalIgnoreCase)).ToLowerInvariant();
        normalized.Experimental.SelectedScene = FixString("experimental.selectedScene", normalized.Experimental.SelectedScene, defaults.Experimental.SelectedScene,
            v => SupportedScenes.Contains(v, StringComparer.Ordinal));

        var targetPath = normalized.Target.Path ?? string.Empty;
        if (targetPath.Length > 1024 || targetPath.Contains('\0') || (targetPath.Length > 0 && !Path.IsPathFullyQualified(targetPath)))
        {
            repairs.Add(new("target.path", SettingsSeverity.Warning, "Stored target path was invalid and has been cleared."));
            normalized.Target.Path = string.Empty;
            normalized.Target.AuthorizationConfirmed = false;
        }

        if (normalized.Graphics.AdapterIndex is < 0 or > 63)
        {
            repairs.Add(new("graphics.adapterIndex", SettingsSeverity.Warning, "Adapter index out of range; automatic selection restored."));
            normalized.Graphics.AdapterIndex = null;
        }
        if (normalized.Graphics.FrameCapFps != 0 && normalized.Graphics.FrameCapFps is < 15 or > 1000)
        {
            repairs.Add(new("graphics.frameCapFps", SettingsSeverity.Warning, "Frame cap out of range; set to 0 (off)."));
            normalized.Graphics.FrameCapFps = 0;
        }
        if (normalized.Benchmark.WarmupSeconds is < 0 or > 30)
        {
            repairs.Add(new("benchmark.warmupSeconds", SettingsSeverity.Warning, "Warm-up out of range; reset to default."));
            normalized.Benchmark.WarmupSeconds = defaults.Benchmark.WarmupSeconds;
        }
        if (normalized.Benchmark.DurationSeconds is < 1 or > 120)
        {
            repairs.Add(new("benchmark.durationSeconds", SettingsSeverity.Warning, "Duration out of range; reset to default."));
            normalized.Benchmark.DurationSeconds = defaults.Benchmark.DurationSeconds;
        }
        if (normalized.Benchmark.CapFrames is < 30 or > 216_000)
        {
            repairs.Add(new("benchmark.capFrames", SettingsSeverity.Warning, "Benchmark frame cap out of range; reset to default."));
            normalized.Benchmark.CapFrames = defaults.Benchmark.CapFrames;
        }
        if (normalized.Diagnostics.MaxLogBytes is < 4096 or > 67_108_864)
        {
            repairs.Add(new("diagnostics.maxLogBytes", SettingsSeverity.Warning, "Max log size out of range; reset to default."));
            normalized.Diagnostics.MaxLogBytes = defaults.Diagnostics.MaxLogBytes;
        }
        if (normalized.Diagnostics.RetainedLogFiles is < 1 or > 50)
        {
            repairs.Add(new("diagnostics.retainedLogFiles", SettingsSeverity.Warning, "Retained log count out of range; reset to default."));
            normalized.Diagnostics.RetainedLogFiles = defaults.Diagnostics.RetainedLogFiles;
        }

        normalized.NormalizationIssues = repairs;
        return normalized;
    }
}


