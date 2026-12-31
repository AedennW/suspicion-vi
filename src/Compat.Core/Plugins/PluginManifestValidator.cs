using System.Text.Json;
using System.Text.RegularExpressions;
using CompatLab.Core.Models;

namespace CompatLab.Core.Plugins;

public static class PluginPermissions
{
    public static readonly IReadOnlyDictionary<string, string> Safe = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["read-own-config"] = "Read this plugin's own settings file inside the project workspace.",
        ["write-own-config"] = "Write this plugin's own settings file inside the project workspace.",
        ["contribute-diagnostics"] = "Add a labeled section to a diagnostic report you export manually.",
    };

    public static readonly IReadOnlyDictionary<string, string> Elevated = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["read-workspace-files"] = "Read project files beyond its own settings (requires your explicit approval).",
        ["write-workspace-files"] = "Write project files beyond its own settings (requires your explicit approval).",
        ["network"] = "Make network connections (requires your explicit approval).",
        ["launch-process"] = "Start another program (requires your explicit approval).",
    };

    public static readonly IReadOnlyDictionary<string, string> Forbidden = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["execute-shell"] = "Run shell commands — never permitted.",
        ["modify-external-files"] = "Modify files outside the project workspace — never permitted.",
        ["inject-code"] = "Inject code into another process — never permitted.",
        ["bypass-protection"] = "Bypass DRM, license, anti-cheat, or platform protections — never permitted.",
        ["read-credentials"] = "Read passwords, tokens, keys, or cookies — never permitted.",
    };

    public static string Describe(string permission)
    {
        if (Safe.TryGetValue(permission, out var safe)) return "Standard: " + safe;
        if (Elevated.TryGetValue(permission, out var elevated)) return "Elevated (approval required): " + elevated;
        if (Forbidden.TryGetValue(permission, out var forbidden)) return "Forbidden: " + forbidden;
        return "Unknown permission.";
    }
}

public sealed class PluginManifest
{
    public int SchemaVersion { get; set; }
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string MinLauncherVersion { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public List<string> Permissions { get; set; } = [];
    public string? EntryPoint { get; set; }
}

public sealed record PluginValidationResult(
    bool IsValid,
    PluginManifest? Manifest,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> ApprovedSafePermissions,
    IReadOnlyList<string> PendingElevatedPermissions,
    IReadOnlyList<string> ForbiddenPermissions)
{
    public bool RuntimeSupported => false;
    public string RuntimeNote => "Plugin execution is not implemented in this version. Validation never loads or runs plugin code.";
}

public static partial class PluginManifestValidator
{
    public const int MaxManifestBytes = 64 * 1024;
    public const int CurrentSchemaVersion = 1;

    [GeneratedRegex(@"^[a-z0-9][a-z0-9._-]{2,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex SemverPattern();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex FileNamePattern();

    public static PluginValidationResult ValidateJson(string json, string launcherVersion = "0.1.0")
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        if (string.IsNullOrWhiteSpace(json))
            return new(false, null, ["Manifest is empty."], warnings, [], [], []);
        if (System.Text.Encoding.UTF8.GetByteCount(json) > MaxManifestBytes)
            return new(false, null, [$"Manifest exceeds the {MaxManifestBytes} byte limit."], warnings, [], [], []);

        PluginManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<PluginManifest>(json, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
        }
        catch (JsonException ex)
        {
            return new(false, null, [$"Manifest is not valid JSON: {ex.Message}"], warnings, [], [], []);
        }
        if (manifest is null)
            return new(false, null, ["Manifest root must be a JSON object."], warnings, [], [], []);

        if (manifest.SchemaVersion != CurrentSchemaVersion)
            errors.Add($"Unsupported manifest schemaVersion {manifest.SchemaVersion}; expected {CurrentSchemaVersion}.");
        if (string.IsNullOrWhiteSpace(manifest.Id) || !IdPattern().IsMatch(manifest.Id))
            errors.Add("id must be 3–64 characters of lowercase letters, digits, dots, underscores, or hyphens.");
        if (string.IsNullOrWhiteSpace(manifest.Name) || manifest.Name.Length > 80)
            errors.Add("name is required and must be at most 80 characters.");
        if (string.IsNullOrWhiteSpace(manifest.Version) || !SemverPattern().IsMatch(manifest.Version))
            errors.Add("version must be semantic version format (major.minor.patch).");
        if (string.IsNullOrWhiteSpace(manifest.MinLauncherVersion) || !SemverPattern().IsMatch(manifest.MinLauncherVersion))
            errors.Add("minLauncherVersion must be semantic version format.");
        else if (Version.TryParse(StripPrerelease(manifest.MinLauncherVersion), out var minimum) &&
                 Version.TryParse(StripPrerelease(launcherVersion), out var current) && minimum > current)
            errors.Add($"Plugin requires launcher {manifest.MinLauncherVersion}, but this launcher is {launcherVersion}.");
        if (string.IsNullOrWhiteSpace(manifest.Description) || manifest.Description.Length > 500)
            errors.Add("description is required and must be at most 500 characters.");
        if (manifest.EntryPoint is not null && (manifest.EntryPoint.Length == 0 || !FileNamePattern().IsMatch(manifest.EntryPoint) || !manifest.EntryPoint.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
            errors.Add("entryPoint, when present, must be a plain .dll file name without folders.");

        var safe = new List<string>();
        var elevated = new List<string>();
        var forbidden = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (manifest.Permissions is null)
        {
            manifest.Permissions = [];
        }
        if (manifest.Permissions.Count > 16)
            errors.Add("A manifest may declare at most 16 permissions.");
        foreach (var permission in manifest.Permissions)
        {
            if (string.IsNullOrWhiteSpace(permission))
            {
                errors.Add("Permission entries cannot be empty.");
                continue;
            }
            if (!seen.Add(permission))
            {
                errors.Add($"Permission '{permission}' is declared more than once.");
                continue;
            }
            if (PluginPermissions.Safe.ContainsKey(permission))
            {
                safe.Add(permission);
                continue;
            }
            if (PluginPermissions.Elevated.ContainsKey(permission))
            {
                elevated.Add(permission);
                warnings.Add($"Permission '{permission}' is elevated and would require explicit user approval; it is not granted by validation.");
                continue;
            }
            if (PluginPermissions.Forbidden.ContainsKey(permission))
            {
                forbidden.Add(permission);
                errors.Add($"Permission '{permission}' is forbidden: {PluginPermissions.Forbidden[permission]}");
                continue;
            }
            errors.Add($"Unknown permission '{permission}'.");
        }

        if (manifest.EntryPoint is not null)
            warnings.Add("entryPoint is declared but this version never loads or executes plugin code.");

        return new(errors.Count == 0, errors.Count == 0 ? manifest : null, errors, warnings, safe, elevated, forbidden);
    }

    private static string StripPrerelease(string version)
    {
        var dash = version.IndexOf('-');
        return dash >= 0 ? version[..dash] : version;
    }
}
