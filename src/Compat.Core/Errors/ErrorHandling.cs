using CompatLab.Core.Benchmarks;
using CompatLab.Core.Models;
using CompatLab.Core.Targets;

namespace CompatLab.Core.Errors;

public static class ErrorCodes
{
    public const string ConfigInvalid = "CFG-001";
    public const string ConfigSaveFailed = "CFG-002";
    public const string ConfigRestoreFailed = "CFG-003";
    public const string TargetMissing = "TGT-001";
    public const string TargetUnauthorized = "TGT-002";
    public const string TargetUnsupported = "TGT-003";
    public const string TargetInspectFailed = "TGT-004";
    public const string BenchmarkInvalid = "BEN-001";
    public const string BenchmarkMissing = "BEN-002";
    public const string GraphicsTestbedMissing = "GFX-001";
    public const string GraphicsDeviceLost = "GFX-002";
    public const string ReportExportFailed = "REP-001";
    public const string PluginInvalid = "PLG-001";
    public const string UpdateInvalid = "UPD-001";
    public const string UpdateHashMismatch = "UPD-002";
    public const string UnexpectedFailure = "APP-001";
}

public sealed record UserFacingError(string Code, string Title, string Message, string Recovery, string? TechnicalDetail = null);

/// <summary>Translates technical failures into plain language with a concrete recovery step.</summary>
public static class ErrorMapper
{
    public static UserFacingError FromSettingsLoad(SettingsLoadSnapshot snapshot) => snapshot.Status switch
    {
        "Failed" => new(ErrorCodes.ConfigInvalid, "Configuration could not be loaded",
            "Your settings file is invalid, so defaults are shown in memory and the original file was left untouched.",
            "Restore a valid backup from Settings, or fix the file and restart. Saving now will create a new valid configuration.",
            snapshot.Detail),
        "RecoveredFromBackup" => new(ErrorCodes.ConfigInvalid, "Configuration recovered from backup",
            "The live settings file was invalid. The newest valid backup was loaded in memory.",
            "Review Settings and save to replace the invalid file. The original file was preserved until you save.",
            snapshot.Detail),
        _ => new("CFG-000", "Configuration loaded", "Configuration loaded normally.", string.Empty),
    };

    public static UserFacingError FromTargetValidation(TargetValidationResult validation) => validation.Status switch
    {
        StatusIndicator.Missing => new(ErrorCodes.TargetMissing, "Target not found", validation.Message,
            "Choose an existing folder you are authorized to inspect, or leave the target empty."),
        StatusIndicator.NeedsAttention => new(ErrorCodes.TargetUnauthorized, "Target needs attention", validation.Message,
            "Confirm authorization, select the real folder instead of a shortcut, and try again."),
        StatusIndicator.Unsupported => new(ErrorCodes.TargetUnsupported, "Target not supported", validation.Message,
            "Select a specific folder, not a drive or system directory."),
        _ => new("TGT-000", "Target accepted", validation.Message, string.Empty),
    };

    public static UserFacingError FromBenchmarkImport(BenchmarkImportResult result)
    {
        var first = result.Errors.FirstOrDefault() ?? "The benchmark record could not be imported.";
        return new(ErrorCodes.BenchmarkInvalid, "Benchmark not accepted", first,
            "Check that the file was produced by the CompatLab testbed and is complete. The source file was not modified.", first);
    }

    public static UserFacingError Unexpected(string operation, Exception ex) => new(
        ErrorCodes.UnexpectedFailure, "Something went wrong",
        $"{operation} could not be completed. The operation stopped and no automatic retry was attempted.",
        "Review the Logs page for the recorded error, then retry manually if appropriate.",
        ex.GetType().Name + ": " + ex.Message);
}

public sealed record SettingsLoadSnapshot(string Status, string? Detail);
