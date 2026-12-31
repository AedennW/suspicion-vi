using System.Text.Json;
using CompatLab.Core.Benchmarks;
using CompatLab.Core.Logging;
using CompatLab.Core.Models;

namespace CompatLab.Tests;

public static class LoggingTests
{
    [Fact]
    public static void Logger_WritesRedactedStructuredJsonl()
    {
        using var sandbox = new TestSandbox();
        using var logger = sandbox.CreateLogger(new LogRotationOptions { MinimumLevel = LogLevel.Debug });
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        logger.Log(LogLevel.Info, "unit/test", "evt.ok", new Dictionary<string, string?>
        {
            ["password"] = "hunter2",
            ["note"] = "Authorization: Bearer abc.def.ghi",
            ["path"] = Path.Combine(sandbox.Root, "logs", "x.txt"),
            ["outside"] = "D:\\Secret\\file.bin",
            ["home"] = Path.Combine(home, "Documents", "private.txt"),
            ["count"] = "3",
        });
        logger.Flush();

        var path = Path.Combine(sandbox.Paths.LogsDir, "app.jsonl");
        Assert.True(File.Exists(path));
        var raw = File.ReadAllText(path);
        Assert.DoesNotContain("hunter2", raw);
        Assert.DoesNotContain("abc.def.ghi", raw);
        Assert.DoesNotContain("D:\\Secret", raw);

        var lines = LogTailReader.ReadLines(path, 10);
        Assert.Equal(1, lines.Count);
        Assert.False(lines[0].Malformed);
        var entry = lines[0].Entry;
        Assert.NotNull(entry);
        Assert.Equal("info", entry!.Level);
        Assert.Equal("unittest", entry.Component);
        Assert.Equal("evt.ok", entry.Event);
        Assert.Equal("[REDACTED]", entry.Fields["password"]);
        Assert.Contains("[REDACTED]", entry.Fields["note"]);
        Assert.Equal("<workspace>/logs/x.txt", entry.Fields["path"]);
        Assert.Equal("<external-path:D:/>", entry.Fields["outside"]);
        Assert.Contains("%USERPROFILE%", entry.Fields["home"]);
        Assert.Equal("3", entry.Fields["count"]);
    }

    [Fact]
    public static void Logger_RespectsMinimumLevel()
    {
        using var sandbox = new TestSandbox();
        using var logger = sandbox.CreateLogger(new LogRotationOptions { MinimumLevel = LogLevel.Warn });
        logger.Log(LogLevel.Debug, "t", "debug");
        logger.Log(LogLevel.Info, "t", "info");
        logger.Log(LogLevel.Warn, "t", "warn");
        logger.Log(LogLevel.Error, "t", "error");
        var entries = logger.ReadTail(10);
        Assert.SequenceEqual(["warn", "error"], entries.Select(e => e.Level));
    }

    [Fact]
    public static void Logger_RotatesAndRetainsConfiguredFiles()
    {
        using var sandbox = new TestSandbox();
        using var logger = sandbox.CreateLogger(new LogRotationOptions { MinimumLevel = LogLevel.Debug, MaxBytes = 600, RetainedFiles = 2 });
        for (var i = 0; i < 20; i++)
            logger.Log(LogLevel.Info, "rotate", "entry", new Dictionary<string, string?> { ["seq"] = i.ToString() });
        logger.Flush();

        var current = Path.Combine(sandbox.Paths.LogsDir, "app.jsonl");
        var one = Path.Combine(sandbox.Paths.LogsDir, "app.1.jsonl");
        var two = Path.Combine(sandbox.Paths.LogsDir, "app.2.jsonl");
        var three = Path.Combine(sandbox.Paths.LogsDir, "app.3.jsonl");
        Assert.True(File.Exists(current));
        Assert.True(File.Exists(one));
        Assert.True(File.Exists(two));
        Assert.False(File.Exists(three));
        foreach (var file in new[] { current, one, two })
        {
            var lines = File.ReadAllLines(file).Where(l => l.Length > 0).ToList();
            Assert.True(lines.Count > 0, "Rotated file should not be empty: " + file);
            Assert.True(new FileInfo(file).Length <= 1200, "Rotated file unexpectedly large.");
            foreach (var line in lines)
            {
                using var doc = JsonDocument.Parse(line);
                Assert.Equal("rotate", doc.RootElement.GetProperty("Component").GetString());
            }
        }
    }

