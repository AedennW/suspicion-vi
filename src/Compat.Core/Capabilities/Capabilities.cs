using CompatLab.Core.Models;

namespace CompatLab.Core.Capabilities;

public sealed record FrameGenerationModeInfo(string Mode, FeatureStatus Status, string Explanation, bool ExposedInUi);

/// <summary>
/// Truthful policy for frame generation. Generated frames are never labelled native and no mode is
/// exposed without a validated, licensed API path. Name-based GPU inference is explicitly forbidden.
/// </summary>
public static class FrameGenerationPolicy
{
    public static IReadOnlyList<FrameGenerationModeInfo> Modes { get; } =
    [
        new("off", FeatureStatus.Implemented, "Native frames only; no generated frames.", true),
        new("2x", FeatureStatus.Unsupported, "No licensed frame-generation SDK integration is implemented or validated in this build.", false),
        new("3x", FeatureStatus.Unsupported, "No licensed frame-generation SDK integration is implemented or validated in this build.", false),
        new("4x", FeatureStatus.Unsupported, "4x is an aspirational research question, not a deliverable. No supported API path has been demonstrated.", false),
    ];

    public static bool IsExposed(string mode) => Modes.Any(m => string.Equals(m.Mode, mode, StringComparison.OrdinalIgnoreCase) && m.ExposedInUi);

    public static string FrameAccountingLabel(string mode) =>
        string.Equals(mode, "off", StringComparison.OrdinalIgnoreCase) ? "native frames" : "generated/displayed frames (unsupported)";
}

public static class UpscalePolicy
{
    public static readonly IReadOnlyList<(string Mode, FeatureStatus Status, string Explanation)> Modes =
    [
        ("native", FeatureStatus.Implemented, "Native resolution rendering in the original D3D12 testbed scene."),
        ("dlss", FeatureStatus.Unsupported, "No licensed NVIDIA SDK integration is present; hardware name is not proof of runtime support."),
        ("fsr", FeatureStatus.Unsupported, "No licensed AMD SDK integration is present."),
        ("xess", FeatureStatus.Unsupported, "No licensed Intel SDK integration is present."),
    ];
}

public static class CapabilityEvaluator
{
    public const string TestbedRelativePath = @"artifacts\bin\Compat.GraphicsTestbed.exe";

    public static IReadOnlyList<CapabilityResult> Evaluate(HardwareSnapshot snapshot, bool testbedBinaryPresent, string testbedPathLabel = "artifacts/bin/Compat.GraphicsTestbed.exe")
    {
        var list = new List<CapabilityResult>();
        var api = snapshot.GraphicsApis;

        list.Add(new("os.windows", "Windows platform", FeatureStatus.Implemented,
            "Windows x64 launcher and tooling are the only supported platform.",
            $"{snapshot.OsCaption} {snapshot.OsVersion} {snapshot.Architecture}"));

        list.Add(new("display.enumeration", "Display and DPI enumeration",
            snapshot.Displays.Count > 0 ? FeatureStatus.Implemented : FeatureStatus.Unknown,
            snapshot.Displays.Count > 0 ? "Active displays, resolution, refresh rate, and DPI were read through documented Win32 APIs." : "No display was reported; enumeration returned no data.",
            snapshot.Displays.Count > 0 ? string.Join("; ", snapshot.Displays.Select(d => $"{d.DeviceName}: {d.Width}x{d.Height}@{d.RefreshRateHz}Hz dpi={d.Dpi}")) : "no displays"));

        list.Add(new("graphics.d3d12", "Direct3D 12 device creation",
            api.D3D12DeviceCreated == true ? FeatureStatus.Implemented : api.D3D12DeviceCreated == false ? FeatureStatus.Unsupported : FeatureStatus.Unknown,
            api.D3D12DeviceCreated == true ? "Default-adapter D3D12 device creation succeeded for the probed feature level." : api.D3D12Detail,
            api.D3D12Detail));

        list.Add(new("graphics.d3d12.testbed", "Isolated D3D12 capability testbed",
            testbedBinaryPresent ? FeatureStatus.Experimental : FeatureStatus.Unsupported,
            testbedBinaryPresent ? "Local D3D12 triangle/verification/benchmark binary is built. It validates only its own scene; it does not translate or run external games." : "Testbed binary not built at " + testbedPathLabel + "; build it with scripts/build.ps1.",
            "binary present=" + testbedBinaryPresent));

        list.Add(new("graphics.vulkan", "Vulkan rendering path",
            FeatureStatus.Unsupported,
            api.VulkanLoaderPresent ? "A Vulkan loader DLL exists, but no Vulkan renderer is implemented and device support was not validated." : "Vulkan loader not found and no Vulkan renderer is implemented.",
            api.VulkanDetail));

        list.Add(new("graphics.vulkan.discovery", "Vulkan device capability discovery", FeatureStatus.Unsupported,
            "No Vulkan device enumeration is implemented; presence of the loader is not treated as device support.", api.VulkanDetail));

        list.Add(new("graphics.upscaling", "Upscaling (DLSS / FSR / XeSS)", FeatureStatus.Unsupported,
            "Only native-resolution rendering exists in the testbed. No vendor SDK or licensed integration is shipped.", "Policy: UpscalePolicy; not inferred from GPU name"));

        list.Add(new("graphics.framegen", "Frame generation (2x / 3x / 4x)", FeatureStatus.Unsupported,
            "No frame-generation SDK exists in this build. 4x is not exposed; generated frames are never counted as native frames.", "Policy: FrameGenerationPolicy; no runtime integration"));

        list.Add(new("graphics.debuglayer", "D3D12 debug layer / GPU validation", FeatureStatus.Experimental,
            "The testbed requests the debug layer and info-queue reporting when --debug is passed and the Graphics Tools feature is installed; if absent it reports the layer as unavailable.",
            testbedBinaryPresent ? "testbed supports --debug" : "testbed not built"));

        list.Add(new("target.metadata", "Authorized read-only target metadata", FeatureStatus.Implemented,
            "Top-level metadata inspection is available after explicit path selection and authorization confirmation. It never hashes, opens, executes, or modifies target files.",
            "Core TargetValidator + Platform FileMetadataInspector"));

        list.Add(new("compat.game_launch", "Launching an external game", FeatureStatus.Unsupported,
            "No game launch integration is implemented. Launching proprietary builds is outside this framework's lawful scope.",
            "Not implemented; no executable in a target folder is ever run."));

        list.Add(new("plugins.runtime", "Plugin execution runtime", FeatureStatus.Unsupported,
            "Only plugin manifest validation is implemented. No plugin code is loaded or executed.", "PluginManifestValidator; no loader"));

        list.Add(new("updates.online", "Online automatic updates", FeatureStatus.Unsupported,
            "No network update client exists. Offline manifest verification and staged copying are implemented.", "UpdateManifestVerifier; offline only"));

        return list;
    }
}
