using CompatLab.Core.Models;

namespace CompatLab.Core.Workspace;

public sealed record RepositoryAuditEntry(string Name, string Kind, long? SizeBytes, string? Note);

public sealed record RepositoryAuditResult(
    string Root,
    bool Exists,
    bool IsGitRepository,
    int TopLevelFileCount,
    int TopLevelDirectoryCount,
    IReadOnlyList<RepositoryAuditEntry> Entries,
    IReadOnlyList<string> Observations,
    DateTimeOffset AuditedUtc);

/// <summary>Non-destructive inventory of the project workspace before it is changed or packaged.</summary>
public static class RepositoryAuditor
{
    private static readonly HashSet<string> GeneratedDirs = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "obj", "artifacts", "logs", "backups", "cache", "temp", "reports",
    };

    public static RepositoryAuditResult Audit(string root, ISystemClock? clock = null)
    {
        var now = (clock ?? new SystemClock()).UtcNow;
        var full = Path.GetFullPath(root);
        if (!Directory.Exists(full))
            return new(full, false, false, 0, 0, [], ["Workspace does not exist; this is a fresh bootstrap."], now);

        var entries = new List<RepositoryAuditEntry>();
        var observations = new List<string>();
        var fileCount = 0;
        var dirCount = 0;
        foreach (var info in new DirectoryInfo(full).EnumerateFileSystemInfos().OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).Take(500))
        {
            var isDir = (info.Attributes & FileAttributes.Directory) != 0;
            var isLink = (info.Attributes & FileAttributes.ReparsePoint) != 0;
            if (isDir) dirCount++; else fileCount++;
            var kind = isDir ? "directory" : "file";
            if (isLink) kind += " (link)";
            string? note = null;
            if (isDir && GeneratedDirs.Contains(info.Name)) note = "generated output directory; excluded from source packaging";
            entries.Add(new RepositoryAuditEntry(info.Name, kind, isDir ? null : ((FileInfo)info).Length, note));
        }

        var isGit = Directory.Exists(Path.Combine(full, ".git"));
        if (isGit) observations.Add("Existing git repository detected; it was not reinitialized.");
        else observations.Add("No git repository at the workspace root.");
        if (File.Exists(Path.Combine(full, WorkspacePaths.MarkerFileName)))
            observations.Add("Workspace marker present; project state belongs to this workspace.");

        return new(full, true, isGit, fileCount, dirCount, entries, observations, now);
    }
}
