using System.Globalization;
using System.Text;
using System.Text.Json;
using CompatLab.Core.Workspace;

namespace CompatLab.Core.Logging;

// Field values are never carried out of the summarizer: only the identifying tokens stay.
public sealed record LogErrorSummary(
    DateTimeOffset Timestamp,
    string Component,
    string Event);

/// <summary>Bounded aggregate view of structured JSONL logs in a workspace logs directory.</summary>
public sealed class LogSummary
{
    public string Directory { get; set; } = string.Empty;
    public int FilesScanned { get; set; }
    public int FilesSkipped { get; set; }
    public int Limit { get; set; }
    public int Entries { get; set; }
    public int EntriesRead { get; set; }
    public int MalformedLines { get; set; }
    public bool Truncated { get; set; }
    public DateTimeOffset? FirstTimestamp { get; set; }
    public DateTimeOffset? LastTimestamp { get; set; }
    public IReadOnlyDictionary<string, int> Levels { get; set; } = new SortedDictionary<string, int>(StringComparer.Ordinal);
    public IReadOnlyDictionary<string, int> Components { get; set; } = new SortedDictionary<string, int>(StringComparer.Ordinal);
    public IReadOnlyDictionary<string, int> Events { get; set; } = new SortedDictionary<string, int>(StringComparer.Ordinal);
    public IReadOnlyList<LogErrorSummary> Errors { get; set; } = [];
    public bool ErrorsTruncated { get; set; }
}

public static class LogSummarizer
{
    public const int DefaultLimit = 5000;
    public const int MaxLimit = 50000;
    public const int MaxFiles = 64;
    public const long MaxBytesPerFile = 2 * 1024 * 1024;
    public const long MaxTotalBytes = 8 * 1024 * 1024;
    public const int MaxLineChars = 32768;
    public const int MaxErrors = 500;
    public const int MaxErrorFields = 32;

    private static readonly JsonSerializerOptions EntryOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static LogSummary Summarize(WorkspacePaths paths, int limit = DefaultLimit, Func<string, string>? pathRedactor = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return SummarizeDirectory(paths.LogsDir, limit, pathRedactor);
    }

