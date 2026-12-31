using System.Text.Json;
using System.Text.RegularExpressions;

namespace CompatLab.Core.Logging;

public enum LogLevel { Debug = 0, Info = 1, Warn = 2, Error = 3 }

public sealed record LogEntry(
    DateTimeOffset Timestamp,
    string Level,
    string Component,
    string Event,
    IReadOnlyDictionary<string, string?> Fields);

public interface IAppLogger
{
    void Log(LogLevel level, string component, string eventName, IReadOnlyDictionary<string, string?>? fields = null);
    void Flush();
    IReadOnlyList<LogEntry> ReadTail(int maxEntries = 200);
}

public sealed class NullLogger : IAppLogger
{
    public static readonly NullLogger Instance = new();
    public void Log(LogLevel level, string component, string eventName, IReadOnlyDictionary<string, string?>? fields = null) { }
    public void Flush() { }
    public IReadOnlyList<LogEntry> ReadTail(int maxEntries = 200) => [];
}

public sealed class LogRotationOptions
{
    public long MaxBytes { get; set; } = 1_048_576;
    public int RetainedFiles { get; set; } = 5;
    public LogLevel MinimumLevel { get; set; } = LogLevel.Info;
}

public static partial class LogRedactor
{
    private static readonly Regex SecretAssignment = new(
        @"(?i)\b(password|passwd|pwd|token|secret|api[_-]?key|authorization|cookie|set-cookie|session[_-]?id)\b\s*[=:]\s*(""[^""]*""|'[^']*'|[^\s,;]+)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex Bearer = new(@"(?i)\bBearer\s+[A-Za-z0-9\-._~+/]+=*", RegexOptions.Compiled);
    private static readonly Regex UserProfilePath = new(@"(?i)\b[A-Z]:\\Users\\[^\\\s""']+", RegexOptions.Compiled);

    private static readonly HashSet<string> SensitiveKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "passwd", "pwd", "token", "accesstoken", "access_token", "refresh_token",
        "secret", "client_secret", "apikey", "api_key", "authorization", "cookie", "set-cookie",
        "sessionid", "session_id", "privatekey", "private_key", "credential", "credentials",
    };

    public static bool IsSensitiveKey(string key) =>
        SensitiveKeys.Contains(key) || key.Contains("secret", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("token", StringComparison.OrdinalIgnoreCase) || key.Contains("password", StringComparison.OrdinalIgnoreCase);

    public static string RedactText(string? value)
    {
        if (string.IsNullOrEmpty(value)) return value ?? string.Empty;
        var text = Bearer.Replace(value, "Bearer [REDACTED]");
        text = SecretAssignment.Replace(text, m => m.Groups[1].Value + "=[REDACTED]");
        text = UserProfilePath.Replace(text, "%USERPROFILE%");
        return text;
    }

    public static string? RedactField(string key, string? value, Func<string, string>? pathRedactor = null)
    {
        if (value is null) return null;
        if (IsSensitiveKey(key)) return "[REDACTED]";
        var redacted = RedactText(value);
        if (pathRedactor is not null && LooksLikePath(redacted))
            redacted = pathRedactor(redacted);
        return redacted;
    }

    private static bool LooksLikePath(string value) =>
        (value.Length >= 3 && char.IsLetter(value[0]) && value[1] == ':' && (value[2] == '\\' || value[2] == '/')) ||
        value.StartsWith(@"\\", StringComparison.Ordinal);
}

/// <summary>Thread-safe structured JSON-lines logger with size-based rotation inside the workspace.</summary>
public sealed class StructuredLogger : IAppLogger, IDisposable
{
    private readonly string _logsDirectory;
    private readonly string _baseName;
    private readonly object _gate = new();
    private readonly Func<string, string>? _pathRedactor;
    private LogRotationOptions _options;
    private bool _disposed;

    public StructuredLogger(string logsDirectory, LogRotationOptions options, Func<string, string>? pathRedactor = null, string baseName = "app")
    {
        _logsDirectory = logsDirectory;
        _options = options;
        _pathRedactor = pathRedactor;
        _baseName = baseName;
        Directory.CreateDirectory(_logsDirectory);
        CurrentLogFile = Path.Combine(_logsDirectory, $"{_baseName}.jsonl");
    }

    public string CurrentLogFile { get; }

    public void UpdateOptions(Func<LogRotationOptions> update)
    {
        lock (_gate)
        {
            update();
        }
    }

    public void UpdateOptions(LogRotationOptions options)
    {
        lock (_gate)
        {
            _options = new LogRotationOptions
            {
                MaxBytes = options.MaxBytes,
                RetainedFiles = options.RetainedFiles,
                MinimumLevel = options.MinimumLevel,
            };
        }
    }

    public void Log(LogLevel level, string component, string eventName, IReadOnlyDictionary<string, string?>? fields = null)
    {
        if (level < _options.MinimumLevel) return;
        var entry = new LogEntry(DateTimeOffset.UtcNow, level.ToString().ToLowerInvariant(), SanitizeToken(component), SanitizeToken(eventName), SanitizeFields(fields));
        var line = JsonSerializer.Serialize(entry) + "\n";
        lock (_gate)
        {
            if (_disposed) return;
            try
            {
                Directory.CreateDirectory(_logsDirectory);
                RotateIfNeeded(line.Length);
                File.AppendAllText(CurrentLogFile, line);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Logging must never take down the launcher.
            }
        }
    }

