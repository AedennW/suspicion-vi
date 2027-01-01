using System.Text.Json;
using System.Text.Json.Serialization;

namespace Suspicion.Launcher;

/// <summary>Launcher-owned preferences (config\launcher.json in our store).</summary>
public sealed class LauncherSettings
{
    public const string DefaultGameDir = @"C:\Games\GTA6";

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public string GameDir { get; set; } = DefaultGameDir;
    public string Preset { get; set; } = PresetCatalog.DefaultId;
    // "classic" runs Suspect Classic (SuspicionVI.exe); "native" runs the installed Suspect Native starter.
    public string EngineMode { get; set; } = "classic";
    // Fidelity30 keeps frame generation off by default; this single toggle enables 2x on either engine.
    public bool FrameGenEnabled { get; set; }
    public bool SeedCache { get; set; } = true;
    public bool ModsEnabled { get; set; } = true;
    public bool UseCustomConfig { get; set; }
    public string Callsign { get; set; } = "Player";
    public string LastPage { get; set; } = "home";
    public bool DiscordPresence { get; set; } = true;
    public int BenchmarkSeconds { get; set; } = 60;
    public double? LastAvgFps { get; set; }
    public double? LastLow1PctFps { get; set; }
    public double? LastRunSeconds { get; set; }
    public string? LastBenchmarkUtc { get; set; }
    public string? LastRunUtc { get; set; }
    public int? LastExitCode { get; set; }
    public double MusicVolume { get; set; } = 0.12;
    public bool MusicAutoStart { get; set; } = true;
    // Online music: the active source chip, one saved link per online source, and the opt-in Spotify Connect fields.
    public string MusicSource { get; set; } = MusicSources.Local;
    public string? MusicExternalUrlSoundCloud { get; set; }
    public string? MusicExternalUrlSpotify { get; set; }
    public string? SpotifyClientId { get; set; }
    public string? SpotifyDisplayName { get; set; }
    public bool SpotifyPremium { get; set; }
    // Seasonal window extras (snow/rain/petals/leaves + edges) and the pixel slime pet. Both default on, both disableable.
    public bool SeasonalFx { get; set; } = true;
    // "auto" follows the calendar; winter/spring/summer/autumn pins the season (launcher backdrop + engine menu).
    public string SeasonMode { get; set; } = "auto";
    public bool SlimePet { get; set; } = true;
    public int SlimeColor { get; set; }
    public float? SlimeX { get; set; }
    public float? SlimeY { get; set; }
    public int SlimeExplosions { get; set; }
    public int SlimeEaten { get; set; }

    public static string NormalizeSeasonMode(string? value)
    {
        var v = (value ?? string.Empty).Trim().ToLowerInvariant();
        return v is "winter" or "spring" or "summer" or "autumn" ? v : "auto";
    }

    public static string NormalizeEngineMode(string? value)
    {
        var v = (value ?? string.Empty).Trim().ToLowerInvariant();
        return v == "native" ? "native" : "classic";
    }

    public static LauncherSettings Load(LauncherPaths paths)
    {
        try
        {
            if (File.Exists(paths.SettingsFile))
            {
                var loaded = JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(paths.SettingsFile), JsonOptions);
                if (loaded is not null)
                    return Normalize(loaded);
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A damaged preferences file falls back to defaults; the next Save replaces it.
        }
        // Fresh store: Native is the default engine now that the ship zip bundles its runtime and vendor sets.
        // A legacy store keeps whichever mode Normalize maps its saved (or missing) value to: classic.
        return File.Exists(paths.SettingsFile) ? new LauncherSettings() : new LauncherSettings { EngineMode = "native" };
    }

    /// <summary>Restored backups pass through the same normalization as Load. Throws on unreadable/corrupt JSON.</summary>
    internal static LauncherSettings? ReadSettingsFile(string path)
    {
        var loaded = JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(path), JsonOptions);
        return loaded is null ? null : Normalize(loaded);
    }

    internal static LauncherSettings Normalize(LauncherSettings loaded)
    {
        if (string.IsNullOrWhiteSpace(loaded.GameDir))
            loaded.GameDir = DefaultGameDir;
        if (!PresetCatalog.Exists(loaded.Preset))
            loaded.Preset = PresetCatalog.DefaultId;
        loaded.EngineMode = NormalizeEngineMode(loaded.EngineMode);
        if (string.IsNullOrWhiteSpace(loaded.Callsign))
            loaded.Callsign = "Player";
        if (loaded.Callsign.Length > 24)
            loaded.Callsign = loaded.Callsign[..24];
        loaded.BenchmarkSeconds = loaded.BenchmarkSeconds is 30 or 60 or 120 ? loaded.BenchmarkSeconds : 60;
        if (double.IsNaN(loaded.MusicVolume) || loaded.MusicVolume < 0 || loaded.MusicVolume > 1)
            loaded.MusicVolume = 0.12;
        loaded.MusicSource = MusicSources.Normalize(loaded.MusicSource);
        loaded.MusicExternalUrlSoundCloud = MusicSources.NormalizeSettingUrl(MusicSourceKind.SoundCloud, loaded.MusicExternalUrlSoundCloud);
        loaded.MusicExternalUrlSpotify = MusicSources.NormalizeSettingUrl(MusicSourceKind.Spotify, loaded.MusicExternalUrlSpotify);
        // §C4: effective ID is env SUSPICION_SPOTIFY_CLIENT_ID > saved custom ID > bundled built-in ID.
        // A legacy saved value equal to the built-in ID normalizes to null; valid custom IDs stay active.
        loaded.SpotifyClientId = MusicSources.NormalizeClientId(loaded.SpotifyClientId);
        if (string.Equals(loaded.SpotifyClientId, SpotifyAuth.BuiltInClientId, StringComparison.Ordinal))
            loaded.SpotifyClientId = null;
        loaded.SpotifyDisplayName = MusicSources.NormalizeDisplayName(loaded.SpotifyDisplayName);
        if (loaded.SpotifyDisplayName is null)
            loaded.SpotifyPremium = false;
        loaded.SeasonMode = NormalizeSeasonMode(loaded.SeasonMode);
        if (loaded.SlimeColor < 0 || loaded.SlimeColor > 3)
            loaded.SlimeColor = 0;
        if (loaded.SlimeX is float sx && (float.IsNaN(sx) || sx < 0f || sx > 1f))
            loaded.SlimeX = null;
        if (loaded.SlimeY is float sy && (float.IsNaN(sy) || sy < 0f || sy > 1f))
            loaded.SlimeY = null;
        loaded.SlimeExplosions = Math.Clamp(loaded.SlimeExplosions, 0, 9999);
        loaded.SlimeEaten = Math.Clamp(loaded.SlimeEaten, 0, 999999);
        if (string.IsNullOrWhiteSpace(loaded.LastPage) || !Pages.All.Contains(loaded.LastPage))
            loaded.LastPage = "home";
        return loaded;
    }

    public void Save(LauncherPaths paths)
    {
        Directory.CreateDirectory(paths.ConfigDir);
        var tmp = paths.SettingsFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOptions));
        File.Move(tmp, paths.SettingsFile, overwrite: true);
    }
}

