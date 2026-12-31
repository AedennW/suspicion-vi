namespace CompatLab.Core.Workspace;

/// <summary>All writable project state lives beneath one workspace root.</summary>
public sealed class WorkspacePaths
{
    public const string MarkerFileName = ".compatlab-workspace";
    public const string RootEnvironmentVariable = "COMPATLAB_WORKSPACE_ROOT";

    private WorkspacePaths(string root)
    {
        Root = root;
    }

    public string Root { get; }
    public string ConfigDir => Path.Combine(Root, "config");
    public string LogsDir => Path.Combine(Root, "logs");
    public string BackupsDir => Path.Combine(Root, "backups");
    public string CacheDir => Path.Combine(Root, "cache");
    public string TempDir => Path.Combine(Root, "temp");
    public string ReportsDir => Path.Combine(Root, "reports");
    public string BenchmarksDir => Path.Combine(Root, "benchmarks");
    public string PluginsDir => Path.Combine(Root, "plugins");
    public string ArtifactsDir => Path.Combine(Root, "artifacts");
    public string SettingsFile => Path.Combine(ConfigDir, "settings.json");

    public static WorkspacePaths FromRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root))
            throw new ArgumentException("Workspace root is required.", nameof(root));
        var full = Path.GetFullPath(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (full.Length == 0 || full == Path.GetPathRoot(full))
            throw new InvalidOperationException("Workspace root cannot be a drive root.");
        return new WorkspacePaths(full);
    }

    /// <summary>
    /// Resolution order: explicit override, COMPATLAB_WORKSPACE_ROOT, nearest ancestor containing the marker file.
    /// Falls back to the application base directory, which is still a project-local directory.
    /// </summary>
    public static WorkspacePaths Discover(string? explicitRoot = null, string? startDirectory = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitRoot))
            return FromRoot(explicitRoot);

        var env = Environment.GetEnvironmentVariable(RootEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(env))
            return FromRoot(env);

        var dir = new DirectoryInfo(startDirectory ?? AppContext.BaseDirectory);
        for (var i = 0; i < 10 && dir is not null; i++, dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, MarkerFileName)))
                return FromRoot(dir.FullName);
        }

        return FromRoot(AppContext.BaseDirectory);
    }

    public IReadOnlyList<string> StandardDirectories =>
    [
        ConfigDir, LogsDir, BackupsDir, CacheDir, TempDir, ReportsDir,
        BenchmarksDir, PluginsDir, ArtifactsDir,
    ];

    public string ToWorkspaceRelative(string fullPath)
    {
        var normalized = Path.GetFullPath(fullPath);
        var relative = Path.GetRelativePath(Root, normalized);
        return relative == "." ? string.Empty : relative;
    }
}

public enum PathIssue
{
    None,
    Empty,
    OutsideWorkspace,
    InvalidCharacters,
    Traversal,
    ReparsePoint,
    AbsoluteNotAllowed,
}

public sealed record PathValidationResult(bool IsValid, PathIssue Issue, string? Message)
{
    public static PathValidationResult Ok() => new(true, PathIssue.None, null);
    public static PathValidationResult Fail(PathIssue issue, string message) => new(false, issue, message);
}

public interface IPathGuard
{
    PathValidationResult ValidateUnderRoot(string? candidate, bool allowRoot = true);
    string CombineRelative(string relativePath);
    string RedactPath(string? path);
}

/// <summary>
/// Confines writable paths to the workspace and refuses traversal, alternate data streams,
/// and reparse-point escapes. This guard is for writes; read-only inspection of an explicitly
/// authorized target directory is handled separately.
/// </summary>
public sealed class PathGuard : IPathGuard
{
    private static readonly char[] InvalidNameChars = ['<', '>', ':', '"', '|', '?', '*'];

    public PathGuard(string root)
    {
        if (string.IsNullOrWhiteSpace(root))
            throw new ArgumentException("Root is required.", nameof(root));
        var full = Path.GetFullPath(root);
        Root = full.Length > 3 ? full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : full;
    }

    public string Root { get; }

    public string CombineRelative(string relativePath)
    {
        if (relativePath is null)
            throw new ArgumentNullException(nameof(relativePath));
        if (Path.IsPathRooted(relativePath))
            throw new InvalidOperationException("Relative workspace path expected.");
        var segments = relativePath.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        foreach (var segment in segments)
        {
            if (segment == "." || segment == ".." || segment.IndexOfAny(InvalidNameChars) >= 0)
                throw new InvalidOperationException($"Unsafe relative path segment: '{segment}'.");
        }
        var combined = Path.GetFullPath(Path.Combine([Root, .. segments]));
        var result = ValidateUnderRoot(combined);
        if (!result.IsValid)
            throw new InvalidOperationException(result.Message ?? "Path is outside the workspace.");
        return combined;
    }

