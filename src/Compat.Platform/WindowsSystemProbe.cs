using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using CompatLab.Core.Capabilities;
using CompatLab.Core.Models;
using CompatLab.Platform.Native;
using Microsoft.Win32;

namespace CompatLab.Platform;

/// <summary>Read-only hardware/OS capability probe using documented APIs and registry metadata.</summary>
public sealed class WindowsSystemProbe : IPlatformProbe
{
    public const string ProbeVersion = "windows-probe/1.0";
    private readonly Func<bool> _testbedPresent;
    private static int _dpiInitialized;

    public WindowsSystemProbe(Func<bool>? testbedPresent = null)
    {
        _testbedPresent = testbedPresent ?? (() => false);
        if (Interlocked.Exchange(ref _dpiInitialized, 1) == 0)
        {
            try { NativeMethods.SetProcessDpiAwarenessContext(new IntPtr(-4)); }
            catch (Exception) { try { NativeMethods.SetProcessDPIAware(); } catch (Exception) { } }
        }
    }

    public HardwareSnapshot Collect()
    {
        var os = ReadOs();
        var cpu = ReadCpuName();
        var physical = ReadPhysicalCoreCount();
        var logical = Environment.ProcessorCount;
        var memory = ReadMemoryBytes();
        var gpus = ReadGpus(out var gpuDetail);
        var displays = DisplayProbe.Enumerate();
        var apis = GraphicsRuntimeProbe.Probe();
        var power = PowerProbe.Read();
        var sensors = new List<SensorReading>
        {
            new("power.ac", power.OnAcPower ? "1" : "0", "bool", DataSourceKind.Detected, "GetSystemPowerStatus AC line status."),
            new("gpu.temperature", "unavailable", "°C", DataSourceKind.Unavailable, "No documented OS API exposes GPU temperature without a vendor-specific interface; not fabricated."),
        };

        var snapshot = new HardwareSnapshot(
            DateTimeOffset.UtcNow,
            ProbeVersion,
            os.Caption,
            os.Version,
            RuntimeInformation.ProcessArchitecture.ToString(),
            cpu,
            physical,
            logical,
            memory,
            gpus,
            displays,
            apis,
            power,
            sensors,
            []);

        var capabilities = CapabilityEvaluator.Evaluate(snapshot, _testbedPresent()).ToList();
        if (gpuDetail.Length > 0)
        {
            capabilities.Add(new CapabilityResult("graphics.adapter_enumeration", "GPU adapter enumeration",
                gpus.Count > 0 ? FeatureStatus.Implemented : FeatureStatus.Unknown,
                gpus.Count > 0 ? "Adapters were enumerated via DXGI (fallback: display-class registry metadata)." : "Adapter enumeration failed.",
                gpuDetail));
        }
        return snapshot with { Capabilities = capabilities };
    }

    private static (string Caption, string Version) ReadOs()
    {
        var caption = "Windows";
        var version = Environment.OSVersion.Version.ToString();
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (key is not null)
            {
                var product = key.GetValue("ProductName") as string;
                var display = key.GetValue("DisplayVersion") as string;
                var build = key.GetValue("CurrentBuildNumber")?.ToString();
                var ubr = key.GetValue("UBR");
                if (!string.IsNullOrWhiteSpace(product))
                {
                    if (int.TryParse(build, out var b) && b >= 22000)
                        product = product.Replace("Windows 10", "Windows 11", StringComparison.OrdinalIgnoreCase);
                    caption = product;
                }
                version = $"10.0.{build ?? Environment.OSVersion.Version.Build.ToString()}{(ubr is null ? string.Empty : "." + ubr)}{(string.IsNullOrWhiteSpace(display) ? string.Empty : " (" + display + ")")}";
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Best effort only; keep Environment values.
        }
        return (caption, version);
    }

