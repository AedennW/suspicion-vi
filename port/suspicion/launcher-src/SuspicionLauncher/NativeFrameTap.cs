using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Suspicion.Launcher;

/// <summary>
/// Native has no SUSPECT_FRAME_TIMES seam; it reports its own rate once every ~5 s into the starter log as
/// "NN.N fps, MM.M ms a frame". This tap appends the newest such log after the launch and rewrites each sample
/// into the SUSPECT_FRAME_TIMES microsecond format so FrameStats and the session panel show Native live FPS.
/// </summary>
public static partial class NativeFrameTap
{
    private const int PollMs = 1000;

    [GeneratedRegex(@"(\d+(?:\.\d+)?) fps, (\d+(?:\.\d+)?) ms", RegexOptions.CultureInvariant)]
    private static partial Regex SampleRegex();

    /// <summary>Follows the newest `suspect-native-play-*.log` under the Native home and appends samples to framesPath.</summary>
    public static void Run(string homeDir, string framesPath, CancellationToken token)
    {
        var logsDir = Path.Combine(homeDir, "logs");
        var seen = Directory.Exists(logsDir)
            ? Directory.GetFiles(logsDir, "suspect-native-play-*-native.log").ToHashSet(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var header = new StringBuilder();
        header.AppendLine("# settings SUSPECT_FRAME_GENERATION=off");

        long offset = 0;
        string? followed = null;
        while (!token.IsCancellationRequested)
        {
            try
            {
                if (followed is null && Directory.Exists(logsDir))
                {
                    followed = NewestNewFile(logsDir, seen);
                }

                if (followed is not null && File.Exists(followed))
                {
                    using var shared = new FileStream(followed, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    if (shared.Length > offset)
                    {
                        shared.Seek(offset, SeekOrigin.Begin);
                        using var reader = new StreamReader(shared, Encoding.UTF8);
                        var chunk = reader.ReadToEnd();
                        offset = shared.Position;

                        var appended = new StringBuilder();
                        foreach (var line in chunk.Split('\n'))
                        {
                            var m = SampleRegex().Match(line);
                            if (!m.Success)
                                continue;
                            if (!double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ms) || ms <= 0)
                                continue;
                            var us = (ms * 1000.0).ToString("0", CultureInfo.InvariantCulture);
                            appended.Append("# 0.0 startup=0 made_in_play=1\n").Append(us).Append('\n');
                        }

                        if (appended.Length > 0)
                        {
                            var lead = File.Exists(framesPath) ? string.Empty : header.ToString();
                            using var write = new FileStream(framesPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                            var bytes = Encoding.UTF8.GetBytes(lead + appended);
                            write.Write(bytes, 0, bytes.Length);
                            write.Flush();
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // A log rotating under us is not a reason to stop; retry next tick.
            }

            try
            {
                token.WaitHandle.WaitOne(PollMs);
            }
            catch (ObjectDisposedException)
            {
                return;
            }
        }
    }

    private static string? NewestNewFile(string logsDir, HashSet<string> seen)
    {
        var newest = Directory.GetFiles(logsDir, "suspect-native-play-*-native.log")
            .Where(p => !seen.Contains(p))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
        return newest;
    }
}
