using CompatLab.Core.Models;

namespace CompatLab.Core.Benchmarks;

public static class FrameTimeAnalyzer
{
    public static FrameAnalysisResult Analyze(IReadOnlyList<double> frameTimesMs)
    {
        var issues = new List<string>();
        if (frameTimesMs is null || frameTimesMs.Count == 0)
            return new(false, null, ["No frame-time samples were provided."]);
        if (frameTimesMs.Count < BenchmarkSchema.MinimumSamples)
            issues.Add($"Only {frameTimesMs.Count} samples; at least {BenchmarkSchema.MinimumSamples} are required for a usable run.");
        if (frameTimesMs.Any(t => double.IsNaN(t) || double.IsInfinity(t) || t <= 0))
            return new(false, null, ["Frame times must be finite positive millisecond values."]);
        if (frameTimesMs.Count > 5_000_000)
            return new(false, null, ["Sample count exceeds the safety cap of 5,000,000."]);

        var sorted = frameTimesMs.OrderBy(t => t).ToArray();
        var n = sorted.Length;
        var mean = sorted.Average();
        var variance = sorted.Sum(t => (t - mean) * (t - mean)) / n;
        var p99 = NearestRank(sorted, 99.0);
        var p999 = NearestRank(sorted, 99.9);

        var summary = new FrameSummary
        {
            SampleCount = n,
            DurationSeconds = sorted.Sum() / 1000.0,
            AverageFps = 1000.0 / mean,
            AverageFrameTimeMs = mean,
            MinFrameTimeMs = sorted[0],
            MaxFrameTimeMs = sorted[^1],
            MedianFrameTimeMs = NearestRank(sorted, 50.0),
            P95FrameTimeMs = NearestRank(sorted, 95.0),
            P99FrameTimeMs = p99,
            P999FrameTimeMs = p999,
            OnePercentLowFps = 1000.0 / p99,
            ZeroPointOnePercentLowFps = 1000.0 / p999,
            FrameTimeVarianceMs2 = variance,
            FrameTimeStdDevMs = Math.Sqrt(variance),
        };

        if (n < 1000)
            issues.Add("Fewer than 1000 samples: the 0.1% low equals the single slowest frame.");
        return new(issues.Count == 0 || n >= BenchmarkSchema.MinimumSamples, summary, issues);
    }

    /// <summary>Nearest-rank percentile on an ascending sorted array. p in [0, 100].</summary>
    public static double NearestRank(IReadOnlyList<double> ascending, double percentile)
    {
        if (ascending.Count == 0) throw new ArgumentException("Empty sample set.", nameof(ascending));
        var p = Math.Clamp(percentile, 0.0, 100.0);
        if (p == 0.0) return ascending[0];
        var rank = (int)Math.Ceiling(p / 100.0 * ascending.Count);
        var index = Math.Clamp(rank - 1, 0, ascending.Count - 1);
        return ascending[index];
    }
}

public static class BenchmarkValidator
{
    public static BenchmarkValidationResult Validate(BenchmarkRecord? record)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        if (record is null)
            return new(false, ["Benchmark record is null."], warnings);

        if (record.SchemaVersion != BenchmarkSchema.CurrentVersion)
            errors.Add($"Unsupported benchmark schema version {record.SchemaVersion}; expected {BenchmarkSchema.CurrentVersion}.");
        if (string.IsNullOrWhiteSpace(record.TestId)) errors.Add("Test identity (testId) is required.");
        if (string.IsNullOrWhiteSpace(record.SceneId)) errors.Add("Scene identity (sceneId) is required.");
        if (string.IsNullOrWhiteSpace(record.SceneVersion)) errors.Add("Scene version is required.");
        if (record.Width <= 0 || record.Height <= 0) errors.Add("Resolution must be positive.");
        if (string.IsNullOrWhiteSpace(record.Backend)) errors.Add("Backend name is required.");
        if (record.Hardware is null || string.IsNullOrWhiteSpace(record.Hardware.Gpu)) errors.Add("GPU identity is required.");
        if (record.Driver is null || string.IsNullOrWhiteSpace(record.Driver.Version)) errors.Add("Driver version is required.");
        if (record.FrameTimesMs is null || record.FrameTimesMs.Count == 0)
        {
            errors.Add("Frame-time samples are missing.");
        }
        else
        {
            if (record.FrameTimesMs.Count < BenchmarkSchema.MinimumSamples)
                errors.Add($"Incomplete run: {record.FrameTimesMs.Count} samples is below the minimum of {BenchmarkSchema.MinimumSamples}.");
            if (record.FrameTimesMs.Any(t => double.IsNaN(t) || double.IsInfinity(t) || t <= 0))
                errors.Add("Frame-time samples contain non-positive or non-finite values.");
            if (record.FrameTimesMs.Count > 5_000_000)
                errors.Add("Frame-time sample count exceeds the safety cap.");
        }

        if (record.Validity is null)
        {
            warnings.Add("Validity flags missing; record treated as incomplete.");
        }
        else
        {
            if (!record.Validity.Complete) errors.Add("Run was marked incomplete by the collector.");
            if (record.Validity.BackgroundInterference) warnings.Add("Background interference was recorded; comparability may be reduced.");
            if (record.Validity.ThermalThrottlingSuspected) warnings.Add("Thermal throttling was suspected during the run.");
            if (record.Validity.SensorsMissing) warnings.Add("Sensor data was missing; only frame timing is authoritative.");
            if (record.VSync || record.FrameCapFps > 0)
                warnings.Add("Run used V-Sync or a frame cap; frame times may reflect the cap rather than render capacity.");
        }
        return new(errors.Count == 0, errors, warnings);
    }
}