    public PathValidationResult ValidateUnderRoot(string? candidate, bool allowRoot = true)
    {
        if (string.IsNullOrWhiteSpace(candidate))
            return PathValidationResult.Fail(PathIssue.Empty, "Path is empty.");
        if (candidate.Contains('\0'))
            return PathValidationResult.Fail(PathIssue.InvalidCharacters, "Path contains a NUL character.");
        if (!Path.IsPathFullyQualified(candidate))
            return PathValidationResult.Fail(PathIssue.AbsoluteNotAllowed, "An absolute workspace path is required.");

        string full;
        try
        {
            full = Path.GetFullPath(candidate);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return PathValidationResult.Fail(PathIssue.InvalidCharacters, "Path is not valid.");
        }

        var trimmed = full.Length > 3 ? full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : full;
        var rootWithSep = Root.EndsWith(Path.DirectorySeparatorChar) ? Root : Root + Path.DirectorySeparatorChar;
        var inside = string.Equals(trimmed, Root, StringComparison.OrdinalIgnoreCase) ||
                     trimmed.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase);
        if (!inside)
            return PathValidationResult.Fail(PathIssue.OutsideWorkspace, "Path resolves outside the project workspace.");
        if (!allowRoot && string.Equals(trimmed, Root, StringComparison.OrdinalIgnoreCase))
            return PathValidationResult.Fail(PathIssue.OutsideWorkspace, "A path inside the workspace is required.");

        var relative = Path.GetRelativePath(Root, trimmed);
        if (relative != ".")
        {
            var segments = relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.None);
            var current = Root;
            foreach (var segment in segments)
            {
                if (segment is "." or ".." || segment.Length == 0)
                    return PathValidationResult.Fail(PathIssue.Traversal, "Path contains traversal or empty segments.");
                if (segment.IndexOfAny(InvalidNameChars) >= 0)
                    return PathValidationResult.Fail(PathIssue.InvalidCharacters, "Path contains invalid characters or an alternate data stream.");

                current = Path.Combine(current, segment);
                if (File.Exists(current) || Directory.Exists(current))
                {
                    FileAttributes attrs;
                    try { attrs = File.GetAttributes(current); }
                    catch (IOException) { continue; }
                    catch (UnauthorizedAccessException) { continue; }
                    if ((attrs & FileAttributes.ReparsePoint) != 0)
                        return PathValidationResult.Fail(PathIssue.ReparsePoint, "Path contains a reparse point or symlink inside the workspace.");
                }
            }
        }

        return PathValidationResult.Ok();
    }

    public string RedactPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return "(none)";
        var normalized = path;
        try
        {
            if (Path.IsPathFullyQualified(path))
            {
                normalized = Path.GetFullPath(path);
                var rootWithSep = Root.EndsWith(Path.DirectorySeparatorChar) ? Root : Root + Path.DirectorySeparatorChar;
                if (normalized.Equals(Root, StringComparison.OrdinalIgnoreCase))
                    return "<workspace>";
                if (normalized.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
                    return "<workspace>/" + Path.GetRelativePath(Root, normalized).Replace('\\', '/');
            }
        }
        catch (Exception)
        {
            // Fall through to value-level normalization for malformed paths.
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(home) && normalized.StartsWith(home, StringComparison.OrdinalIgnoreCase))
            return RedactProfileTail(normalized[home.Length..]);

        var profile = Environment.GetEnvironmentVariable("USERPROFILE");
        if (!string.IsNullOrEmpty(profile) && normalized.StartsWith(profile, StringComparison.OrdinalIgnoreCase))
            return RedactProfileTail(normalized[profile.Length..]);

        // Any other absolute drive path is reduced to drive + masked tail.
        if (normalized.Length >= 3 && char.IsLetter(normalized[0]) && normalized[1] == ':' && (normalized[2] == '\\' || normalized[2] == '/'))
            return "<external-path:" + char.ToUpperInvariant(normalized[0]) + ":/>";
        return normalized;
    }

    // Personal folders under the profile (Documents, Desktop, ...) are never shown; only the leaf name survives.
    private static string RedactProfileTail(string tail)
    {
        var remainder = tail.TrimStart('\\', '/');
        if (remainder.Length == 0)
            return "%USERPROFILE%";
        var parts = remainder.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length <= 1)
            return "%USERPROFILE%" + Path.DirectorySeparatorChar + remainder;
        return "%USERPROFILE%" + Path.DirectorySeparatorChar + "…" + Path.DirectorySeparatorChar + parts[^1];
    }
}
