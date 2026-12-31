using System.Globalization;
using System.Text.RegularExpressions;

namespace Suspicion.Launcher;

public sealed record FrameSummary(double? AverageFps, int Samples, bool InPlay, string FrameGeneration);

/// <summary>Whole-run statistics from the frame-time file: real average, 1% / 0.1% lows, per-block series.</summary>
public sealed record DetailedFrameStats(
    double? AvgFps,
    double? Low1PctFps,
    double? Low01PctFps,
    double? WorstMs,
    int PlayFrames,
    int StartupFrames,
    int StartupBlocks,
    int PlayBlocks,
    double PlaySeconds,
    IReadOnlyList<double> BlockFps,
    string FrameGeneration);

/// <summary>Reads the engine's SUSPECT_FRAME_TIMES file (microseconds per frame, 5 s blocks).</summary>
public static partial class FrameStats
{
    private const int MaxFrames = 4_000_000;

    public static FrameSummary? TryRead(string framesPath)
    {
        var text = ReadShared(framesPath);
        return text is null ? null : Parse(text);
    }

    public static DetailedFrameStats? TryReadDetailed(string framesPath)
    {
        var text = ReadShared(framesPath);
        return text is null ? null : ParseDetailed(text);
    }

    private static string? ReadShared(string path)
    {
        try
        {
            if (!File.Exists(path))
                return null;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static FrameSummary? Parse(string text)
    {
        var lines = text.Split('\n');
        string fg = "unknown";
        double? avg = null;
        var samples = 0;
        var inPlay = false;
        var blockTimes = new List<double>();

        void CloseBlock()
        {
            if (blockTimes.Count == 0)
                return;
            var mean = blockTimes.Average();
            avg = mean > 0 ? 1_000_000.0 / mean : null;
            samples = blockTimes.Count;
            blockTimes.Clear();
        }

        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0)
                continue;
            if (line.StartsWith("# settings", StringComparison.Ordinal))
            {
                var m = FgSettingRegex().Match(line);
                if (m.Success)
                    fg = m.Groups[1].Value;
                continue;
            }
            if (line.StartsWith('#'))
            {
                CloseBlock();
                var h = BlockHeaderRegex().Match(line);
                if (h.Success)
                    inPlay = h.Groups[1].Value == "1";
                continue;
            }
            if (double.TryParse(line, NumberStyles.Float, CultureInfo.InvariantCulture, out var us) && us > 0)
                blockTimes.Add(us);
        }
        CloseBlock();
        return new FrameSummary(avg, samples, inPlay, fg);
    }

    public static DetailedFrameStats? ParseDetailed(string text)
    {
        var lines = text.Split('\n');
        var fg = "unknown";
        var playFrames = new List<double>();
        var startupFrames = new List<double>();
        var blockFps = new List<double>();
        var inPlay = false;
        var sawHeader = false;
        var playBlocks = 0;
        var startupBlocks = 0;
        var blockTimes = new List<double>();
        var blockIsPlay = false;
        var blockHadHeader = false;

        void CloseBlock()
        {
            if (blockTimes.Count == 0)
            {
                blockTimes.Clear();
                return;
            }
            var mean = blockTimes.Average();
            if (blockIsPlay && blockHadHeader)
            {
                playBlocks++;
                if (mean > 0)
                    blockFps.Add(1_000_000.0 / mean);
                if (playFrames.Count < MaxFrames)
                    playFrames.AddRange(blockTimes);
            }
            else
            {
                if (blockHadHeader)
                    startupBlocks++;
                if (startupFrames.Count < MaxFrames)
                    startupFrames.AddRange(blockTimes);
            }
            blockTimes.Clear();
        }

        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0)
                continue;
            if (line.StartsWith("# settings", StringComparison.Ordinal))
            {
                var m = FgSettingRegex().Match(line);
                if (m.Success)
                    fg = m.Groups[1].Value;
                continue;
            }
            if (line.StartsWith('#'))
            {
                CloseBlock();
                var h = BlockHeaderRegex().Match(line);
                if (h.Success)
                {
                    sawHeader = true;
                    inPlay = h.Groups[1].Value == "1";
                    blockIsPlay = inPlay;
                    blockHadHeader = true;
                }
                else
                {
                    blockHadHeader = false;
                }
                continue;
            }
            if (double.TryParse(line, NumberStyles.Float, CultureInfo.InvariantCulture, out var us) && us > 0)
                blockTimes.Add(us);
        }
        CloseBlock();
        if (!sawHeader && playFrames.Count == 0)
            return null;

        var frameSet = playFrames.Count > 0 ? playFrames : startupFrames;
        var total = frameSet.Sum();
        var avgFps = frameSet.Count > 0 && total > 0 ? frameSet.Count * 1_000_000.0 / total : (double?)null;
        var worst = frameSet.Count > 0 ? frameSet.Max() : (double?)null;
        double? low1 = null, low01 = null;
        if (frameSet.Count > 0)
        {
            frameSet.Sort();
            low1 = SlowestMeanFps(frameSet, Math.Max(1, frameSet.Count / 100));
            low01 = SlowestMeanFps(frameSet, Math.Max(1, frameSet.Count / 1000));
        }
        var playSeconds = playFrames.Count > 0 ? total / 1_000_000.0 : 0.0;

        return new DetailedFrameStats(avgFps, low1, low01, worst is null ? null : worst / 1000.0,
            playFrames.Count, startupFrames.Count, startupBlocks, playBlocks, playSeconds, blockFps, fg);
    }

    private static double? SlowestMeanFps(List<double> sortedAscending, int count)
    {
        if (sortedAscending.Count == 0 || count <= 0)
            return null;
        var take = Math.Min(count, sortedAscending.Count);
        double sum = 0;
        for (var i = 0; i < take; i++)
            sum += sortedAscending[sortedAscending.Count - 1 - i];
        return sum > 0 ? take * 1_000_000.0 / sum : null;
    }

    [GeneratedRegex(@"SUSPECT_FRAME_GENERATION=(\S+)")]
    private static partial Regex FgSettingRegex();

    [GeneratedRegex(@"startup=([01])\b")]
    private static partial Regex BlockHeaderRegex();
}