public static class BottleneckClassifier
{
    public const double GpuBoundThresholdPercent = 85.0;
    public const double CpuBoundThresholdPercent = 80.0;
    public const double SaturationThresholdPercent = 70.0;
    public const double FrameLimitTolerance = 0.92;

    public static BottleneckAssessment Classify(BottleneckInput input)
    {
        var evidence = new List<string>();
        if (input.AverageGpuUtilizationPercent is null || input.AverageCpuUtilizationPercent is null)
        {
            return new(BottleneckCategory.Indeterminate, "None",
                "CPU or GPU utilization was not measured; classification would be a guess.", evidence);
        }

        var gpu = input.AverageGpuUtilizationPercent.Value;
        var cpu = input.AverageCpuUtilizationPercent.Value;
        if (double.IsNaN(gpu) || double.IsNaN(cpu) || gpu is < 0 or > 100 || cpu is < 0 or > 100)
        {
            return new(BottleneckCategory.Indeterminate, "None",
                "Utilization values are outside 0–100% and cannot be trusted.", evidence);
        }

        evidence.Add($"Average GPU utilization: {gpu:F1}%.");
        evidence.Add($"Average CPU utilization: {cpu:F1}%.");
        if (input.VsyncOrFrameCapFps is > 0)
        {
            evidence.Add($"Frame limiter target: {input.VsyncOrFrameCapFps.Value:F1} FPS.");
            var capFrameMs = 1000.0 / input.VsyncOrFrameCapFps.Value;
            if (input.AverageFrameTimeMs >= capFrameMs * FrameLimitTolerance)
            {
                return new(BottleneckCategory.FrameCapOrVsyncLimited, "High",
                    "Frame time is at the configured V-Sync or frame-cap limit, so this run does not reveal render capacity.",
                    evidence);
            }
        }

        if (input.ThermalThrottlingSuspected)
            return new(BottleneckCategory.Indeterminate, "Low",
                "Thermal throttling was suspected; utilization alone cannot attribute the bottleneck.", evidence);

        if (gpu >= GpuBoundThresholdPercent && gpu - cpu >= 10.0)
            return new(BottleneckCategory.GpuBound, "Medium",
                "GPU utilization is saturated while CPU utilization is materially lower.", evidence);
        if (cpu >= CpuBoundThresholdPercent && gpu < SaturationThresholdPercent)
            return new(BottleneckCategory.CpuBound, "Medium",
                "CPU utilization is high while GPU utilization is below saturation.", evidence);
        if (gpu < SaturationThresholdPercent && cpu < SaturationThresholdPercent)
            return new(BottleneckCategory.Balanced, "Low",
                "Neither CPU nor GPU is saturated; the workload may be waiting on synchronization, I/O, or a frame cap.", evidence);
        return new(BottleneckCategory.Balanced, "Low",
            "Utilization does not attribute the bottleneck clearly; repeated runs with controlled workload changes are needed.", evidence);
    }
}

public static class BenchmarkComparer
{
    public static BenchmarkComparisonResult Compare(BenchmarkRecord a, BenchmarkRecord b)
    {
        var blocking = new List<string>();
        var advisory = new List<string>();

        if (!string.Equals(a.SceneId, b.SceneId, StringComparison.Ordinal)) blocking.Add($"Different scene: '{a.SceneId}' vs '{b.SceneId}'.");
        if (!string.Equals(a.SceneVersion, b.SceneVersion, StringComparison.Ordinal)) blocking.Add($"Different scene version: {a.SceneVersion} vs {b.SceneVersion}.");
        if (a.Width != b.Width || a.Height != b.Height) blocking.Add($"Different resolution: {a.Width}x{a.Height} vs {b.Width}x{b.Height}.");
        if (a.VSync != b.VSync) blocking.Add("V-Sync setting differs.");
        if (a.FrameCapFps != b.FrameCapFps) blocking.Add($"Frame cap differs: {a.FrameCapFps} vs {b.FrameCapFps} FPS.");
        if (!string.Equals(a.Backend, b.Backend, StringComparison.OrdinalIgnoreCase)) blocking.Add($"Backend differs: {a.Backend} vs {b.Backend}.");
        if (!string.Equals(a.Hardware?.Gpu, b.Hardware?.Gpu, StringComparison.OrdinalIgnoreCase)) blocking.Add("GPU model differs.");
        if (!string.Equals(a.Driver?.Version, b.Driver?.Version, StringComparison.OrdinalIgnoreCase)) blocking.Add($"Driver version differs: {a.Driver?.Version} vs {b.Driver?.Version}.");
        if (a.Validity is { Complete: false } || b.Validity is { Complete: false }) blocking.Add("At least one run is marked incomplete.");
        if (a.Validity?.BackgroundInterference == true || b.Validity?.BackgroundInterference == true) advisory.Add("Background interference was recorded for at least one run.");
        if (a.Validity?.ThermalThrottlingSuspected == true || b.Validity?.ThermalThrottlingSuspected == true) advisory.Add("Thermal throttling was suspected in at least one run.");
        if (!string.Equals(a.Hardware?.Cpu, b.Hardware?.Cpu, StringComparison.OrdinalIgnoreCase)) advisory.Add("CPU model differs.");
        if (a.Hardware?.SystemMemoryBytes != b.Hardware?.SystemMemoryBytes) advisory.Add("System memory size differs.");

        var comparable = blocking.Count == 0 && a.Summary is not null && b.Summary is not null;
        var fpsDelta = comparable ? b.Summary!.AverageFps - a.Summary!.AverageFps : (double?)null;
        var lowDelta = comparable ? b.Summary!.OnePercentLowFps - a.Summary!.OnePercentLowFps : (double?)null;
        return new(comparable, blocking, advisory, fpsDelta, lowDelta);
    }
}