    public static LogSummary SummarizeDirectory(string logsDirectory, int limit = DefaultLimit, Func<string, string>? pathRedactor = null)
    {
        var summary = new LogSummary
        {
            Directory = logsDirectory ?? string.Empty,
            Limit = Math.Clamp(limit <= 0 ? DefaultLimit : limit, 1, MaxLimit),
        };
        if (string.IsNullOrWhiteSpace(logsDirectory) || !Directory.Exists(logsDirectory))
            return summary;

        var scanned = 0;
        var skipped = 0;
        var candidates = new List<(string Path, DateTime Modified, string Base, int Index)>();
        try
        {
            foreach (var path in Directory.EnumerateFiles(logsDirectory, "*.jsonl", SearchOption.TopDirectoryOnly))
            {
                if (!string.Equals(Path.GetExtension(path), ".jsonl", StringComparison.OrdinalIgnoreCase)) continue;
                if (candidates.Count >= MaxFiles * 64)
                {
                    summary.Truncated = true;
                    break;
                }
                var key = RotationKey(Path.GetFileName(path));
                DateTime modified;
                try { modified = File.GetLastWriteTimeUtc(path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { modified = DateTime.MinValue; }
                candidates.Add((path, modified, key.Base, key.Index));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            summary.FilesSkipped = 1;
            return summary;
        }

        // Allocate the file and byte budget from the newest end so fresh logs are never starved by old history.
        candidates.Sort((a, b) =>
        {
            var byTime = b.Modified.CompareTo(a.Modified);
            if (byTime != 0) return byTime;
            var byBase = StringComparer.OrdinalIgnoreCase.Compare(a.Base, b.Base);
            if (byBase != 0) return byBase;
            var byIndex = a.Index.CompareTo(b.Index);
            if (byIndex != 0) return byIndex;
            return StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path);
        });

        long totalBytes = 0;
        var loaded = new List<(string Text, int Start)>();
        foreach (var candidate in candidates)
        {
            if (scanned + skipped >= MaxFiles)
            {
                skipped++;
                summary.Truncated = true;
                continue;
            }
            var budget = Math.Min(MaxBytesPerFile, MaxTotalBytes - totalBytes);
            if (budget <= 0)
            {
                skipped++;
                summary.Truncated = true;
                continue;
            }

            try
            {
                using var stream = new FileStream(candidate.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var length = stream.Length;
                if (length == 0)
                {
                    scanned++;
                    continue;
                }
                var allowed = (int)Math.Min(length, budget);
                var start = length - allowed;
                if (start > 0)
                {
                    summary.Truncated = true;
                    stream.Seek(start, SeekOrigin.Begin);
                }
                var buffer = new byte[allowed];
                var read = 0;
                while (read < allowed)
                {
                    var n = stream.Read(buffer, read, allowed - read);
                    if (n <= 0) break;
                    read += n;
                }
                totalBytes += read;
                scanned++;
                loaded.Add((Encoding.UTF8.GetString(buffer, 0, read), start > 0 ? 1 : 0));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                skipped++;
            }
        }
        summary.FilesScanned = scanned;
        summary.FilesSkipped = skipped;

        // Replay the selected files oldest to newest so the --limit window keeps the most recent entries.
        var window = new Queue<LogEntry>();
        for (var fileIndex = loaded.Count - 1; fileIndex >= 0; fileIndex--)
        {
            var (text, first) = loaded[fileIndex];
            var rawLines = text.Split('\n');
            for (var lineIndex = first; lineIndex < rawLines.Length; lineIndex++)
            {
                var line = rawLines[lineIndex].TrimEnd('\r');
                if (line.Length == 0) continue;
                if (line.Length > MaxLineChars)
                {
                    summary.MalformedLines++;
                    continue;
                }
                LogEntry? entry;
                try
                {
                    entry = JsonSerializer.Deserialize<LogEntry>(line, EntryOptions);
                }
                catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException)
                {
                    entry = null;
                }
                if (entry is null || entry.Timestamp == default || string.IsNullOrWhiteSpace(entry.Level) ||
                    string.IsNullOrWhiteSpace(entry.Component) || string.IsNullOrWhiteSpace(entry.Event))
                {
                    summary.MalformedLines++;
                    continue;
                }

                summary.EntriesRead++;
                window.Enqueue(entry);
                if (window.Count > summary.Limit)
                    window.Dequeue();
            }
        }

        var included = window.ToList();
        summary.Entries = included.Count;
        if (included.Count > 0)
        {
            summary.FirstTimestamp = included.Min(e => e.Timestamp);
            summary.LastTimestamp = included.Max(e => e.Timestamp);
        }

        var levels = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var components = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var events = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var errors = new List<LogErrorSummary>();
        var errorsTruncated = false;
        foreach (var entry in included)
        {
            var level = CleanToken(entry.Level, 32).ToLowerInvariant();
            var component = CleanToken(entry.Component, 128);
            var eventName = CleanToken(entry.Event, 128);
            Increment(levels, level);
            Increment(components, component);
            Increment(events, eventName);

            if (level == "error" && !errorsTruncated)
            {
                if (errors.Count >= MaxErrors)
                {
                    errorsTruncated = true;
                }
                else
                {
                    errors.Add(new LogErrorSummary(entry.Timestamp, component, eventName));
                }
            }
        }

        summary.Levels = levels;
        summary.Components = components;
        summary.Events = events;
        summary.Errors = errors;
        summary.ErrorsTruncated = errorsTruncated;
        return summary;
    }

    private static void Increment(SortedDictionary<string, int> counts, string key)
    {
        counts.TryGetValue(key, out var count);
        counts[key] = count + 1;
    }

    private static string CleanToken(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return "unknown";
        var filtered = new string(value.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (filtered.Length == 0) return "unknown";
        return filtered.Length <= maxLength ? filtered : filtered[..maxLength];
    }

    private static (string Base, int Index) RotationKey(string fileName)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var dot = stem.LastIndexOf('.');
        if (dot > 0 && dot + 1 < stem.Length)
        {
            var suffix = stem[(dot + 1)..];
            if (suffix.All(char.IsAsciiDigit) && int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out var index))
                return (stem[..dot], index);
        }
        return (stem, 0);
    }
}