    private static string ReadCpuName()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            if (key?.GetValue("ProcessorNameString") is string name && !string.IsNullOrWhiteSpace(name))
                return Regex.Replace(name.Trim(), @"\s+", " ");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return "Unavailable";
    }

    private static int ReadPhysicalCoreCount()
    {
        try
        {
            uint length = 0;
            NativeMethods.GetLogicalProcessorInformationEx(0, IntPtr.Zero, ref length);
            if (length == 0) return 0;
            var buffer = Marshal.AllocHGlobal((int)length);
            try
            {
                if (!NativeMethods.GetLogicalProcessorInformationEx(0, buffer, ref length))
                    return 0;
                var count = 0;
                var offset = 0;
                while (offset + 8 <= length)
                {
                    var relationship = Marshal.ReadInt32(buffer, offset);
                    var size = Marshal.ReadInt32(buffer, offset + 4);
                    if (size <= 0) break;
                    if (relationship == 0) count++; // RelationProcessorCore
                    offset += size;
                }
                return count;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        catch (Exception) { return 0; }
    }

    private static ulong ReadMemoryBytes()
    {
        var status = new NativeMethods.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>() };
        return NativeMethods.GlobalMemoryStatusEx(ref status) ? status.ullTotalPhys : 0;
    }

    private static IReadOnlyList<GpuAdapterInfo> ReadGpus(out string detail)
    {
        if (DxgiProbe.TryEnumerate(out var dxgi, out var dxgiDetail) && dxgi.Count > 0)
        {
            var registryDrivers = ReadRegistryGpuDrivers();
            detail = dxgiDetail + " Driver versions resolved from display-class registry metadata where available.";
            return dxgi.Select(g =>
            {
                var driver = registryDrivers.FirstOrDefault(r =>
                    string.Equals(r.Name, g.Name, StringComparison.OrdinalIgnoreCase) ||
                    (r.VendorId == g.VendorId && r.DeviceId == g.DeviceId && r.DeviceId != 0))?.DriverVersion;
                return g with { DriverVersion = string.IsNullOrWhiteSpace(driver) ? "Unavailable" : driver };
            }).ToList();
        }

        var fallback = ReadRegistryGpuDrivers();
        detail = dxgiDetail + " Registry fallback used: " + fallback.Count + " display device(s).";
        return fallback;
    }

    private static List<GpuAdapterInfo> ReadRegistryGpuDrivers()
    {
        var list = new List<GpuAdapterInfo>();
        try
        {
            using var classKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (classKey is null) return list;
            var index = 0;
            foreach (var subName in classKey.GetSubKeyNames().Where(n => n.Length == 4 && n.All(char.IsDigit)).OrderBy(n => n, StringComparer.Ordinal))
            {
                using var sub = classKey.OpenSubKey(subName);
                if (sub is null) continue;
                var desc = sub.GetValue("DriverDesc") as string;
                if (string.IsNullOrWhiteSpace(desc)) continue;
                var driver = (sub.GetValue("DriverVersion") as string) ?? "Unavailable";
                var matching = (sub.GetValue("MatchingDeviceId") as string) ?? string.Empty;
                var vendor = ParseHexToken(matching, "ven_");
                var device = ParseHexToken(matching, "dev_");
                var memory = ReadMemoryValue(sub.GetValue("HardwareInformation.MemorySize"));
                var software = desc.Contains("Basic Display", StringComparison.OrdinalIgnoreCase) || desc.Contains("Remote Display", StringComparison.OrdinalIgnoreCase);
                list.Add(new GpuAdapterInfo(index, desc, vendor, device, driver, memory, software));
                index++;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return list;
    }

    private static uint ParseHexToken(string text, string token)
    {
        var i = text.IndexOf(token, StringComparison.OrdinalIgnoreCase);
        if (i < 0) return 0;
        var start = i + token.Length;
        var end = start;
        while (end < text.Length && Uri.IsHexDigit(text[end]) && end - start < 4) end++;
        return end - start == 4 && uint.TryParse(text[start..end], System.Globalization.NumberStyles.HexNumber, null, out var value) ? value : 0;
    }

    private static ulong ReadMemoryValue(object? value)
    {
        try
        {
            if (value is byte[] bytes)
            {
                if (bytes.Length >= 8) return BitConverter.ToUInt64(bytes, 0);
                if (bytes.Length >= 4) return BitConverter.ToUInt32(bytes, 0);
            }
            if (value is int i) return (uint)i;
            if (value is long l) return (ulong)l;
        }
        catch (Exception) { }
        return 0;
    }
}

public static class DisplayProbe
{
    public static IReadOnlyList<DisplayInfo> Enumerate()
    {
        var list = new List<DisplayInfo>();
        try
        {
            NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr monitor, IntPtr hdc, ref NativeMethods.RECT rect, IntPtr data) =>
            {
                var info = new NativeMethods.MONITORINFOEXW
                {
                    cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEXW>(),
                    szDevice = string.Empty,
                };
                if (!NativeMethods.GetMonitorInfo(monitor, ref info)) return true;
                var mode = new NativeMethods.DEVMODEW
                {
                    dmDeviceName = string.Empty,
                    dmFormName = string.Empty,
                    dmSize = (ushort)Marshal.SizeOf<NativeMethods.DEVMODEW>(),
                };
                uint width = 0, height = 0, refresh = 0;
                if (NativeMethods.EnumDisplaySettings(info.szDevice, -1, ref mode))
                {
                    width = mode.dmPelsWidth;
                    height = mode.dmPelsHeight;
                    refresh = mode.dmDisplayFrequency;
                }
                if (width == 0 || height == 0)
                {
                    width = (uint)Math.Max(0, info.rcMonitor.Right - info.rcMonitor.Left);
                    height = (uint)Math.Max(0, info.rcMonitor.Bottom - info.rcMonitor.Top);
                }
                uint dpi = 0;
                try
                {
                    if (NativeMethods.GetDpiForMonitor(monitor, 0, out var dpiX, out _) == 0) dpi = dpiX;
                }
                catch (Exception) { }
                list.Add(new DisplayInfo(info.szDevice, (int)width, (int)height, (int)refresh, dpi, (info.dwFlags & 1) != 0));
                return true;
            }, IntPtr.Zero);
        }
        catch (Exception) { }
        return list;
    }
}

