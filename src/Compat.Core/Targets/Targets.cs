using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using CompatLab.Core.Logging;
using CompatLab.Core.Models;
using CompatLab.Core.Workspace;

namespace CompatLab.Core.Targets;

public sealed record TargetValidationResult(
    StatusIndicator Status,
    string Message,
    IReadOnlyList<string> Details,
    string SanitizedDisplayPath,
    bool SafeForReadOnlyMetadata)
{
    public bool IsSelectable => Status is StatusIndicator.Ready or StatusIndicator.Experimental;
}

/// <summary>Pure selection rules for an explicitly authorized target folder. Never writes to the target.</summary>
public static class TargetValidator
{
    public const string SelfTestMarker = ".compatlab-selftest-target";

    public static TargetValidationResult Validate(string? path, bool authorizationConfirmed)
    {
        if (string.IsNullOrWhiteSpace(path))
            return new(StatusIndicator.Missing, "No target folder selected.", ["Choose a folder you are authorized to inspect."], "(none)", false);
        if (path.Contains('\0'))
            return new(StatusIndicator.NeedsAttention, "Target path contains invalid characters.", [], "(invalid)", false);
        if (path.Length > 1024)
            return new(StatusIndicator.NeedsAttention, "Target path is too long.", [], "(too long)", false);
        if (!Path.IsPathFullyQualified(path))
            return new(StatusIndicator.NeedsAttention, "Target path must be an absolute folder path.", [], "(relative)", false);

        string full;
        try { full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return new(StatusIndicator.NeedsAttention, "Target path is not a valid Windows path.", [], "(invalid)", false);
        }

        var display = SanitizeDisplayPath(full);
        var root = Path.GetPathRoot(full)?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!string.IsNullOrEmpty(root) && string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
            return new(StatusIndicator.Unsupported, "A whole drive cannot be selected as a target.", ["Select the specific folder you are authorized to inspect, never an entire drive."], display, false);

        foreach (var forbidden in SystemDirectories())
        {
            if (string.Equals(full, forbidden, StringComparison.OrdinalIgnoreCase) ||
                full.StartsWith(forbidden + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return new(StatusIndicator.Unsupported, "System directories cannot be selected as a target.", ["Choose a game or test folder you are authorized to inspect."], display, false);
        }

        if (!Directory.Exists(full))
            return new(StatusIndicator.Missing, "Target folder is missing.", ["The selected folder does not exist or is not reachable."], display, false);

        try
        {
            var attrs = File.GetAttributes(full);
            if ((attrs & FileAttributes.ReparsePoint) != 0)
                return new(StatusIndicator.NeedsAttention, "Target folder is a link or reparse point.", ["Select the real folder path instead of a junction or symlink."], display, false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(StatusIndicator.NeedsAttention, "Target folder metadata could not be read.", ["Check permissions on the selected folder."], display, false);
        }

        if (!authorizationConfirmed)
            return new(StatusIndicator.NeedsAttention, "Authorization not confirmed.", ["Confirm you are authorized to inspect this folder read-only before continuing."], display, false);

        var isSelfTest = File.Exists(Path.Combine(full, SelfTestMarker));
        if (isSelfTest)
            return new(StatusIndicator.Ready, "Self-test target ready for read-only metadata inspection.", ["Project-created test target; launching is not applicable."], display, true);

        return new(StatusIndicator.Experimental,
            "Read-only metadata inspection is available. Launching or modifying files in this folder is unsupported.",
            ["This application never writes to, hashes, patches, or executes files in the selected target folder."],
            display, true);
    }

    private static IEnumerable<string> SystemDirectories()
    {
        var list = new List<string>();
        foreach (var folder in new[]
        {
            Environment.SpecialFolder.Windows, Environment.SpecialFolder.System,
            Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
        })
        {
            var p = Environment.GetFolderPath(folder);
            if (!string.IsNullOrWhiteSpace(p)) list.Add(Path.GetFullPath(p).TrimEnd(Path.DirectorySeparatorChar));
        }
        var sys = Environment.SystemDirectory;
        if (!string.IsNullOrWhiteSpace(sys)) list.Add(Path.GetFullPath(sys).TrimEnd(Path.DirectorySeparatorChar));
        return list.Distinct(StringComparer.OrdinalIgnoreCase);
    }

    public static string SanitizeDisplayPath(string fullPath)
    {
        // Show drive and final folder name only; intermediate personal directories are not displayed.
        try
        {
            var trimmed = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var name = Path.GetFileName(trimmed);
            var rootDrive = Path.GetPathRoot(trimmed) ?? string.Empty;
            if (string.IsNullOrEmpty(name)) return rootDrive;
            return $"{rootDrive}…\\{name}";
        }
        catch (Exception)
        {
            return "(path)";
        }
    }
}

public sealed record TargetMetadataEntry(
    string Name,
    bool IsDirectory,
    long? SizeBytes,
    DateTimeOffset? LastWriteUtc,
    string Attributes);

public sealed record TargetMetadataInspection(
    DateTimeOffset InspectedUtc,
    string SanitizedTarget,
    int TopLevelEntryCount,
    int ReturnedEntries,
    bool Truncated,
    IReadOnlyList<TargetMetadataEntry> Entries,
    string Disclaimer);

public interface ITargetMetadataReader
{
    TargetMetadataInspection ReadMetadata(string authorizedTargetPath, int maxEntries = 100);
}

/// <summary>Read-only top-level directory metadata. Never opens, hashes, executes, or writes within the target.</summary>
public static class TargetMetadataPolicy
{
    public const string Disclaimer = "Metadata does not establish ownership, authenticity, compatibility, or permission to use any file. Only names, sizes, timestamps, and attributes of the top level were read.";
    public const int DefaultMaxEntries = 100;
    public const int HardMaxEntries = 500;

    public static TargetMetadataInspection Empty(string sanitizedTarget) =>
        new(DateTimeOffset.UtcNow, sanitizedTarget, 0, 0, false, [], Disclaimer);
}

public sealed class TargetService
{
    private readonly ITargetMetadataReader _reader;
    private readonly WorkspacePaths _paths;
    private readonly IPathGuard _guard;
    private readonly ISystemClock _clock;
    private readonly IAppLogger _logger;

    public TargetService(ITargetMetadataReader reader, WorkspacePaths paths, IPathGuard guard, ISystemClock clock, IAppLogger? logger = null)
    {
        _reader = reader;
        _paths = paths;
        _guard = guard;
        _clock = clock;
        _logger = logger ?? NullLogger.Instance;
    }

    public TargetValidationResult Validate(string? path, bool authorizationConfirmed) =>
        TargetValidator.Validate(path, authorizationConfirmed);

    public (bool Success, TargetMetadataInspection? Inspection, string? StoredPath, string Message) InspectReadOnly(string? path, bool authorizationConfirmed)
    {
        var validation = TargetValidator.Validate(path, authorizationConfirmed);
        if (!validation.SafeForReadOnlyMetadata)
            return (false, null, null, validation.Message);

        try
        {
            var inspection = _reader.ReadMetadata(Path.GetFullPath(path!), TargetMetadataPolicy.DefaultMaxEntries);
            Directory.CreateDirectory(_paths.CacheDir);
            var fileName = $"target-metadata-{_clock.UtcNow:yyyyMMddTHHmmssfffZ}.json";
            var stored = Path.Combine(_paths.CacheDir, fileName);
            if (!_guard.ValidateUnderRoot(stored, allowRoot: false).IsValid)
                return (true, inspection, null, "Metadata inspected, but the cache path was rejected; nothing was stored.");
            var json = JsonSerializer.Serialize(inspection, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                Converters = { new JsonStringEnumConverter() },
            });
            File.WriteAllText(stored, json);
            _logger.Log(LogLevel.Info, "target", "metadata.inspected", new Dictionary<string, string?>
            {
                ["target"] = validation.SanitizedDisplayPath,
                ["entries"] = inspection.ReturnedEntries.ToString(),
                ["truncated"] = inspection.Truncated.ToString(),
            });
            return (true, inspection, stored,
                "Read-only metadata captured. It does not prove ownership, authenticity, compatibility, or permission to use files.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            _logger.Log(LogLevel.Warn, "target", "metadata.failed", new Dictionary<string, string?> { ["reason"] = ex.GetType().Name });
            return (false, null, null, "Metadata could not be inspected. The target was not modified; check folder access and try again.");
        }
    }
}
