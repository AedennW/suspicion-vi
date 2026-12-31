using System.Globalization;
using CompatLab.Core.Models;

namespace CompatLab.Core.Advice;

public enum AdviceConfidence
{
    Low,
    Medium,
    High,
}

public sealed record TuningRecommendation(
    string Profile,
    string DisplayName,
    string Summary,
    AdviceConfidence Confidence,
    IReadOnlyList<string> Reasons,
    IReadOnlyList<string> Caveats)
{
    public string ProfileId => Profile;
}

/// <summary>Deterministic tuning advice derived only from the supplied hardware snapshot and capability results.</summary>
public static class AdviceEngine
{
    public const string Fidelity30 = "fidelity30";
    public const string Conservative = "conservative";
    public const string Lite = "lite";
    // Hardware marketed as 8 GB VRAM / 16 GB RAM reports slightly less to the OS (e.g. 7.7 GiB / 15.5 GiB on an RTX 5060 8 GB with 16 GB RAM), so the thresholds sit below the badge numbers.
    public const long Fidelity30MinimumVramBytes = 7680L * 1024 * 1024; // 7.5 GiB
    public const long Fidelity30MinimumRamBytes = 15L * 1024 * 1024 * 1024; // 15 GiB

    public static TuningRecommendation Recommend(HardwareSnapshot hardware, IReadOnlyList<CapabilityResult>? capabilities = null)
    {
        ArgumentNullException.ThrowIfNull(hardware);

        var gpus = hardware.Gpus ?? [];
        var hardwareGpu = gpus
            .Where(g => !g.IsSoftware)
            .OrderByDescending(g => g.DedicatedVideoMemoryBytes)
            .ThenBy(g => g.Index)
            .FirstOrDefault();
        var vramBytes = hardwareGpu?.DedicatedVideoMemoryBytes ?? 0UL;
        var ramBytes = hardware.TotalMemoryBytes;
        var runtimeReady = hardware.GraphicsApis.D3D12RuntimeAvailable;
        var d3d12Device = ResolveD3d12Device(hardware, capabilities ?? hardware.Capabilities);

        var gpuMeets = hardwareGpu is not null && vramBytes >= (ulong)Fidelity30MinimumVramBytes;
        var ramMeets = ramBytes >= (ulong)Fidelity30MinimumRamBytes;
        var d3d12Ready = runtimeReady && d3d12Device == true && hardwareGpu is not null;
        var gpuLabel = hardwareGpu?.Name ?? "none";
        var vramLabel = FormatGiB(vramBytes);
        var ramLabel = FormatGiB(ramBytes);

        if (d3d12Ready && gpuMeets && ramMeets)
        {
            return new TuningRecommendation(
                Fidelity30,
                "Fidelity 30",
                $"Use the fidelity30 profile: D3D12 device creation succeeded and the GPU and system memory meet the {FormatGiB((ulong)Fidelity30MinimumVramBytes)} VRAM / {FormatGiB((ulong)Fidelity30MinimumRamBytes)} RAM thresholds.",
                AdviceConfidence.High,
                [
                    $"Hardware GPU '{gpuLabel}' reports {vramLabel} dedicated video memory ({FormatGiB((ulong)Fidelity30MinimumVramBytes)} or more).",
                    "Direct3D 12 device creation succeeded.",
                    $"System memory is {ramLabel} ({FormatGiB((ulong)Fidelity30MinimumRamBytes)} or more).",
                ],
                [
                    "Capacity-based recommendation only; no game benchmark was measured.",
                    "Actual frame rates still depend on drivers, scene load, and background activity.",
                ]);
        }

        if (d3d12Ready)
        {
            var reasons = new List<string>();
            if (!gpuMeets)
            {
                reasons.Add(hardwareGpu is null
                    ? "No hardware GPU with dedicated video memory was reported."
                    : $"Hardware GPU '{gpuLabel}' reports {vramLabel} dedicated video memory, below the {FormatGiB((ulong)Fidelity30MinimumVramBytes)} threshold for fidelity30.");
            }
            if (!ramMeets)
                reasons.Add($"System memory is {ramLabel}, below the {FormatGiB((ulong)Fidelity30MinimumRamBytes)} threshold for fidelity30.");
            reasons.Add("Direct3D 12 device creation succeeded, so a conservative profile can use the D3D12 path.");

            var known = hardwareGpu is not null && vramBytes > 0 && ramBytes > 0;
            return new TuningRecommendation(
                Conservative,
                "Conservative",
                "Use the conservative profile: D3D12 is available, but one or more fidelity30 thresholds are not met.",
                known ? AdviceConfidence.High : AdviceConfidence.Medium,
                reasons,
                [
                    "Conservative settings reduce rendering load; they are not applied to any game automatically.",
                    "Capacity-based recommendation only; no game benchmark was measured.",
                ]);
        }

        var liteReasons = new List<string>();
        if (!runtimeReady)
            liteReasons.Add("The Direct3D 12 runtime was not reported as available.");
        if (d3d12Device == false)
            liteReasons.Add("Direct3D 12 device creation failed or was reported unsupported.");
        else if (d3d12Device is null)
            liteReasons.Add("Direct3D 12 device creation was not confirmed, so a lite profile is recommended until it is verified.");
        if (hardwareGpu is null)
            liteReasons.Add("No hardware GPU was reported by adapter enumeration.");
        if (!gpuMeets && hardwareGpu is not null)
            liteReasons.Add($"Hardware GPU '{gpuLabel}' reports {vramLabel} dedicated video memory.");
        if (!ramMeets)
            liteReasons.Add($"System memory is {ramLabel}.");
        if (liteReasons.Count == 0)
            liteReasons.Add("The capabilities required for a higher profile were not confirmed.");

        var liteConfidence = !runtimeReady || d3d12Device == false || hardwareGpu is null
            ? AdviceConfidence.High
            : AdviceConfidence.Medium;
        return new TuningRecommendation(
            Lite,
            "Lite",
            "Use the lite profile: the required D3D12 device could not be confirmed.",
            liteConfidence,
            liteReasons,
            [
                "Lite settings keep effects and resolution low; verify with a local benchmark before relying on them.",
                "Recommendation is based on capability probes only; no game benchmark was measured.",
            ]);
    }

    private static bool? ResolveD3d12Device(HardwareSnapshot hardware, IReadOnlyList<CapabilityResult>? capabilities)
    {
        var device = hardware.GraphicsApis.D3D12DeviceCreated;
        var capability = capabilities?.FirstOrDefault(c => string.Equals(c.Id, "graphics.d3d12", StringComparison.OrdinalIgnoreCase));
        if (capability is null)
            return device;
        return capability.Status switch
        {
            FeatureStatus.Implemented => true,
            FeatureStatus.Unsupported => false,
            _ => device,
        };
    }

    private static string FormatGiB(ulong bytes) =>
        (bytes / (1024.0 * 1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " GiB";
}