    [Fact]
    public static void LogTailReader_HandlesMalformedLongLinesAndCaps()
    {
        using var sandbox = new TestSandbox();
        var path = Path.Combine(sandbox.Paths.LogsDir, "manual.jsonl");
        var good1 = JsonSerializer.Serialize(new LogEntry(DateTimeOffset.UtcNow, "info", "c", "one", new Dictionary<string, string?> { ["k"] = "v" }));
        var good2 = JsonSerializer.Serialize(new LogEntry(DateTimeOffset.UtcNow, "warn", "c", "two", new Dictionary<string, string?> { ["big"] = new string('x', 5000) }));
        File.WriteAllLines(path, [good1, "{broken", good2, ""]);

        var lines = LogTailReader.ReadLines(path, 10);
        Assert.Equal(3, lines.Count);
        Assert.False(lines[0].Malformed);
        Assert.True(lines[1].Malformed);
        Assert.Null(lines[1].Entry);
        Assert.False(lines[2].Malformed);
        Assert.Contains("[truncated]", lines[2].Raw);
        Assert.NotNull(lines[2].Entry);
        var big = lines[2].Entry!.Fields["big"]!;
        Assert.Equal(1025, big.Length);
        Assert.True(big.EndsWith('…'));

        var validOnly = LogTailReader.Read(path, 10);
        Assert.Equal(2, validOnly.Count);
        Assert.SequenceEqual(["one", "two"], validOnly.Select(e => e.Event));

        var lastOnly = LogTailReader.ReadLines(path, 1);
        Assert.Equal(1, lastOnly.Count);
        Assert.Equal("two", lastOnly[0].Entry?.Event);

        Assert.Equal(0, LogTailReader.ReadLines(Path.Combine(sandbox.Paths.LogsDir, "missing.jsonl"), 5).Count);
    }

    [Fact]
    public static void Logger_ConcurrentWritesProduceValidLines()
    {
        using var sandbox = new TestSandbox();
        using var logger = sandbox.CreateLogger(new LogRotationOptions { MinimumLevel = LogLevel.Debug, MaxBytes = 10_000_000 });
        Parallel.For(0, 100, i => logger.Log(LogLevel.Info, "thread", "tick", new Dictionary<string, string?> { ["i"] = i.ToString() }));
        var lines = LogTailReader.ReadLines(Path.Combine(sandbox.Paths.LogsDir, "app.jsonl"), 500);
        Assert.Equal(100, lines.Count);
        Assert.True(lines.All(l => !l.Malformed && l.Entry is not null));
    }

    [Fact]
    public static void LogRedactor_LeavesNormalTextIntact()
    {
        Assert.Equal("plain text", LogRedactor.RedactText("plain text"));
        Assert.Equal("[REDACTED]", LogRedactor.RedactField("api_key", "abc", null));
        Assert.Equal("token=[REDACTED]", LogRedactor.RedactText("token=abc123"));
        Assert.True(LogRedactor.IsSensitiveKey("refresh_token"));
    }
}

