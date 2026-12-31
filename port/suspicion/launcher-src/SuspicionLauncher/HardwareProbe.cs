using System.Text.Json;
using CompatLab.Core.Models;
using CompatLab.Platform;

namespace Suspicion.Launcher;

/// <summary>Live hardware facts for the launcher's hardware panel and --gpu.</summary>
public sealed record HardwareReport(
    string Os,
    string OsVersion,
    string Cpu,
    int PhysicalCores,
    int LogicalProcessors,
    ulong RamMb,
    string GpuName,
    ulong VramMb,
    string GpuDriver,
    string D3D12,
    IReadOnlyList<string> Displays,
    string ProfileNote)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);
}

public static class HardwareProbe
{
    public const string ReferenceProfileNote =
        "Built and tuned mainly around an RTX 5060 8 GB, Intel Core Ultra 5 225F, 16 GB RAM and Windows 11. " +
        "It runs on other hardware too; the 30 fps Fidelity 30 result is tuned for that reference build.";

    public static HardwareReport Collect()
    {
        var snapshot = new WindowsSystemProbe().Collect();
        return FromSnapshot(snapshot);
    }

    public static HardwareReport FromSnapshot(HardwareSnapshot snapshot)
    {
        var gpus = snapshot.Gpus.Where(g => !g.IsSoftware).OrderByDescending(g => g.DedicatedVideoMemoryBytes).ToList();
        var gpu = gpus.FirstOrDefault() ?? snapshot.Gpus.FirstOrDefault();
        var ramMb = snapshot.TotalMemoryBytes / (1024UL * 1024UL);
        var vramMb = gpu is null ? 0 : gpu.DedicatedVideoMemoryBytes / (1024UL * 1024UL);
        var gpuName = gpu?.Name ?? "Unavailable";
        var displays = snapshot.Displays
            .Select(d => $"{d.Width}x{d.Height}@{d.RefreshRateHz}Hz{(d.IsPrimary ? " (primary)" : string.Empty)}")
            .ToList();

        return new HardwareReport(
            snapshot.OsCaption,
            snapshot.OsVersion,
            snapshot.CpuName,
            snapshot.PhysicalCores,
            snapshot.LogicalProcessors,
            ramMb,
            gpuName,
            vramMb,
            gpu?.DriverVersion ?? string.Empty,
            snapshot.GraphicsApis.D3D12Detail,
            displays,
            ReferenceProfileNote);
    }

    /// <summary>Total physical RAM in MB without the full device probe (used for the large-pages decision).</summary>
    public static ulong TotalRamMb()
    {
        var status = new MemoryStatusEx { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MemoryStatusEx>() };
        return GlobalMemoryStatusEx(ref status) ? status.ullTotalPhys / (1024UL * 1024UL) : 0;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
}
