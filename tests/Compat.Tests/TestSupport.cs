using CompatLab.Core.Benchmarks;
using CompatLab.Core.Logging;
using CompatLab.Core.Models;
using CompatLab.Core.Workspace;

namespace CompatLab.Tests;

public sealed class FixedClock : ISystemClock
{
    public FixedClock(DateTimeOffset now) => UtcNow = now;
    public DateTimeOffset UtcNow { get; set; }
}

/// <summary>Disposable isolated workspace under &lt;repo&gt;/temp/test-* so tests never touch real project state.</summary>
public sealed class TestSandbox : IDisposable
{
    public TestSandbox()
    {
        var repo = FindRepoRoot();
        var dir = Path.Combine(repo, "temp", "test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        Paths = WorkspacePaths.FromRoot(dir);
        Guard = new PathGuard(dir);
        var result = WorkspaceBootstrap.Ensure(Paths, Guard);
        if (!result.Success)
            throw new InvalidOperationException("Test sandbox bootstrap failed: " + result.Error);
    }

    public WorkspacePaths Paths { get; }
    public PathGuard Guard { get; }
    public FixedClock Clock { get; } = new(new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero));
    public string Root => Paths.Root;

    public StructuredLogger CreateLogger(LogRotationOptions? options = null, string baseName = "app", Func<string, string>? redactor = null) =>
        new(Paths.LogsDir, options ?? new LogRotationOptions(), redactor ?? Guard.RedactPath, baseName);

    public string SubDir(string relative)
    {
        var path = Path.Combine(Root, relative);
        Directory.CreateDirectory(path);
        return path;
    }

    public void Dispose()
    {
        try
        {
            if (!Directory.Exists(Root)) return;
            foreach (var file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
            {
                try { File.SetAttributes(file, FileAttributes.Normal); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            Directory.Delete(Root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort cleanup of our own sandbox.
        }
    }

    public static string FindRepoRoot()
    {
        var env = Environment.GetEnvironmentVariable("COMPATLAB_REPO_ROOT");
        if (!string.IsNullOrWhiteSpace(env) && IsRepoRoot(env)) return Path.GetFullPath(env);
        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                if (IsRepoRoot(dir.FullName)) return dir.FullName;
                dir = dir.Parent;
            }
        }
        throw new InvalidOperationException("Repository root not found. Set COMPATLAB_REPO_ROOT to the CompatLab workspace.");
    }

    private static bool IsRepoRoot(string dir) =>
        File.Exists(Path.Combine(dir, WorkspacePaths.MarkerFileName)) && Directory.Exists(Path.Combine(dir, "src"));
}

public static class Synthetic
{
    public const string GpuName = "Test GPU RTX 0000";
    public const string DriverVersion = "32.0.00.0001";

    public static HardwareSnapshot Hardware(bool d3d12Runtime = true, bool? d3d12Device = true, int displays = 1, int gpus = 1, bool includeSoftwareAdapter = false)
    {
        var gpuList = new List<GpuAdapterInfo>();
        for (var i = 0; i < gpus; i++)
            gpuList.Add(new GpuAdapterInfo(i, GpuName, 0x10DE, 0x0001, DriverVersion, 8UL * 1024 * 1024 * 1024, false));
        if (includeSoftwareAdapter)
            gpuList.Add(new GpuAdapterInfo(gpuList.Count, "Microsoft Basic Render Driver", 0x1414, 0x008C, "Unavailable", 0, true));
        var displayList = new List<DisplayInfo>();
        for (var i = 0; i < displays; i++)
            displayList.Add(new DisplayInfo($"\\\\.\\DISPLAY{i + 1}", 1920, 1080, 240, 96, i == 0));
        var api = new GraphicsApiInfo(
            d3d12Runtime,
            "12_1",
            d3d12Device,
            d3d12Device == true ? "Default adapter accepted D3D12 feature level 12_1." : "Device creation was not confirmed.",
            true,
            "vulkan-1.dll loader is present; no Vulkan device enumeration was performed.",
            true,
            true);
        return new HardwareSnapshot(
            new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero),
            "test-probe/1.0",
            "Windows 11 Test",
            "10.0.26300",
            "x64",
            "Test CPU Ultra 5",
            10,
            10,
            16UL * 1024 * 1024 * 1024,
            gpuList,
            displayList,
            api,
            new PowerStateInfo(true, null, null, "OS power state only; temperatures are unavailable."),
            [],
            []);
    }

    public static BenchmarkRecord Benchmark(int samples = 120, double frameMs = 10.0, string testId = "synthetic-run", DateTimeOffset? timestamp = null)
    {
        var record = new BenchmarkRecord
        {
            SchemaVersion = BenchmarkSchema.CurrentVersion,
            TestId = testId,
            BuildVersion = "0.1.0",
            SceneId = BenchmarkSchema.SceneId,
            SceneVersion = BenchmarkSchema.SceneVersion,
            TimestampUtc = timestamp ?? new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero),
            Width = 1920,
            Height = 1080,
            VSync = false,
            FrameCapFps = 0,
            Backend = "d3d12",
            Hardware = new HardwareSummary
            {
                Cpu = "Test CPU Ultra 5",
                LogicalProcessors = 10,
                Gpu = GpuName,
                GpuDriver = DriverVersion,
                SystemMemoryBytes = 16UL * 1024 * 1024 * 1024,
            },
            Driver = new DriverSummary { Version = DriverVersion, Backend = "d3d12" },
            FrameTimesMs = Enumerable.Repeat(frameMs, samples).ToList(),
            Validity = new BenchmarkValidity { Complete = true, SensorsMissing = true },
            Environment = new EnvironmentObservations { ProbeVersion = "test-probe/1.0" },
        };
        record.Summary = FrameTimeAnalyzer.Analyze(record.FrameTimesMs).Summary;
        return record;
    }
}