public static class BenchmarkTests
{
    [Fact]
    public static void FrameTimeAnalyzer_ComputesKnownStatistics()
    {
        var samples = Enumerable.Repeat(10.0, 99).Append(100.0).ToList();
        var result = FrameTimeAnalyzer.Analyze(samples);
        Assert.True(result.Valid);
        Assert.NotNull(result.Summary);
        var s = result.Summary!;
        Assert.Equal(100, s.SampleCount);
        Assert.Equal(10.9, s.AverageFrameTimeMs, 1e-9);
        Assert.Equal(1000.0 / 10.9, s.AverageFps, 1e-9);
        Assert.Equal(1.09, s.DurationSeconds, 1e-9);
        Assert.Equal(10.0, s.MinFrameTimeMs, 1e-9);
        Assert.Equal(100.0, s.MaxFrameTimeMs, 1e-9);
        Assert.Equal(10.0, s.MedianFrameTimeMs, 1e-9);
        Assert.Equal(10.0, s.P95FrameTimeMs, 1e-9);
        Assert.Equal(10.0, s.P99FrameTimeMs, 1e-9);
        Assert.Equal(100.0, s.P999FrameTimeMs, 1e-9);
        Assert.Equal(100.0, s.OnePercentLowFps, 1e-9);
        Assert.Equal(10.0, s.ZeroPointOnePercentLowFps, 1e-9);
        Assert.Equal(80.19, s.FrameTimeVarianceMs2, 1e-9);
        Assert.Equal(Math.Sqrt(80.19), s.FrameTimeStdDevMs, 1e-9);
        Assert.True(result.Issues.Any(i => i.Contains("1000", StringComparison.Ordinal)));
    }

    [Fact]
    public static void FrameTimeAnalyzer_ValidatesSampleInputs()
    {
        Assert.False(FrameTimeAnalyzer.Analyze([]).Valid);
        Assert.False(FrameTimeAnalyzer.Analyze(Enumerable.Repeat(10.0, 29).ToList()).Valid);
        Assert.True(FrameTimeAnalyzer.Analyze(Enumerable.Repeat(10.0, 30).ToList()).Valid);
        Assert.False(FrameTimeAnalyzer.Analyze(Enumerable.Repeat(0.0, 40).ToList()).Valid);
        Assert.False(FrameTimeAnalyzer.Analyze(Enumerable.Repeat(-1.0, 40).ToList()).Valid);
        Assert.False(FrameTimeAnalyzer.Analyze(Enumerable.Repeat(double.NaN, 40).ToList()).Valid);
        Assert.False(FrameTimeAnalyzer.Analyze(Enumerable.Repeat(double.PositiveInfinity, 40).ToList()).Valid);
        var nan = FrameTimeAnalyzer.Analyze(Enumerable.Repeat(double.NaN, 40).ToList());
        Assert.Null(nan.Summary);
    }

    [Fact]
    public static void NearestRank_HandlesBoundaries()
    {
        double[] data = [1, 2, 3, 4, 5];
        Assert.Equal(1.0, FrameTimeAnalyzer.NearestRank(data, 0));
        Assert.Equal(3.0, FrameTimeAnalyzer.NearestRank(data, 50));
        Assert.Equal(5.0, FrameTimeAnalyzer.NearestRank(data, 99));
        Assert.Equal(5.0, FrameTimeAnalyzer.NearestRank(data, 100));
        Assert.Equal(1.0, FrameTimeAnalyzer.NearestRank(data, -5));
        Assert.Throws<ArgumentException>(() => FrameTimeAnalyzer.NearestRank([], 50));
    }

