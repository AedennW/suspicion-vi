using System.Diagnostics;
using CompatLab.Core.Capabilities;
using CompatLab.Core.Models;
using CompatLab.Platform;

namespace CompatLab.Tests;

public static class PlatformTests
{
    [Fact]
    public static void WindowsProbe_CollectsCompleteHardwareSnapshot()
    {
        var probe = new WindowsSystemProbe(() => false);
        var before = DateTimeOffset.UtcNow.AddSeconds(-5);
        var hw = probe.Collect();
        var after = DateTimeOffset.UtcNow.AddSeconds(5);

        Assert.Equal(WindowsSystemProbe.ProbeVersion, hw.ProbeVersion);
        Assert.True(hw.CapturedUtc >= before && hw.CapturedUtc <= after);
        Assert.Contains("Windows", hw.OsCaption, StringComparison.OrdinalIgnoreCase);
        Assert.True(hw.OsVersion.StartsWith("10.0.", StringComparison.Ordinal), hw.OsVersion);
        Assert.Equal("X64", hw.Architecture);
        Assert.False(string.IsNullOrWhiteSpace(hw.CpuName));
        Assert.True(hw.PhysicalCores >= 1);
        Assert.True(hw.LogicalProcessors >= hw.PhysicalCores);
        Assert.True(hw.LogicalProcessors <= 1024);
        Assert.True(hw.TotalMemoryBytes > 4UL * 1024 * 1024 * 1024);
        Assert.True(hw.Gpus.Count >= 1);
        Assert.Contains(hw.Gpus, g => !g.IsSoftware);
        Assert.All(hw.Gpus, g =>
        {
            Assert.False(string.IsNullOrWhiteSpace(g.Name));
            Assert.True(g.VendorId != 0 || g.IsSoftware);
        });
        Assert.True(hw.Displays.Count >= 1);
        var primary = hw.Displays.FirstOrDefault(d => d.IsPrimary);
        Assert.NotNull(primary);
        Assert.True(primary!.Width > 0 && primary.Height > 0 && primary.RefreshRateHz > 0 && primary.Dpi >= 48);
        Assert.False(string.IsNullOrWhiteSpace(primary.DeviceName));

        Assert.True(hw.GraphicsApis.D3D12RuntimeAvailable);
        Assert.True(hw.GraphicsApis.D3D12DeviceCreated, hw.GraphicsApis.D3D12Detail);
        Assert.Contains("D3D12CreateDevice HRESULT 0x00000000", hw.GraphicsApis.D3D12Detail);
        Assert.Contains("feature level 12_", hw.GraphicsApis.D3D12Detail);
        Assert.False(string.IsNullOrWhiteSpace(hw.GraphicsApis.D3D12FeatureLevelTested));
        Assert.True(hw.GraphicsApis.DxgiPresent);
        Assert.True(hw.GraphicsApis.D3D11RuntimePresent);
        Assert.False(string.IsNullOrWhiteSpace(hw.GraphicsApis.VulkanDetail));
        Assert.Contains("Vulkan", hw.GraphicsApis.VulkanDetail, StringComparison.OrdinalIgnoreCase);

        Assert.False(string.IsNullOrWhiteSpace(hw.Power.ThermalNote));
        Assert.Contains(hw.Sensors, s => s.Name == "gpu.temperature");
        var gpuTemp = hw.Sensors.Single(s => s.Name == "gpu.temperature");
        Assert.Equal("unavailable", gpuTemp.Value);
        Assert.Equal(DataSourceKind.Unavailable, gpuTemp.Source);
        Assert.Contains("not fabricated", gpuTemp.Note, StringComparison.OrdinalIgnoreCase);
        Assert.All(hw.Sensors.Where(s => s.Source == DataSourceKind.Unavailable), s => Assert.Equal("unavailable", s.Value));

        Assert.True(hw.Capabilities.Count >= 13);
        var d3d = hw.Capabilities.Single(c => c.Id == "graphics.d3d12");
        Assert.Equal(FeatureStatus.Implemented, d3d.Status);
        Assert.Contains(hw.Capabilities, c => c.Id == "graphics.adapter_enumeration" && c.Status == FeatureStatus.Implemented);
        Assert.All(hw.Capabilities, c =>
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Summary));
            Assert.False(string.IsNullOrWhiteSpace(c.Evidence));
        });
    }

    [Fact]
    public static void TargetMachine_MatchesDeclaredResearchHardware()
    {
        var hw = new WindowsSystemProbe(() => false).Collect();
        // Declared research machine is Windows 11 on a Core Ultra 5 225F; other hosts (CI runners,
        // developer PCs) cannot satisfy the hardware fingerprint and skip instead of failing.
        var onResearchHost = hw.OsCaption.Contains("Windows 11", StringComparison.OrdinalIgnoreCase)
            && hw.CpuName.Contains("Ultra 5 225F", StringComparison.OrdinalIgnoreCase);
        if (!onResearchHost)
        {
            throw new SkipException(
                $"host is '{hw.OsCaption}' / '{hw.CpuName}', not the declared Windows 11 + Core Ultra 5 225F research machine.");
        }

        Assert.Contains("Windows 11", hw.OsCaption, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Ultra 5 225F", hw.CpuName, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(10, hw.PhysicalCores);
        Assert.Equal(10, hw.LogicalProcessors);
        var gib = hw.TotalMemoryBytes / (1024.0 * 1024.0 * 1024.0);
        Assert.True(gib >= 12.0 && gib <= 20.0, $"Installed RAM reported as {gib:F1} GiB; target is 16 GB.");

        var rtx = hw.Gpus.FirstOrDefault(g => !g.IsSoftware && g.Name.Contains("RTX 5060", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(rtx);
        Assert.Equal(0x10DEu, rtx!.VendorId);
        Assert.True(rtx.DedicatedVideoMemoryBytes > 4UL * 1024 * 1024 * 1024);
        Assert.True(rtx.DriverVersion != "Unavailable" && rtx.DriverVersion.Length > 0, "NVIDIA driver version was not resolved.");
        Assert.Contains('.', rtx.DriverVersion);

        var primary = hw.Displays.Single(d => d.IsPrimary);
        Assert.Equal(1920, primary.Width);
        Assert.Equal(1080, primary.Height);
        Assert.Equal(240, primary.RefreshRateHz);
    }

    [Fact]
    public static void WindowsProbe_UsesInjectedTestbedPresenceForCapabilityGate()
    {
        var absent = new WindowsSystemProbe(() => false).Collect();
        var present = new WindowsSystemProbe(() => true).Collect();
        Assert.Equal(FeatureStatus.Unsupported, absent.Capabilities.Single(c => c.Id == "graphics.d3d12.testbed").Status);
        Assert.Equal(FeatureStatus.Experimental, present.Capabilities.Single(c => c.Id == "graphics.d3d12.testbed").Status);
        Assert.Equal(FeatureStatus.Unsupported, absent.Capabilities.Single(c => c.Id == "graphics.framegen").Status);
        Assert.Equal(FeatureStatus.Unsupported, present.Capabilities.Single(c => c.Id == "graphics.upscaling").Status);
    }

    [Fact]
    public static void DisplayPowerAndProcessSamplers_ReturnBoundedValues()
    {
        var displays = DisplayProbe.Enumerate();
        Assert.True(displays.Count >= 1);
        Assert.All(displays, d =>
        {
            Assert.True(d.Width > 0 && d.Height > 0 && d.RefreshRateHz > 0);
            Assert.True(d.Dpi >= 48 && d.Dpi <= 1000);
        });

        var power = PowerProbe.Read();
        Assert.False(string.IsNullOrWhiteSpace(power.ThermalNote));
        Assert.True(power.BatteryPercent is null or (>= 0 and <= 100));

        using var self = Process.GetCurrentProcess();
        var sampler = new ProcessSampler();
        Assert.Null(sampler.SampleProcessPercent());
        sampler.Attach(self);
        Thread.Sleep(80);
        var sample = sampler.SampleProcessPercent();
        Assert.NotNull(sample);
        Assert.True(sample!.Value is >= 0.0 and <= 100.0, $"Unexpected CPU sample {sample}");
        sampler.Attach(null!);
    }

    [Fact]
    public static void ProcessSampler_HandlesDisposedProcessGracefully()
    {
        var temp = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit 0") { UseShellExecute = false, CreateNoWindow = true });
        Assert.NotNull(temp);
        var sampler = new ProcessSampler();
        sampler.Attach(temp!);
        temp!.WaitForExit(5000);
        var sample = sampler.SampleProcessPercent();
        Assert.True(sample is null or (>= 0.0 and <= 100.0));
        temp.Dispose();
    }

    [Fact]
    public static void ProcessSampler_HandlesNullAttach()
    {
        var sampler = new ProcessSampler();
        sampler.Attach(null!);
        Assert.Null(sampler.SampleProcessPercent());
    }

    [Fact]
    public static void TestbedLocator_PointsAtArtifactsBin()
    {
        using var sandbox = new TestSandbox();
        var expected = Path.Combine(sandbox.Root, "artifacts", "bin", "Compat.GraphicsTestbed.exe");
        Assert.Equal(expected, TestbedLocator.ResolvePath(sandbox.Root));
        Assert.False(TestbedLocator.Exists(sandbox.Root));
        Directory.CreateDirectory(Path.GetDirectoryName(expected)!);
        File.WriteAllBytes(expected, [0x4D, 0x5A]);
        Assert.True(TestbedLocator.Exists(sandbox.Root));
        Assert.Equal(TestbedLocator.RelativePath, Path.Combine("artifacts", "bin", "Compat.GraphicsTestbed.exe"));
    }
}