/// <summary>The launcher's pages: 7 sidebar groups holding the 21 Suspect pages plus the own Models page.</summary>
public static class Pages
{
    public const string Home = "home";
    public const string Graphics = "graphics";
    public const string Models = "models";
    public const string Display = "display";
    public const string Nvidia = "nvidia";
    public const string Performance = "performance";
    public const string Boost = "boost";
    public const string Mods = "mods";
    public const string Bench = "bench";
    public const string Pc = "pc";
    public const string Saves = "saves";
    public const string Achievements = "achievements";
    public const string Storage = "storage";
    public const string Versions = "versions";
    public const string Diagnostics = "diagnostics";
    public const string News = "news";
    public const string Community = "community";
    public const string Settings = "settings";
    public const string Controls = "controls";
    public const string Overlay = "overlay";
    public const string Options = "options";
    public const string Presets = "presets";

    public sealed record Group(string Id, string Label, string Glyph, string[] Pages);

    public static readonly IReadOnlyList<Group> Groups =
    [
        new("play", "Play", "home", [Home]),
        new("graphics", "Graphics", "graphics", [Graphics, Models, Display, Nvidia]),
        new("performance", "Performance", "performance", [Performance, Boost, Bench]),
        new("mods", "Mods", "mods", [Mods]),
        new("library", "Library", "library", [Saves, Achievements, Storage, Versions]),
        new("diagnostics", "Diagnostics", "diagnostics", [Diagnostics, Pc, News, Community]),
        new("settings", "Settings", "settings", [Settings, Controls, Overlay, Options, Presets]),
    ];

    public static readonly IReadOnlyList<string> All = Groups.SelectMany(g => g.Pages).ToArray();

    public static readonly IReadOnlyDictionary<string, (string Title, string Subtitle, string Glyph)> Meta =
        new Dictionary<string, (string, string, string)>
        {
            [Home] = ("Play", "Launch deck, live session and profile at a glance", "play"),
            [Graphics] = ("Graphics", "Picture, upscaling, ray tracing and material quality", "graphics"),
            [Models] = ("Models", "Polygon detail sliders for cars, traffic, foliage and tessellation", "graphics"),
            [Display] = ("Display", "Resolution, frame rate, HDR and presentation", "graphics"),
            [Nvidia] = ("NVIDIA", "DLSS, Reflex, ray reconstruction and driver-side options", "graphics"),
            [Performance] = ("Performance", "Frame pacing, memory and streaming controls", "performance"),
            [Boost] = ("Boost", "Latency, pacing assists and focused performance switches", "performance"),
            [Mods] = ("Mods", "Mod folders, load state and package inventory", "mods"),
            [Bench] = ("Benchmark", "Capture runs, frame-time stats and saved results", "performance"),
            [Pc] = ("This PC", "Hardware report, capability checks and tuning hints", "chip"),
            [Saves] = ("Saves", "Save slots, backups and recovery tools", "save"),
            [Achievements] = ("Achievements", "Progress, completion and account links", "check"),
            [Storage] = ("Storage", "Caches, data folders, screenshots and cleanup", "folder"),
            [Versions] = ("Versions", "Engine builds, game installs and runtime DLLs", "library"),
            [Diagnostics] = ("Diagnostics", "Live engine log, hardware report and shader heap", "diagnostics"),
            [News] = ("News", "Release notes for this build and the engine fork", "news"),
            [Community] = ("Community", "Project links, support channels and credits", "external"),
            [Settings] = ("Settings", "Game folder, identity, launcher behaviour and about", "settings"),
            [Controls] = ("Controls", "Keyboard, mouse, controller and prompts", "edit"),
            [Overlay] = ("Overlay", "In-game overlay, performance panel and toasts", "diagnostics"),
            [Options] = ("Options", "General engine behaviour and advanced switches", "graphics"),
            [Presets] = ("Presets", "Console profiles, picture presets and custom TOML", "save"),
        };

    public static Group GroupOf(string page) =>
        Groups.FirstOrDefault(g => g.Pages.Contains(page)) ?? Groups[0];

    public static string FirstOf(string groupId) =>
        Groups.FirstOrDefault(g => g.Id == groupId)?.Pages[0] ?? Home;
}
