using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Suspicion.Launcher;

/// <summary>Counts and top findings from the tail of one engine log.</summary>
public sealed record LogDigestResult(int Errors, int Warnings, int ShaderFailures, int ModLines, IReadOnlyList<string> TopFindings)
{
    public static readonly LogDigestResult Empty = new(0, 0, 0, 0, []);

    public string ToJson() => JsonSerializer.Serialize(this, LauncherJson.Camel);
}

/// <summary>Bounded log triage: 256 KiB tail, 20k lines, per-line counts and up to three findings.</summary>
public static class LogDigest
{
    public const int MaxTailBytes = 256 * 1024;
    public const int MaxLines = 20_000;
    public const int MaxLineChars = 512;
    public const int MaxFindings = 3;
    public const int MaxFindingChars = 160;

    private static readonly UTF8Encoding Utf8Replacement = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);

    private static readonly Regex ErrorRx = new(@"\b(error|fatal|critical|exception|E[0-9]{4})\b", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex WarnRx = new(@"\bwarn(ing)?\b", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ShaderRx = new(@"(pipeline|shader|pso).*(fail|stale|error)", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex DeviceRx = new(@"(device.?lost|out of memory|vram|hung)", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ModRx = new(@"\bmods?\b", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static LogDigestResult Build(string? logText)
    {
        if (string.IsNullOrEmpty(logText))
            return LogDigestResult.Empty;

        // Keep only the newest 20k lines so a giant pasted log still parses in bounded memory.
        var tail = new Queue<string>(MaxLines);
        using (var reader = new StringReader(logText))
        {
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                if (tail.Count == MaxLines)
                    tail.Dequeue();
                tail.Enqueue(line);
            }
        }

        var errors = 0;
        var warnings = 0;
        var shaders = 0;
        var mods = 0;
        var findings = new List<(int Priority, int Index, string Text)>();
        var index = 0;
        foreach (var raw in tail)
        {
            index++;
            var line = raw.Trim();
            if (line.Length == 0)
                continue;
            if (line.Length > MaxLineChars)
                line = line[..MaxLineChars];

            var isDevice = DeviceRx.IsMatch(line);
            var isShader = ShaderRx.IsMatch(line);
            var isError = ErrorRx.IsMatch(line);
            var isWarn = WarnRx.IsMatch(line);
            if (isError)
                errors++;
            if (isWarn)
                warnings++;
            if (isShader)
                shaders++;
            if (ModRx.IsMatch(line))
                mods++;

            if (isDevice)
                findings.Add((0, index, line));
            else if (isShader)
                findings.Add((1, index, line));
            else if (isError)
                findings.Add((2, index, line));
            else if (isWarn)
                findings.Add((3, index, line));
        }

        var top = new List<string>(MaxFindings);
        foreach (var candidate in findings.OrderBy(f => f.Priority).ThenBy(f => f.Index))
        {
            var text = ClampFinding(candidate.Text);
            if (text.Length == 0 || top.Contains(text, StringComparer.Ordinal))
                continue;
            top.Add(text);
            if (top.Count >= MaxFindings)
                break;
        }
        return new LogDigestResult(errors, warnings, shaders, mods, top);
    }

    public static LogDigestResult BuildFromFile(string? path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return LogDigestResult.Empty;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var length = stream.Length;
            if (length <= 0)
                return LogDigestResult.Empty;
            var take = (int)Math.Min(length, MaxTailBytes);
            stream.Seek(-take, SeekOrigin.End);
            var buffer = new byte[take];
            var read = 0;
            while (read < take)
            {
                var n = stream.Read(buffer, read, take - read);
                if (n <= 0)
                    break;
                read += n;
            }
            return read == 0 ? LogDigestResult.Empty : Build(Utf8Replacement.GetString(buffer, 0, read));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return LogDigestResult.Empty;
        }
    }

    /// <summary>Newest engine log in the store's logs folder, ignoring stdout captures.</summary>
    public static string? NewestLogFile(string logsDir)
    {
        try
        {
            if (!Directory.Exists(logsDir))
                return null;
            return new DirectoryInfo(logsDir).GetFiles("*.log")
                .Where(f => !f.Name.EndsWith(".stdout.log", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault()?.FullName;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static string FormatLine(LogDigestResult? result, bool hasLog)
    {
        if (!hasLog || result is null)
            return "Log: no log loaded";
        var line = $"Log: {result.Errors} error{(result.Errors == 1 ? "" : "s")} · " +
                   $"{result.Warnings} warning{(result.Warnings == 1 ? "" : "s")} · " +
                   $"{result.ShaderFailures} shader/pipeline · " +
                   $"{result.ModLines} mod line{(result.ModLines == 1 ? "" : "s")}";
        if (result.TopFindings.Count > 0)
            line += " — top: " + result.TopFindings[0];
        return line;
    }

    private static string ClampFinding(string text)
    {
        var s = text.Trim();
        return s.Length <= MaxFindingChars ? s : s[..(MaxFindingChars - 1)] + "…";
    }
}
