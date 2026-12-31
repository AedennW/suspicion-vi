using System.Text.Json;

namespace Suspicion.Launcher;

public sealed record SeedResult(bool Seeded, string Source, string Detail);

/// <summary>
/// One-time copy of already-translated shaders/pipelines from the user's existing Suspect cache into our own
/// cache folder. Our store stays independent afterwards; the source store is only read.
/// </summary>
public static class CacheSeeder
{
    public const string MarkerFileName = ".Suspicion-seeded.json";

    public static string? DefaultSourceDir()
    {
        var env = Environment.GetEnvironmentVariable("SUSPICION_SEED_CACHE_FROM");
        if (!string.IsNullOrWhiteSpace(env))
            return env;

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(local))
            return null;
        var candidate = Path.Combine(local, "Suspect", "suspect-cache-2");
        return Directory.Exists(candidate) ? candidate : null;
    }

    public static bool IsCacheEmpty(string cacheDir)
    {
        if (!Directory.Exists(cacheDir))
            return true;
        using var e = Directory.EnumerateFileSystemEntries(cacheDir).GetEnumerator();
        return !e.MoveNext();
    }

    public static bool IsSeeded(string cacheDir) => File.Exists(Path.Combine(cacheDir, MarkerFileName));

    public static SeedResult SeedIfNeeded(LauncherPaths paths, bool enabled, Action<string>? progress = null)
    {
        if (!enabled)
            return new SeedResult(false, string.Empty, "Cache seeding disabled; the engine will build its own cache.");

        var source = DefaultSourceDir();
        if (string.IsNullOrWhiteSpace(source) || !Directory.Exists(source))
            return new SeedResult(false, string.Empty, "No existing reference cache to seed from; the engine will build its own cache.");

        if (!IsCacheEmpty(paths.CacheDir) || IsSeeded(paths.CacheDir))
            return new SeedResult(false, source, "Our cache already has data; seeding skipped.");

        return Seed(paths.CacheDir, source, progress);
    }

    public static SeedResult Seed(string cacheDir, string sourceDir, Action<string>? progress = null)
    {
        Directory.CreateDirectory(cacheDir);
        var files = Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith(".lock", StringComparison.OrdinalIgnoreCase))
            .ToList();
        long totalBytes = 0;
        foreach (var file in files)
            totalBytes += new FileInfo(file).Length;

        long copiedBytes = 0;
        var copiedFiles = 0;
        var failed = new List<string>();
        foreach (var file in files)
        {
            var rel = Path.GetRelativePath(sourceDir, file);
            var dest = Path.Combine(cacheDir, rel);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(file, dest, overwrite: true);
                copiedBytes += new FileInfo(file).Length;
                copiedFiles++;
                if (copiedFiles % 4 == 0 || copiedBytes >= totalBytes)
                {
                    var pct = totalBytes == 0 ? 100 : (int)Math.Min(100, copiedBytes * 100 / totalBytes);
                    progress?.Invoke($"Seeding shader cache from reference store: {pct}% ({copiedBytes / (1024 * 1024)} / {totalBytes / (1024 * 1024)} MB)");
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failed.Add($"{rel}: {ex.Message}");
            }
        }

        var marker = new
        {
            source = sourceDir,
            seededUtc = DateTimeOffset.UtcNow.ToString("O"),
            files = copiedFiles,
            bytes = copiedBytes,
            failed = failed.Count,
        };
        File.WriteAllText(Path.Combine(cacheDir, MarkerFileName), JsonSerializer.Serialize(marker, new JsonSerializerOptions { WriteIndented = true }));
        var detail = $"Seeded {copiedFiles} files ({copiedBytes / (1024 * 1024)} MB) from {sourceDir}" +
                     (failed.Count > 0 ? $"; {failed.Count} file(s) skipped" : string.Empty) + ".";
        progress?.Invoke(detail);
        return new SeedResult(copiedFiles > 0, sourceDir, detail);
    }
}