    private IReadOnlyDictionary<string, string?> SanitizeFields(IReadOnlyDictionary<string, string?>? fields)
    {
        var result = new SortedDictionary<string, string?>(StringComparer.Ordinal);
        if (fields is null) return result;
        foreach (var (key, value) in fields)
        {
            var safeKey = SanitizeToken(key);
            if (LogRedactor.IsSensitiveKey(key))
                result[safeKey] = "[REDACTED]";
            else
                result[safeKey] = value is null ? null : LogRedactor.RedactField(key, value, _pathRedactor);
        }
        return result;
    }

    private static string SanitizeToken(string token)
    {
        var cleaned = new string(token.Where(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-').ToArray());
        return cleaned.Length == 0 ? "unknown" : cleaned;
    }

    private void RotateIfNeeded(int incomingBytes)
    {
        if (!File.Exists(CurrentLogFile)) return;
        var length = new FileInfo(CurrentLogFile).Length;
        if (length + incomingBytes <= _options.MaxBytes) return;

        var retain = Math.Max(1, _options.RetainedFiles);
        // Delete the oldest beyond retention, then shift.
        var oldest = Path.Combine(_logsDirectory, $"{_baseName}.{retain}.jsonl");
        if (File.Exists(oldest)) File.Delete(oldest);
        for (var i = retain - 1; i >= 1; i--)
        {
            var src = Path.Combine(_logsDirectory, $"{_baseName}.{i}.jsonl");
            var dst = Path.Combine(_logsDirectory, $"{_baseName}.{i + 1}.jsonl");
            if (File.Exists(src)) File.Move(src, dst, overwrite: true);
        }
        File.Move(CurrentLogFile, Path.Combine(_logsDirectory, $"{_baseName}.1.jsonl"), overwrite: true);
    }

    public IReadOnlyList<LogEntry> ReadTail(int maxEntries = 200) =>
        LogTailReader.Read(CurrentLogFile, maxEntries);

    public void Flush()
    {
        lock (_gate)
        {
            // File.AppendAllText closes per write; nothing buffered. Method exists for interface symmetry.
        }
    }

    public void Dispose()
    {
        lock (_gate) { _disposed = true; }
    }
}

public sealed record LogTailLine(int LineNumber, string Raw, LogEntry? Entry, bool Malformed);

/// <summary>Reads a bounded tail of a log file as data. Very large or malformed files never throw.</summary>
public static class LogTailReader
{
    public const int MaxBytesPerRead = 512 * 1024;
    public const int MaxLines = 2000;
    public const int MaxLineLength = 4096;

    public static IReadOnlyList<LogEntry> Read(string path, int maxEntries)
    {
        return ReadLines(path, maxEntries).Where(l => l.Entry is not null).Select(l => l.Entry!).ToList();
    }

    public static IReadOnlyList<LogTailLine> ReadLines(string path, int maxEntries = 200)
    {
        var result = new List<LogTailLine>();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return result;
        maxEntries = Math.Clamp(maxEntries, 1, MaxLines);
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var length = stream.Length;
            var toRead = (int)Math.Min(length, MaxBytesPerRead);
            stream.Seek(length - toRead, SeekOrigin.Begin);
            var buffer = new byte[toRead];
            var read = 0;
            while (read < toRead)
            {
                var n = stream.Read(buffer, read, toRead - read);
                if (n <= 0) break;
                read += n;
            }
            var text = System.Text.Encoding.UTF8.GetString(buffer, 0, read);
            var lines = text.Split('\n');
            // If we started mid-file, drop the first partial line.
            var start = length > toRead ? 1 : 0;
            var selected = lines.Skip(start).Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).TakeLast(maxEntries).ToList();
            var lineNumber = 0;
            foreach (var line in selected)
            {
                lineNumber++;
                var truncated = line.Length > MaxLineLength ? line[..MaxLineLength] + " … [truncated]" : line;
                LogEntry? entry = null;
                try
                {
                    entry = JsonSerializer.Deserialize<LogEntry>(line);
                    if (entry is not null)
                    {
                        entry = entry with
                        {
                            Component = Truncate(entry.Component, 128),
                            Event = Truncate(entry.Event, 128),
                            Fields = entry.Fields is null
                                ? new Dictionary<string, string?>()
                                : entry.Fields.Take(64).ToDictionary(k => Truncate(k.Key, 128), v => v.Value is null ? null : Truncate(LogRedactor.RedactText(v.Value), 1024)),
                        };
                    }
                }
                catch (JsonException)
                {
                    entry = null;
                }
                result.Add(new LogTailLine(lineNumber, truncated, entry, entry is null));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Return whatever was read; caller shows empty state.
        }
        return result;
    }

    private static string Truncate(string? value, int max) =>
        string.IsNullOrEmpty(value) ? string.Empty : (value.Length <= max ? value : value[..max] + "…");
}