    [Fact]
    public static void BenchmarkValidator_FlagsRequiredFieldsAndCaps()
    {
        Assert.False(BenchmarkValidator.Validate(null).IsValid);

        var good = Synthetic.Benchmark();
        var goodResult = BenchmarkValidator.Validate(good);
        Assert.True(goodResult.IsValid, string.Join("; ", goodResult.Errors));
        Assert.True(goodResult.Warnings.Any(w => w.Contains("Sensor", StringComparison.Ordinal)));

        var badSchema = Synthetic.Benchmark();
        badSchema.SchemaVersion = 99;
        Assert.False(BenchmarkValidator.Validate(badSchema).IsValid);

        var noId = Synthetic.Benchmark();
        noId.TestId = "";
        Assert.False(BenchmarkValidator.Validate(noId).IsValid);

        var noGpu = Synthetic.Benchmark();
        noGpu.Hardware.Gpu = "";
        Assert.False(BenchmarkValidator.Validate(noGpu).IsValid);

        var noDriver = Synthetic.Benchmark();
        noDriver.Driver.Version = "";
        Assert.False(BenchmarkValidator.Validate(noDriver).IsValid);

        var tooFew = Synthetic.Benchmark(samples: 29);
        Assert.False(BenchmarkValidator.Validate(tooFew).IsValid);

        var nonPositive = Synthetic.Benchmark();
        nonPositive.FrameTimesMs[3] = 0;
        nonPositive.Summary = FrameTimeAnalyzer.Analyze(nonPositive.FrameTimesMs).Summary;
        Assert.False(BenchmarkValidator.Validate(nonPositive).IsValid);

        var incomplete = Synthetic.Benchmark();
        incomplete.Validity.Complete = false;
        Assert.False(BenchmarkValidator.Validate(incomplete).IsValid);

        var capped = Synthetic.Benchmark();
        capped.VSync = true;
        capped.FrameCapFps = 60;
        var cappedResult = BenchmarkValidator.Validate(capped);
        Assert.True(cappedResult.IsValid);
        Assert.Contains(cappedResult.Warnings, w => w.Contains("V-Sync", StringComparison.Ordinal));
    }

    [Fact]
    public static void BottleneckClassifier_ProvidesEvidenceAndHonestLimits()
    {
        var missing = BottleneckClassifier.Classify(new(null, 30, 10, null));
        Assert.Equal(BottleneckCategory.Indeterminate, missing.Category);
        Assert.Equal("None", missing.Confidence);

        var gpuBound = BottleneckClassifier.Classify(new(96, 40, 8, null));
        Assert.Equal(BottleneckCategory.GpuBound, gpuBound.Category);
        Assert.True(gpuBound.Evidence.Count >= 2);

        var cpuBound = BottleneckClassifier.Classify(new(45, 92, 12, null));
        Assert.Equal(BottleneckCategory.CpuBound, cpuBound.Category);

        var capped = BottleneckClassifier.Classify(new(99, 25, 16.8, 60));
        Assert.Equal(BottleneckCategory.FrameCapOrVsyncLimited, capped.Category);
        Assert.Equal("High", capped.Confidence);

        var thermal = BottleneckClassifier.Classify(new(96, 30, 10, null, ThermalThrottlingSuspected: true));
        Assert.Equal(BottleneckCategory.Indeterminate, thermal.Category);

        var invalid = BottleneckClassifier.Classify(new(150, 30, 10, null));
        Assert.Equal(BottleneckCategory.Indeterminate, invalid.Category);

        var balanced = BottleneckClassifier.Classify(new(40, 35, 10, null));
        Assert.Equal(BottleneckCategory.Balanced, balanced.Category);

        var saturated = BottleneckClassifier.Classify(new(90, 85, 10, null));
        Assert.Equal(BottleneckCategory.Balanced, saturated.Category);
    }

