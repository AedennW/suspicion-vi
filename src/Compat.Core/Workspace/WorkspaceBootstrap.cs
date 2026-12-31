using System.Security;
using CompatLab.Core.Models;

namespace CompatLab.Core.Workspace;

public sealed record BootstrapResult(
    bool Success,
    string WorkspaceRoot,
    IReadOnlyList<string> DirectoriesEnsured,
    string? Error);

/// <summary>Validates the workspace root and creates the standard project-local directory tree.</summary>
public static class WorkspaceBootstrap
{
    public static BootstrapResult Ensure(WorkspacePaths paths, IPathGuard? guard = null)
    {
        var guardInstance = guard ?? new PathGuard(paths.Root);
        try
        {
            var rootCheck = guardInstance.ValidateUnderRoot(paths.Root);
            if (!rootCheck.IsValid)
                return new BootstrapResult(false, paths.Root, [], rootCheck.Message);

            var forbidden = new[]
            {
                Environment.SystemDirectory,
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            };
            foreach (var dir in forbidden.Where(d => !string.IsNullOrWhiteSpace(d)))
            {
                if (paths.Root.Equals(Path.GetFullPath(dir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    return new BootstrapResult(false, paths.Root, [], "Refusing to use a system directory as the project workspace.");
            }

            System.IO.Directory.CreateDirectory(paths.Root);
            var marker = Path.Combine(paths.Root, WorkspacePaths.MarkerFileName);
            if (!File.Exists(marker))
            {
                File.WriteAllText(marker, "CompatLab project workspace marker. All generated state stays under this directory.\n");
            }

            foreach (var dir in paths.StandardDirectories)
            {
                var check = guardInstance.ValidateUnderRoot(dir);
                if (!check.IsValid)
                    return new BootstrapResult(false, paths.Root, [], check.Message);
                System.IO.Directory.CreateDirectory(dir);
            }

            // Write/delete probe in temp only, proving the workspace is actually writable.
            var probe = Path.Combine(paths.TempDir, $".write-probe-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "probe");
            File.Delete(probe);

            return new BootstrapResult(true, paths.Root, paths.StandardDirectories, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or InvalidOperationException)
        {
            return new BootstrapResult(false, paths.Root, [], ex.Message);
        }
    }
}

/// <summary>Project-local scratch directories created per operation and removed by the same owner.</summary>
public sealed class TempWorkspace : IDisposable
{
    private readonly IPathGuard _guard;

    public TempWorkspace(WorkspacePaths paths, IPathGuard guard, string purpose)
    {
        _guard = guard;
        var safePurpose = new string(purpose.Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray());
        if (safePurpose.Length == 0) safePurpose = "run";
        Directory.CreateDirectory(paths.TempDir);
        var folderName = $"{safePurpose[..Math.Min(safePurpose.Length, 32)]}-{DateTime.UtcNow:yyyyMMddTHHmmssfff}-{Guid.NewGuid():N}";
        var dir = Path.Combine(paths.TempDir, folderName);
        var validation = guard.ValidateUnderRoot(dir);
        if (!validation.IsValid)
            throw new InvalidOperationException(validation.Message);
        Directory.CreateDirectory(dir);
        DirectoryPath = dir;
    }

    public string DirectoryPath { get; }

    public string CreateFile(string fileName)
    {
        var candidate = Path.Combine(DirectoryPath, fileName);
        var validation = _guard.ValidateUnderRoot(candidate, allowRoot: false);
        if (!validation.IsValid)
            throw new InvalidOperationException(validation.Message);
        var full = Path.GetFullPath(candidate);
        var dirWithSep = DirectoryPath.EndsWith(Path.DirectorySeparatorChar) ? DirectoryPath : DirectoryPath + Path.DirectorySeparatorChar;
        if (!full.StartsWith(dirWithSep, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("File must stay inside the temporary workspace directory.");
        return full;
    }

    public void Dispose()
    {
        try
        {
            if (!Directory.Exists(DirectoryPath))
                return;
            if (!_guard.ValidateUnderRoot(DirectoryPath, allowRoot: false).IsValid)
                return;
            foreach (var file in Directory.EnumerateFiles(DirectoryPath, "*", SearchOption.AllDirectories))
            {
                var attrs = File.GetAttributes(file);
                if ((attrs & FileAttributes.ReparsePoint) != 0)
                    continue;
                File.SetAttributes(file, FileAttributes.Normal);
            }
            Directory.Delete(DirectoryPath, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort cleanup of our own scratch directory; never escalate to broader deletion.
        }
    }
}

/// <summary>Cleans only stale scratch directories that match our naming prefix and age threshold.</summary>
public static class TempJanitor
{
    public static int CleanupStale(WorkspacePaths paths, IPathGuard guard, TimeSpan minimumAge, DateTimeOffset now)
    {
        if (!Directory.Exists(paths.TempDir)) return 0;
        var removed = 0;
        foreach (var dir in Directory.EnumerateDirectories(paths.TempDir))
        {
            var info = new DirectoryInfo(dir);
            if (now - info.LastWriteTimeUtc < minimumAge) continue;
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            if (!guard.ValidateUnderRoot(dir, allowRoot: false).IsValid) continue;
            try
            {
                Directory.Delete(dir, recursive: true);
                removed++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Leave it for the next pass.
            }
        }
        return removed;
    }
}
