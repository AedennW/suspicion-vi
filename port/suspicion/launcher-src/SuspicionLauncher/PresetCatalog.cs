using System.Reflection;
using System.Text.RegularExpressions;

namespace Suspicion.Launcher;

/// <summary>A graphics profile the launcher can materialise as suspect.toml.</summary>
public sealed record PresetInfo(string Id, string Name, string Summary, string Toml);

/// <summary>
/// Built-in presets. The Fidelity 30 TOML is the engine's own Best picture (8 GB class) output with the
/// frame rate cap and frame generation set explicitly, tuned on the target RTX 5060 8 GB (medium shadows,
/// trees, imposters and fur; LOD scale 0.75; view distance 1.0; vehicle LOD bias -1) so the uncapped
/// load leaves headroom under the 30 fps cap; nothing is invented outside the engine's registry.
/// </summary>
public static partial class PresetCatalog
{
    public const string DefaultId = "fidelity30";
    public const string UncappedId = "fidelity30-nocap";

    private static readonly Lazy<string> BaseToml = new(LoadBaseToml);

    public static IReadOnlyList<PresetInfo> All { get; } =
    [
        new PresetInfo(
            DefaultId,
            "Fidelity 30 - 100% fidelity settings, 30 fps cap, frame gen OFF",
            "Engine Best picture (8 GB class) tuned for 30 fps: DLSS Quality, Ray Reconstruction on, RT crisp, " +
            "Series X console, high/ultra raw-block settings with medium shadows/trees/imposters/fur, LOD scale 0.75, " +
            "view distance 1.0, vehicle LOD bias -1, 30 fps cap, frame generation off (fg_backend=off, fg_multiplier=off).",
            BuildToml(frameRate: 30)),
        new PresetInfo(
            UncappedId,
            "Fidelity 30 diagnostic - same picture, no frame cap",
            "Identical picture and frame-generation-off settings with display.frame_rate=0 (no cap). " +
            "Diagnostic only: used to measure real headroom before the 30 fps cap is applied.",
            BuildToml(frameRate: 0)),
    ];

    public static bool Exists(string? id) => !string.IsNullOrWhiteSpace(id) && All.Any(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    public static PresetInfo Get(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return All[0];
        foreach (var preset in All)
        {
            if (string.Equals(preset.Id, id, StringComparison.OrdinalIgnoreCase))
                return preset;
        }
        throw new ArgumentException($"Unknown preset '{id}'. Known presets: {string.Join(", ", All.Select(p => p.Id))}");
    }

    private static string LoadBaseToml()
    {
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream("SuspicionLauncher.Presets.fidelity30.toml")
            ?? throw new InvalidOperationException("Embedded preset resource 'SuspicionLauncher.Presets.fidelity30.toml' is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static string BuildToml(int frameRate)
    {
        var text = BaseToml.Value;
        text = FrameRateRegex().Replace(text, $"frame_rate = {frameRate}");
        text = FgBackendRegex().Replace(text, "fg_backend = \"off\"");
        text = FgMultiplierRegex().Replace(text, "fg_multiplier = \"off\"");
        if (!text.EndsWith('\n'))
            text += "\n";
        return text;
    }

    [GeneratedRegex(@"(?m)^frame_rate = \d+\s*$")]
    private static partial Regex FrameRateRegex();

    [GeneratedRegex(@"(?m)^fg_backend = ""[^""]*""\s*$")]
    private static partial Regex FgBackendRegex();

    [GeneratedRegex(@"(?m)^fg_multiplier = ""[^""]*""\s*$")]
    private static partial Regex FgMultiplierRegex();
}
