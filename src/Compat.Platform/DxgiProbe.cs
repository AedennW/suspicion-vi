using System.Runtime.InteropServices;
using CompatLab.Core.Models;
using CompatLab.Platform.Native;

namespace CompatLab.Platform;

/// <summary>Read-only DXGI 1.1 adapter enumeration through documented COM interfaces.</summary>
internal static class DxgiProbe
{
    private const int DXGI_ERROR_NOT_FOUND = unchecked((int)0x887A0002);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DXGI_ADAPTER_DESC1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public UIntPtr DedicatedVideoMemory;
        public UIntPtr DedicatedSystemMemory;
        public UIntPtr SharedSystemMemory;
        public long AdapterLuid;
        public uint Flags;
    }

    [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIFactory1
    {
        // IDXGIObject
        [PreserveSig] int SetPrivateData(ref Guid name, uint dataSize, IntPtr data);
        [PreserveSig] int SetPrivateDataInterface(ref Guid name, IntPtr unknown);
        [PreserveSig] int GetPrivateData(ref Guid name, ref uint dataSize, IntPtr data);
        [PreserveSig] int GetParent(ref Guid riid, out IntPtr parent);
        // IDXGIFactory
        [PreserveSig] int EnumAdapters(uint adapter, out IntPtr adapterOut);
        [PreserveSig] int MakeWindowAssociation(IntPtr window, uint flags);
        [PreserveSig] int GetWindowAssociation(out IntPtr window);
        [PreserveSig] int CreateSwapChain(IntPtr device, IntPtr desc, out IntPtr swapChain);
        [PreserveSig] int CreateSoftwareAdapter(IntPtr module, out IntPtr adapterOut);
        // IDXGIFactory1
        [PreserveSig] int EnumAdapters1(uint adapter, out IDXGIAdapter1? adapterOut);
        [PreserveSig] int IsCurrent();
    }

    [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIAdapter1
    {
        // IDXGIObject
        [PreserveSig] int SetPrivateData(ref Guid name, uint dataSize, IntPtr data);
        [PreserveSig] int SetPrivateDataInterface(ref Guid name, IntPtr unknown);
        [PreserveSig] int GetPrivateData(ref Guid name, ref uint dataSize, IntPtr data);
        [PreserveSig] int GetParent(ref Guid riid, out IntPtr parent);
        // IDXGIAdapter
        [PreserveSig] int EnumOutputs(uint output, out IntPtr outputOut);
        [PreserveSig] int GetDesc(out IntPtr desc);
        [PreserveSig] int CheckInterfaceSupport(ref Guid interfaceName, out long umdVersion);
        // IDXGIAdapter1
        [PreserveSig] int GetDesc1(out DXGI_ADAPTER_DESC1 desc);
    }

    public static bool TryEnumerate(out IReadOnlyList<GpuAdapterInfo> adapters, out string detail)
    {
        var list = new List<GpuAdapterInfo>();
        detail = string.Empty;
        var factoryPtr = IntPtr.Zero;
        try
        {
            var iid = typeof(IDXGIFactory1).GUID;
            var hr = NativeMethods.CreateDXGIFactory1(ref iid, out factoryPtr);
            if (hr < 0 || factoryPtr == IntPtr.Zero)
            {
                detail = $"CreateDXGIFactory1 failed: 0x{hr:X8}";
                adapters = list;
                return false;
            }
            var factory = (IDXGIFactory1)Marshal.GetObjectForIUnknown(factoryPtr);
            for (uint i = 0; i < 32; i++)
            {
                IDXGIAdapter1? adapter;
                hr = factory.EnumAdapters1(i, out adapter);
                if (hr == DXGI_ERROR_NOT_FOUND) break;
                if (hr < 0 || adapter is null) { detail = $"EnumAdapters1({i}) failed: 0x{hr:X8}"; break; }
                if (adapter.GetDesc1(out var desc) >= 0)
                {
                    var name = (desc.Description ?? string.Empty).TrimEnd('\0');
                    list.Add(new GpuAdapterInfo(
                        (int)i,
                        string.IsNullOrWhiteSpace(name) ? "Unnamed adapter" : name,
                        desc.VendorId,
                        desc.DeviceId,
                        string.Empty,
                        (ulong)desc.DedicatedVideoMemory.ToUInt64(),
                        (desc.Flags & 2) != 0));
                }
                Marshal.ReleaseComObject(adapter);
            }
            detail = list.Count == 0 ? "DXGI returned no adapters." : $"DXGI enumerated {list.Count} adapter(s).";
            adapters = list;
            return list.Count > 0;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or EntryPointNotFoundException or DllNotFoundException)
        {
            detail = "DXGI enumeration failed: " + ex.Message;
            adapters = list;
            return false;
        }
        finally
        {
            if (factoryPtr != IntPtr.Zero) Marshal.Release(factoryPtr);
        }
    }
}

internal static class GraphicsRuntimeProbe
{
    private const int D3D_FEATURE_LEVEL_12_1 = 0xC100;
    private const int D3D_FEATURE_LEVEL_12_0 = 0xC000;
    private const int D3D_FEATURE_LEVEL_11_0 = 0xB000;
    private const int DXGI_ERROR_SDK_COMPONENT_MISSING = unchecked((int)0x887A002D);

    public static GraphicsApiInfo Probe()
    {
        var d3d12Dll = Path.Combine(Environment.SystemDirectory, "d3d12.dll");
        var d3d12Present = File.Exists(d3d12Dll);
        bool? created = null;
        var detail = "D3D12 runtime DLL not present.";

        if (d3d12Present)
        {
            created = false;
            foreach (var (level, name) in new[] { (D3D_FEATURE_LEVEL_12_1, "12_1"), (D3D_FEATURE_LEVEL_12_0, "12_0"), (D3D_FEATURE_LEVEL_11_0, "11_0") })
            {
                var iid = NativeMethods.IID_ID3D12Device;
                var hr = 0;
                var device = IntPtr.Zero;
                try
                {
                    hr = NativeMethods.D3D12CreateDevice(IntPtr.Zero, level, ref iid, out device);
                }
                catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
                {
                    detail = "D3D12 probe could not load entry point: " + ex.Message;
                    break;
                }
                if (hr == 0 && device != IntPtr.Zero)
                {
                    Marshal.Release(device);
                    created = true;
                    detail = $"Default adapter accepted D3D12 feature level {name} (D3D12CreateDevice HRESULT 0x{hr:X8}).";
                    return new GraphicsApiInfo(true, name, true, detail, VulkanLoaderPresent(), VulkanDetail(), File.Exists(Path.Combine(Environment.SystemDirectory, "dxgi.dll")), File.Exists(Path.Combine(Environment.SystemDirectory, "d3d11.dll")));
                }
                if (hr != unchecked((int)0x887A0004)) // DXGI_ERROR_UNSUPPORTED; other errors are not feature-level progress.
                {
                    detail = $"D3D12CreateDevice with feature level {name} returned 0x{hr:X8} ({DescribeHr(hr)}).";
                    break;
                }
                detail = $"D3D12 device creation rejected feature levels through {name} (last HRESULT 0x{hr:X8} DXGI_ERROR_UNSUPPORTED).";
            }
        }

        return new GraphicsApiInfo(
            d3d12Present,
            "none",
            created,
            detail,
            VulkanLoaderPresent(),
            VulkanDetail(),
            File.Exists(Path.Combine(Environment.SystemDirectory, "dxgi.dll")),
            File.Exists(Path.Combine(Environment.SystemDirectory, "d3d11.dll")));
    }

    private static bool VulkanLoaderPresent()
    {
        try { return NativeLibrary.TryLoad("vulkan-1.dll", out _) || File.Exists(Path.Combine(Environment.SystemDirectory, "vulkan-1.dll")); }
        catch (Exception) { return false; }
    }

    private static string VulkanDetail() => VulkanLoaderPresent()
        ? "vulkan-1.dll loader is present; no Vulkan device enumeration was performed."
        : "vulkan-1.dll loader not found.";

    private static string DescribeHr(int hr) => hr switch
    {
        DXGI_ERROR_SDK_COMPONENT_MISSING => "DXGI_ERROR_SDK_COMPONENT_MISSING",
        unchecked((int)0x8007000E) => "E_OUTOFMEMORY",
        unchecked((int)0x887A0004) => "DXGI_ERROR_UNSUPPORTED",
        unchecked((int)0x887A0005) => "DXGI_ERROR_DEVICE_REMOVED",
        _ => "unknown HRESULT",
    };
}
