using System.Globalization;
using CompatLab.Core.Targets;
using CompatLab.Core.Workspace;

namespace CompatLab.Platform;

/// <summary>
/// Reads only top-level directory entry metadata for an explicitly authorized target.
/// It never opens file contents, computes hashes, executes anything, or writes inside the target.
/// </summary>
public sealed class FileMetadataInspector : ITargetMetadataReader
{
    public const int HardEntryScanCap = 5000;

    public TargetMetadataInspection ReadMetadata(string authorizedTargetPath, int maxEntries = 100)
    {
        var full = Path.GetFullPath(authorizedTargetPath);
        if (!Directory.Exists(full))
            throw new DirectoryNotFoundException("Target folder no longer exists.");
        var cap = Math.Clamp(maxEntries, 1, TargetMetadataPolicy.HardMaxEntries);

        var entries = new List<TargetMetadataEntry>();
        var total = 0;
        var truncatedScan = false;

        foreach (var path in Directory.EnumerateFileSystemEntries(full))
        {
            if (total >= HardEntryScanCap)
            {
                truncatedScan = true;
                break;
            }
            total++;
            if (entries.Count >= cap)
                continue;

            try
            {
                var attrs = File.GetAttributes(path);
                var isDir = (attrs & FileAttributes.Directory) != 0;
                long? size = null;
                DateTimeOffset? modified = null;
                if (isDir)
                {
                    modified = new DateTimeOffset(Directory.GetLastWriteTimeUtc(path), TimeSpan.Zero);
                }
                else
                {
                    var info = new FileInfo(path);
                    size = info.Length;
                    modified = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero);
                }
                entries.Add(new TargetMetadataEntry(Path.GetFileName(path), isDir, size, modified, attrs.ToString()));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                entries.Add(new TargetMetadataEntry(Path.GetFileName(path), false, null, null, "Unreadable: " + ex.GetType().Name));
            }
        }

        entries.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        var sanitized = CompatLab.Core.Targets.TargetValidator.SanitizeDisplayPath(full);
        return new TargetMetadataInspection(
            DateTimeOffset.UtcNow,
            sanitized,
            total,
            entries.Count,
            total > entries.Count || truncatedScan,
            entries,
            TargetMetadataPolicy.Disclaimer);
    }
}

public static class TestbedLocator
{
    public static string RelativePath => Path.Combine("artifacts", "bin", "Compat.GraphicsTestbed.exe");

    public static string ResolvePath(string workspaceRoot) => Path.Combine(workspaceRoot, "artifacts", "bin", "Compat.GraphicsTestbed.exe");

    public static bool Exists(string workspaceRoot) => File.Exists(ResolvePath(workspaceRoot));
}