public static class PowerProbe
{
    public static PowerStateInfo Read()
    {
        var onAc = false;
        int? battery = null;
        try
        {
            if (NativeMethods.GetSystemPowerStatus(out var status))
            {
                onAc = status.ACLineStatus == 1;
                battery = status.BatteryLifePercent == 255 ? null : status.BatteryLifePercent;
            }
        }
        catch (Exception) { }

        string? scheme = null;
        try
        {
            if (NativeMethods.PowerGetActiveScheme(IntPtr.Zero, out var guidPtr) == 0 && guidPtr != IntPtr.Zero)
            {
                var guid = Marshal.PtrToStructure<Guid>(guidPtr);
                NativeMethods.LocalFree(guidPtr);
                scheme = guid.ToString();
            }
        }
        catch (Exception) { }

        return new PowerStateInfo(onAc, battery, scheme,
            "OS power state only; GPU/CPU temperature and power draw are not exposed by documented OS APIs and are reported as unavailable.");
    }
}

public sealed class ProcessSampler
{
    private TimeSpan _lastCpu;
    private DateTime _lastUtc;
    private Process? _process;

    public void Attach(Process process)
    {
        _process = process;
        try { _lastCpu = process.TotalProcessorTime; } catch (Exception) { _lastCpu = TimeSpan.Zero; }
        _lastUtc = DateTime.UtcNow;
    }

    /// <summary>Process CPU usage normalized across all logical processors (0–100).</summary>
    public double? SampleProcessPercent()
    {
        if (_process is null) return null;
        try
        {
            var now = DateTime.UtcNow;
            var cpu = _process.TotalProcessorTime;
            var elapsed = (now - _lastUtc).TotalMilliseconds;
            var cpuDelta = (cpu - _lastCpu).TotalMilliseconds;
            _lastUtc = now;
            _lastCpu = cpu;
            if (elapsed <= 0) return null;
            return Math.Clamp(cpuDelta / (elapsed * Environment.ProcessorCount) * 100.0, 0, 100);
        }
        catch (Exception) { return null; }
    }
}