    [Fact]
    public static void BenchmarkComparer_BlocksIncomparableAndReportsDeltas()
    {
        var a = Synthetic.Benchmark(frameMs: 10.0, testId: "a");
        var b = Synthetic.Benchmark(frameMs: 8.0, testId: "b");
        var same = BenchmarkComparer.Compare(a, a);
        Assert.True(same.IsComparable);
        Assert.Equal(0.0, same.AverageFpsDelta!.Value, 1e-9);
        Assert.Equal(0.0, same.OnePercentLowDelta!.Value, 1e-9);

        var faster = BenchmarkComparer.Compare(a, b);
        Assert.True(faster.IsComparable, string.Join("; ", faster.BlockingDifferences));
        Assert.Equal(125.0 - 100.0, faster.AverageFpsDelta!.Value, 1e-6);
        Assert.Equal(25.0, faster.OnePercentLowDelta!.Value, 1e-6);

        var resolution = Synthetic.Benchmark();
        resolution.Width = 2560;
        var differentRes = BenchmarkComparer.Compare(a, resolution);
        Assert.False(differentRes.IsComparable);
        Assert.Contains(differentRes.BlockingDifferences, d => d.Contains("resolution", StringComparison.OrdinalIgnoreCase));
        Assert.Null(differentRes.AverageFpsDelta);

        var vsync = Synthetic.Benchmark();
        vsync.VSync = true;
        Assert.False(BenchmarkComparer.Compare(a, vsync).IsComparable);

        var cap = Synthetic.Benchmark();
        cap.FrameCapFps = 60;
        Assert.False(BenchmarkComparer.Compare(a, cap).IsComparable);

        var driver = Synthetic.Benchmark();
        driver.Driver.Version = "99.0.0.0";
        Assert.False(BenchmarkComparer.Compare(a, driver).IsComparable);

        var gpu = Synthetic.Benchmark();
        gpu.Hardware.Gpu = "Another GPU";
        Assert.False(BenchmarkComparer.Compare(a, gpu).IsComparable);

        var incomplete = Synthetic.Benchmark();
        incomplete.Validity.Complete = false;
        Assert.False(BenchmarkComparer.Compare(a, incomplete).IsComparable);

        var cpu = Synthetic.Benchmark();
        cpu.Hardware.Cpu = "Another CPU";
        var advisory = BenchmarkComparer.Compare(a, cpu);
        Assert.True(advisory.IsComparable);
        Assert.Contains(advisory.AdvisoryDifferences, d => d.Contains("CPU", StringComparison.Ordinal));
    }

    [Fact]
    public static void BenchmarkStore_ImportRecomputesSummaryAndLists()
    {
        using var sandbox = new TestSandbox();
        using var logger = sandbox.CreateLogger();
        var store = new BenchmarkStore(sandbox.Paths, sandbox.Guard, sandbox.Clock, logger);
        var record = Synthetic.Benchmark(testId: "recompute-check");
        record.Summary = new FrameSummary { AverageFps = 999, AverageFrameTimeMs = 1 };
        var source = Path.Combine(sandbox.Paths.TempDir, "incoming.json");
        File.WriteAllText(source, JsonSerializer.Serialize(record, BenchmarkJson.Options));

        var imported = store.ImportFile(source);
        Assert.True(imported.Success, string.Join("; ", imported.Errors));
        Assert.NotNull(imported.Record);
        Assert.NotNull(imported.StoredPath);
        Assert.Equal(100.0, imported.Record!.Summary!.AverageFps, 1e-6);
        Assert.True(File.Exists(imported.StoredPath));
        Assert.True(imported.StoredPath!.StartsWith(sandbox.Paths.BenchmarksDir, StringComparison.OrdinalIgnoreCase));
        Assert.True(Path.GetFileName(imported.StoredPath).EndsWith(".json", StringComparison.Ordinal));
        Assert.True(Path.GetFileName(imported.StoredPath).Length <= 114);

        var library = store.LoadLibrary();
        Assert.Equal(1, library.Records.Count);
        Assert.Equal(0, library.UnreadableFiles.Count);
        Assert.Equal("recompute-check", library.Records[0].TestId);
        Assert.Equal(100.0, library.Records[0].Summary!.AverageFps, 1e-6);
    }

