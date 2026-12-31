namespace CompatLab.Core.Models;

public sealed record GpuAdapterInfo(
    int Index,
    string Name,
    uint VendorId,
    uint DeviceId,
    string DriverVersion,
    ulong DedicatedVideoMemoryBytes,
    bool IsSoftware,
    string? PnpStatus = null);

public sealed record DisplayInfo(
    string DeviceName,
    int Width,
    int Height,
    int RefreshRateHz,
    uint Dpi,
    bool IsPrimary);

public sealed record GraphicsApiInfo(
    bool D3D12RuntimeAvailable,
    string D3D12FeatureLevelTested,
    bool? D3D12DeviceCreated,
    string D3D12Detail,
    bool VulkanLoaderPresent,
    string VulkanDetail,
    bool DxgiPresent,
    bool D3D11RuntimePresent);

public sealed record PowerStateInfo(
    bool OnAcPower,
    int? BatteryPercent,
    string? PowerScheme,
    string ThermalNote);

public sealed record SensorReading(
    string Name,
    string Value,
    string Unit,
    DataSourceKind Source,
    string Note);

public sealed record HardwareSnapshot(
    DateTimeOffset CapturedUtc,
    string ProbeVersion,
    string OsCaption,
    string OsVersion,
    string Architecture,
    string CpuName,
    int PhysicalCores,
    int LogicalProcessors,
    ulong TotalMemoryBytes,
    IReadOnlyList<GpuAdapterInfo> Gpus,
    IReadOnlyList<DisplayInfo> Displays,
    GraphicsApiInfo GraphicsApis,
    PowerStateInfo Power,
    IReadOnlyList<SensorReading> Sensors,
    IReadOnlyList<CapabilityResult> Capabilities);

public interface IPlatformProbe
{
    HardwareSnapshot Collect();
}

public interface ISystemClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemClock : ISystemClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
