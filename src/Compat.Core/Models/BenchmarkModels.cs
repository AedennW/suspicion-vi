using System.Text.Json;
using System.Text.Json.Serialization;

namespace CompatLab.Core.Models;

public static class BenchmarkSchema
{
    public const int CurrentVersion = 1;
    public const int MinimumSamples = 30;
    public const string SceneId = "compat-scene-v1";
    public const string SceneVersion = "1";
}

public sealed class BenchmarkRecord
{
    public int SchemaVersion { get; set; } = BenchmarkSchema.CurrentVersion;
    public string TestId { get; set; } = string.Empty;
    public string BuildVersion { get; set; } = string.Empty;
    public string SceneId { get; set; } = BenchmarkSchema.SceneId;
    public string SceneVersion { get; set; } = BenchmarkSchema.SceneVersion;
    public DateTimeOffset TimestampUtc { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool VSync { get; set; }
    public int FrameCapFps { get; set; }
    public string Backend { get; set; } = "d3d12";
    public HardwareSummary Hardware { get; set; } = new();
    public DriverSummary Driver { get; set; } = new();
    public List<double> FrameTimesMs { get; set; } = [];
    public FrameSummary? Summary { get; set; }
    public BenchmarkValidity Validity { get; set; } = new();
    public EnvironmentObservations Environment { get; set; } = new();

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class HardwareSummary
{
    public string Cpu { get; set; } = string.Empty;
    public int LogicalProcessors { get; set; }
    public string Gpu { get; set; } = string.Empty;
    public string GpuDriver { get; set; } = string.Empty;
    public ulong SystemMemoryBytes { get; set; }
}

public sealed class DriverSummary
{
    public string Version { get; set; } = string.Empty;
    public string Backend { get; set; } = "d3d12";
}

public sealed class BenchmarkValidity
{
    public bool Complete { get; set; } = true;
    public bool BackgroundInterference { get; set; }
    public bool ThermalThrottlingSuspected { get; set; }
    public bool SensorsMissing { get; set; } = true;
    public bool VsyncDisabledDuringTiming { get; set; }
    public List<string> Warnings { get; set; } = [];
}

public sealed class EnvironmentObservations
{
    public string PowerState { get; set; } = "Unknown";
    public string ThermalNote { get; set; } = "Temperature sensors unavailable without a supported vendor interface.";
    public double? AverageCpuUtilizationPercent { get; set; }
    public double? AverageGpuUtilizationPercent { get; set; }
    public double? PeakGpuTemperatureC { get; set; }
    public string ProbeVersion { get; set; } = string.Empty;
    public List<string> Notes { get; set; } = [];
}

/// <summary>
/// Computed latency statistics. Frame times are milliseconds. "1% low FPS" is 1000 / P99 frame time;
/// "0.1% low FPS" is 1000 / P99.9 frame time (nearest-rank). A single average can hide stutter.
/// </summary>
public sealed class FrameSummary
{
    public int SampleCount { get; set; }
    public double DurationSeconds { get; set; }
    public double AverageFps { get; set; }
    public double AverageFrameTimeMs { get; set; }
    public double MinFrameTimeMs { get; set; }
    public double MaxFrameTimeMs { get; set; }
    public double MedianFrameTimeMs { get; set; }
    public double P95FrameTimeMs { get; set; }
    public double P99FrameTimeMs { get; set; }
    public double P999FrameTimeMs { get; set; }
    public double OnePercentLowFps { get; set; }
    public double ZeroPointOnePercentLowFps { get; set; }
    public double FrameTimeVarianceMs2 { get; set; }
    public double FrameTimeStdDevMs { get; set; }
    public string Method { get; set; } = "nearest-rank percentiles; 1% low = 1000/P99 frame time; 0.1% low = 1000/P99.9 frame time";
}

public sealed record FrameAnalysisResult(bool Valid, FrameSummary? Summary, IReadOnlyList<string> Issues);

public enum BottleneckCategory
{
    GpuBound,
    CpuBound,
    FrameCapOrVsyncLimited,
    Balanced,
    Indeterminate,
}

public sealed record BottleneckInput(
    double? AverageGpuUtilizationPercent,
    double? AverageCpuUtilizationPercent,
    double AverageFrameTimeMs,
    double? VsyncOrFrameCapFps,
    bool ThermalThrottlingSuspected = false);

public sealed record BottleneckAssessment(
    BottleneckCategory Category,
    string Confidence,
    string Explanation,
    IReadOnlyList<string> Evidence);

public sealed record BenchmarkValidationResult(bool IsValid, IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings);

public sealed record BenchmarkComparisonResult(
    bool IsComparable,
    IReadOnlyList<string> BlockingDifferences,
    IReadOnlyList<string> AdvisoryDifferences,
    double? AverageFpsDelta,
    double? OnePercentLowDelta);

public sealed class BenchmarkComparabilityException : Exception
{
    public BenchmarkComparabilityException(string message) : base(message) { }
}