    [Fact]
    public static void BenchmarkStore_RejectsBadImportAndPreservesSource()
    {
        using var sandbox = new TestSandbox();
        var store = new BenchmarkStore(sandbox.Paths, sandbox.Guard, sandbox.Clock);

        var tooFew = Path.Combine(sandbox.Paths.TempDir, "few.json");
        File.WriteAllText(tooFew, JsonSerializer.Serialize(Synthetic.Benchmark(samples: 10), BenchmarkJson.Options));
        var tooFewResult = store.ImportFile(tooFew);
        Assert.False(tooFewResult.Success);
        Assert.True(tooFewResult.Errors.Any(e => e.Contains("minimum", StringComparison.OrdinalIgnoreCase)));
        Assert.True(File.Exists(tooFew));

        var newer = store.ImportText("""{"schemaVersion":99,"testId":"x"}""");
        Assert.False(newer.Success);
        Assert.True(newer.Errors.Any(e => e.Contains("newer", StringComparison.OrdinalIgnoreCase)));

        var broken = store.ImportText("{not json");
        Assert.False(broken.Success);

        var missing = store.ImportFile(Path.Combine(sandbox.Paths.TempDir, "nope.json"));
        Assert.False(missing.Success);

        var empty = store.ImportText("[1,2,3]");
        Assert.False(empty.Success);

        Assert.Equal(0, Directory.EnumerateFiles(sandbox.Paths.BenchmarksDir, "*", SearchOption.AllDirectories).Count());
    }

    [Fact]
    public static void BenchmarkStore_MigratesLegacyV0InMemory()
    {
        using var sandbox = new TestSandbox();
        var store = new BenchmarkStore(sandbox.Paths, sandbox.Guard, sandbox.Clock);
        var frames = string.Join(",", Enumerable.Repeat("10.0", 40));
        var legacy = $$"""
            {
              "test": "legacy-run-1",
              "build": "0.0.9",
              "scene": "compat-scene-v1",
              "timestamp": "2026-01-02T03:04:05Z",
              "width": 1920,
              "height": 1080,
              "cpu": "Old CPU",
              "gpu": "Old GPU",
              "driver": "1.0.0",
              "framesMs": [{{frames}}]
            }
            """;
        var result = store.ImportText(legacy, "legacy.json");
        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.NotNull(result.Record);
        Assert.Equal(1, result.Record!.SchemaVersion);
        Assert.Equal("legacy-run-1", result.Record.TestId);
        Assert.Equal("Old GPU", result.Record.Hardware.Gpu);
        Assert.Equal("1.0.0", result.Record.Driver.Version);
        Assert.Equal(40, result.Record.FrameTimesMs.Count);
        Assert.Equal(100.0, result.Record.Summary!.AverageFps, 1e-6);
        Assert.True(result.Warnings.Any(w => w.Contains("schema 0", StringComparison.OrdinalIgnoreCase)));
        Assert.True(BenchmarkValidator.Validate(result.Record).IsValid);
    }

    [Fact]
    public static void BenchmarkStore_LoadLibraryReportsUnreadableFiles()
    {
        using var sandbox = new TestSandbox();
        var store = new BenchmarkStore(sandbox.Paths, sandbox.Guard, sandbox.Clock);
        File.WriteAllText(Path.Combine(sandbox.Paths.BenchmarksDir, "broken.json"), "{not valid");
        File.WriteAllText(Path.Combine(sandbox.Paths.BenchmarksDir, "note.txt"), "ignored");
        var library = store.LoadLibrary();
        Assert.Equal(0, library.Records.Count);
        Assert.Equal(1, library.UnreadableFiles.Count);
        Assert.Contains("broken.json", library.UnreadableFiles[0]);
    }

    [Fact]
    public static void CsvExport_IsWellFormed()
    {
        var record = Synthetic.Benchmark(samples: 40, testId: "csv,\"quoted\"");
        var csv = BenchmarkStore.ToCsv(record);
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(41, lines.Length);
        Assert.Equal("index,frame_time_ms", lines[0].TrimEnd('\r'));
        Assert.Contains("39,10", lines[40]);

        var summary = BenchmarkStore.SummaryToCsv([record]);
        var summaryLines = summary.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, summaryLines.Length);
        Assert.True(summaryLines[0].StartsWith("test_id,timestamp_utc,", StringComparison.Ordinal));
        Assert.Contains("\"csv,\"\"quoted\"\"\"", summaryLines[1]);
        Assert.Contains("100", summaryLines[1]);
    }
}
