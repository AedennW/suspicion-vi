using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Suspicion.Launcher;

/// <summary>Shared JSON shape for launcher CLI reports: camelCase, indented.</summary>
internal static class LauncherJson
{
    public static readonly JsonSerializerOptions Camel = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };
}

public sealed record PreflightItem(string Id, bool Ok, bool Blocking, string Detail);

public sealed record PreflightReport(bool Ok, int Blockers, int Warnings, IReadOnlyList<PreflightItem> Items)
{
    public string ToJson() => JsonSerializer.Serialize(this, LauncherJson.Camel);
}

/// <summary>Launch health checks: game exe, custom config, mod data, disk space and store writability.</summary>
public static class Preflight
{
    public const long MinFreeBytes = 1L << 30;

    public static PreflightReport Run(LauncherPaths paths, LauncherSettings settings)
    {
        var items = new List<PreflightItem>
        {
            CheckGameExe(settings),
            CheckCustomToml(paths, settings),
            CheckModsJson(paths),
            CheckDiskFree(paths, settings),
            CheckStoreWritable(paths),
        };
        if (CheckNativeEngine(settings) is { } native)
            items.Add(native);
        var blockers = items.Count(i => !i.Ok && i.Blocking);
        var warnings = items.Count(i => !i.Ok && !i.Blocking);
        return new PreflightReport(blockers == 0, blockers, warnings, items);
    }

    private static PreflightItem CheckGameExe(LauncherSettings settings)
    {
        try
        {
            var dir = string.IsNullOrWhiteSpace(settings.GameDir) ? LauncherSettings.DefaultGameDir : settings.GameDir;
            var exe = EngineLauncher.ResolveGameExe(dir);
            return File.Exists(exe)
                ? new PreflightItem("game-exe", true, false, exe)
                : new PreflightItem("game-exe", false, true, $"Game executable not found: {exe}");
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new PreflightItem("game-exe", false, true, "Game folder cannot be read: " + ex.Message);
        }
    }

    private static PreflightItem? CheckNativeEngine(LauncherSettings settings)
    {
        if (LauncherSettings.NormalizeEngineMode(settings.EngineMode) != "native")
            return null;
        try
        {
            var layout = NativeSettings.Resolve();
            return new PreflightItem("native-engine", true, false, $"Native engine ready: {layout.StarterExe} (profile {Path.GetFileName(layout.ProfileDir)})");
        }
        catch (InvalidOperationException ex)
        {
            return new PreflightItem("native-engine", false, true, ex.Message);
        }
    }

    private static PreflightItem CheckCustomToml(LauncherPaths paths, LauncherSettings settings)
    {
        if (!settings.UseCustomConfig)
            return new PreflightItem("custom-toml", true, false, "Using the built-in preset TOML.");
        try
        {
            if (!File.Exists(paths.CustomConfigFile))
                return new PreflightItem("custom-toml", false, false, "Custom config is enabled but config\\custom.toml is missing.");
            var text = File.ReadAllText(paths.CustomConfigFile);
            var doc = EngineLauncher.TomlView.Parse(text);
            if (doc.EntryCount == 0 || doc.SectionCount == 0)
                return new PreflightItem("custom-toml", false, false, "custom.toml is corrupt or has no parseable named [section] key = value entries.");
            var hasConsole = doc.Get("meta", "console") is not null;
            return new PreflightItem("custom-toml", true, false, hasConsole ? "custom.toml parsed." : "custom.toml parsed (no [meta] console key).");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new PreflightItem("custom-toml", false, false, "Could not read config\\custom.toml: " + ex.Message);
        }
    }

    private static PreflightItem CheckModsJson(LauncherPaths paths)
    {
        var file = Path.Combine(paths.DataDir, "mods.json");
        if (!File.Exists(file))
            return new PreflightItem("mods-json", true, false, "No mod records yet.");
        try
        {
            var loaded = JsonSerializer.Deserialize<List<ModRecord>>(File.ReadAllText(file), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            var count = loaded?.Count ?? 0;
            return new PreflightItem("mods-json", true, false, $"{count} mod record{(count == 1 ? "" : "s")} loaded.");
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            // ModsManager falls back to an empty list for the same file, so this is a warning, not a blocker.
            return new PreflightItem("mods-json", false, false, "data\\mods.json is corrupt; mods load as empty.");
        }
    }

    private static PreflightItem CheckDiskFree(LauncherPaths paths, LauncherSettings settings)
    {
        try
        {
            // Prefer the drive holding the game (the big consumer); fall back to the store drive.
            var root = string.Empty;
            var gameDir = string.IsNullOrWhiteSpace(settings.GameDir) ? LauncherSettings.DefaultGameDir : settings.GameDir;
            try
            {
                root = Path.GetPathRoot(Path.GetFullPath(gameDir)) ?? string.Empty;
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                root = string.Empty;
            }
            if (string.IsNullOrEmpty(root))
                root = Path.GetPathRoot(Path.GetFullPath(paths.Root)) ?? string.Empty;
            if (string.IsNullOrEmpty(root))
                return new PreflightItem("disk-free", true, false, "Disk space check unavailable.");
            var drive = new DriveInfo(root);
            if (!drive.IsReady)
                return new PreflightItem("disk-free", true, false, "Disk space check unavailable.");
            var free = drive.AvailableFreeSpace;
            var detail = string.Format(CultureInfo.InvariantCulture, "{0:0.0} GB free on {1}", free / (double)(1L << 30), drive.Name.TrimEnd('\\'));
            return free >= MinFreeBytes
                ? new PreflightItem("disk-free", true, false, detail)
                : new PreflightItem("disk-free", false, true, "Low disk space: " + detail + " (need at least 1 GiB).");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new PreflightItem("disk-free", true, false, "Disk space check unavailable.");
        }
    }

    private static PreflightItem CheckStoreWritable(LauncherPaths paths)
    {
        var probe = Path.Combine(paths.StateDir, ".preflight-" + Guid.NewGuid().ToString("N")[..8] + ".tmp");
        try
        {
            Directory.CreateDirectory(paths.StateDir);
            File.WriteAllText(probe, "ok");
            return new PreflightItem("store-writable", true, false, "Store folder is writable.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new PreflightItem("store-writable", false, true, "Store folder is not writable: " + ex.Message);
        }
        finally
        {
            try
            {
                if (File.Exists(probe))
                    File.Delete(probe);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    public static string FormatLine(PreflightReport? report)
    {
        if (report is null)
            return "Preflight: ready";
        if (report.Blockers > 0)
            return $"Preflight: {report.Blockers} blocker{(report.Blockers == 1 ? "" : "s")}" +
                   (report.Warnings > 0 ? $", {report.Warnings} warning{(report.Warnings == 1 ? "" : "s")}" : string.Empty) +
                   " — see Diagnostics";
        if (report.Warnings > 0)
            return $"Preflight: {report.Warnings} warning{(report.Warnings == 1 ? "" : "s")} — see Diagnostics";
        return "Preflight: ready";
    }

    public static string FormatText(PreflightReport report)
    {
        var lines = new List<string> { FormatLine(report) };
        foreach (var item in report.Items)
        {
            var state = item.Ok ? "ok" : item.Blocking ? "BLOCK" : "warn";
            lines.Add($"  [{state}] {item.Id}: {item.Detail}");
        }
        return string.Join(Environment.NewLine, lines);
    }
}
