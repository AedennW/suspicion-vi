using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Suspicion.Launcher;

/// <summary>One finished run. Started/ended are ISO-8601 UTC strings; kind is play or benchmark.</summary>
public sealed record SessionEntry(string StartedUtc, string EndedUtc, double Seconds, string Preset, string Kind, int Exit);

public sealed record SessionSummary(int Sessions, double PlaySeconds, double BenchSeconds, IReadOnlyList<SessionEntry> Recent)
{
    public string ToJson() => JsonSerializer.Serialize(this, LauncherJson.Camel);
}

/// <summary>state\sessions.jsonl: append-only run history, rotated to the newest 500 entries or under 128 KiB.</summary>
public static class SessionLog
{
    public const int MaxEntries = 500;
    public const long MaxBytes = 128 * 1024;
    public const int MaxRecent = 10;

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions LineOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.Never,
        WriteIndented = false,
    };

    public static string FileFor(LauncherPaths paths) => Path.Combine(paths.StateDir, "sessions.jsonl");

    /// <summary>Appends one finished session and rotates when the file grows past its caps. Never throws.</summary>
    public static void Append(LauncherPaths paths, SessionEntry entry)
    {
        try
        {
            if (entry is null)
                return;
            var file = FileFor(paths);
            Directory.CreateDirectory(paths.StateDir);
            var clamped = entry with
            {
                Seconds = double.IsNaN(entry.Seconds) || double.IsInfinity(entry.Seconds) ? 0 : Math.Max(0, entry.Seconds),
                Preset = entry.Preset ?? string.Empty,
                Kind = string.IsNullOrWhiteSpace(entry.Kind) ? "play" : entry.Kind,
                StartedUtc = entry.StartedUtc ?? string.Empty,
                EndedUtc = entry.EndedUtc ?? string.Empty,
            };
            File.AppendAllText(file, JsonSerializer.Serialize(clamped, LineOptions) + "\n", Utf8NoBom);
            RotateIfNeeded(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
        {
            // History is best-effort; a failed write must never block launching or closing a session.
        }
    }

    private static void RotateIfNeeded(string file)
    {
        try
        {
            var info = new FileInfo(file);
            if (!info.Exists)
                return;
            if (info.Length <= MaxBytes)
            {
                var lineCount = 0;
                using (var reader = new StreamReader(file, Utf8NoBom, detectEncodingFromByteOrderMarks: true))
                {
                    while (reader.ReadLine() is { } line)
                    {
                        if (line.Trim().Length > 0 && ++lineCount > MaxEntries)
                            break;
                    }
                }
                if (lineCount <= MaxEntries)
                    return;
            }
            var lines = File.ReadAllLines(file, Utf8NoBom).Where(l => l.Trim().Length > 0).ToList();
            // Keep the newest lines that fit both caps: at most MaxEntries and at most MaxBytes on disk.
            var keep = new List<string>();
            long keepBytes = 0;
            for (var i = lines.Count - 1; i >= 0 && keep.Count < MaxEntries; i--)
            {
                var lineBytes = Utf8NoBom.GetByteCount(lines[i]) + 1;
                if (keep.Count > 0 && keepBytes + lineBytes > MaxBytes)
                    break;
                keep.Add(lines[i]);
                keepBytes += lineBytes;
            }
            keep.Reverse();
            var payload = keep.Count == 0 ? string.Empty : string.Join("\n", keep) + "\n";
            // Nothing to drop (e.g. a single oversized line): leave the file alone instead of rewriting it every append.
            if (keep.Count == lines.Count && Utf8NoBom.GetByteCount(payload) >= info.Length)
                return;
            var temp = file + ".tmp";
            File.WriteAllText(temp, payload, Utf8NoBom);
            File.Move(temp, file, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Rotation is best-effort; the next Append tries again.
        }
    }

    /// <summary>Reads every valid entry in order, skipping blank and corrupt lines.</summary>
    public static IReadOnlyList<SessionEntry> Read(LauncherPaths paths)
    {
        var result = new List<SessionEntry>();
        try
        {
            var file = FileFor(paths);
            if (!File.Exists(file))
                return result;
            foreach (var raw in File.ReadLines(file))
            {
                var line = raw.Trim();
                if (line.Length == 0)
                    continue;
                try
                {
                    var entry = JsonSerializer.Deserialize<SessionEntry>(line, LineOptions);
                    if (entry is null)
                        continue;
                    result.Add(entry with
                    {
                        Seconds = double.IsNaN(entry.Seconds) || double.IsInfinity(entry.Seconds) ? 0 : Math.Max(0, entry.Seconds),
                        Preset = entry.Preset ?? string.Empty,
                        Kind = string.IsNullOrWhiteSpace(entry.Kind) ? "play" : entry.Kind,
                        StartedUtc = entry.StartedUtc ?? string.Empty,
                        EndedUtc = entry.EndedUtc ?? string.Empty,
                    });
                }
                catch (Exception ex) when (ex is JsonException or ArgumentException or NotSupportedException)
                {
                    // Corrupt line: skip it and keep the rest of the history.
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return [];
        }
        return result;
    }

    public static SessionSummary Summarize(LauncherPaths paths) => Summarize(Read(paths));

    public static SessionSummary Summarize(IReadOnlyList<SessionEntry> entries)
    {
        double play = 0;
        double bench = 0;
        foreach (var entry in entries)
        {
            var seconds = double.IsNaN(entry.Seconds) || double.IsInfinity(entry.Seconds) ? 0 : Math.Max(0, entry.Seconds);
            if (string.Equals(entry.Kind, "benchmark", StringComparison.OrdinalIgnoreCase))
                bench += seconds;
            else
                play += seconds;
        }
        var recent = entries.Count <= MaxRecent ? entries.ToList() : entries.Skip(entries.Count - MaxRecent).ToList();
        return new SessionSummary(entries.Count, Math.Round(play, 1), Math.Round(bench, 1), recent);
    }

    /// <summary>Home line duration: 2h 14m, 14m 20s, 42s.</summary>
    public static string FormatPlaytime(double seconds)
    {
        var total = (long)Math.Max(0, Math.Floor(double.IsNaN(seconds) || double.IsInfinity(seconds) ? 0 : seconds));
        var h = total / 3600;
        var m = total % 3600 / 60;
        var s = total % 60;
        if (h > 0)
            return $"{h}h {m}m";
        if (m > 0)
            return $"{m}m {s}s";
        return $"{s}s";
    }

    public static string FormatHomeLine(SessionSummary summary)
    {
        var sessions = summary.Sessions;
        return $"Played {FormatPlaytime(summary.PlaySeconds)} · {sessions} session{(sessions == 1 ? "" : "s")}";
    }
}
