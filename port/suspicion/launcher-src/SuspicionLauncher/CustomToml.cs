using System.Globalization;
using System.Text.RegularExpressions;

namespace Suspicion.Launcher;

/// <summary>
/// Reads and edits the flat `[section] key = value` TOML the engine consumes. Every edit keeps the
/// file's comments, order and formatting; a key that does not exist is appended to its section.
/// </summary>
public static partial class CustomToml
{
    public static string? Get(string toml, string section, string key)
    {
        foreach (var (name, value) in ReadSection(toml, section))
        {
            if (string.Equals(name, key, StringComparison.OrdinalIgnoreCase))
                return value;
        }
        return null;
    }

    public static bool GetBool(string toml, string section, string key, bool fallback)
    {
        var v = Get(toml, section, key);
        return v switch
        {
            null => fallback,
            "true" or "1" or "on" or "yes" => true,
            "false" or "0" or "off" or "no" => false,
            _ => fallback,
        };
    }

    public static IEnumerable<(string Key, string Value)> ReadSection(string toml, string section)
    {
        var current = string.Empty;
        foreach (var raw in toml.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                current = line[1..^1].Trim();
                continue;
            }
            if (!string.Equals(current, section, StringComparison.OrdinalIgnoreCase))
                continue;
            var eq = line.IndexOf('=');
            if (eq <= 0)
                continue;
            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();
            if (value.Length >= 2 && value.StartsWith('"') && value.EndsWith('"'))
                value = value[1..^1];
            yield return (key, value);
        }
    }

    /// <summary>Returns `toml` with `section.key` set to `literal` (already TOML-formatted: true/false, "text", 30).</summary>
    public static string Set(string toml, string section, string key, string literal)
    {
        var normalized = toml.Replace("\r\n", "\n", StringComparison.Ordinal);
        var lines = normalized.Split('\n').ToList();
        if (lines.Count > 0 && lines[^1].Length == 0)
            lines.RemoveAt(lines.Count - 1);

        var sectionStart = -1;
        var sectionEnd = lines.Count;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i].Trim();
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                if (sectionStart >= 0)
                {
                    sectionEnd = i;
                    break;
                }
                if (string.Equals(line[1..^1].Trim(), section, StringComparison.OrdinalIgnoreCase))
                    sectionStart = i;
            }
        }

        if (sectionStart < 0)
        {
            lines.Add($"[{section}]");
            lines.Add($"{key} = {literal}");
            return string.Join('\n', lines) + "\n";
        }

        // Last line of the section's own keys (skip trailing blank lines before the next header).
        var insertAt = sectionStart + 1;
        for (var i = sectionStart + 1; i < sectionEnd; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            var eq = line.IndexOf('=');
            if (eq > 0 && string.Equals(line[..eq].Trim(), key, StringComparison.OrdinalIgnoreCase))
            {
                lines[i] = $"{key} = {literal}";
                return string.Join('\n', lines) + "\n";
            }
            insertAt = i + 1;
        }
        lines.Insert(insertAt, $"{key} = {literal}");
        return string.Join('\n', lines) + "\n";
    }

    /// <summary>Stable comparison form: whitespace-normalised lines, so formatting changes do not count as edits.</summary>
    public static string Normalize(string toml)
    {
        var lines = toml.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => WhitespaceRegex().Replace(l, " "));
        return string.Join('\n', lines);
    }

    public static bool SameAs(string a, string b) => string.Equals(Normalize(a), Normalize(b), StringComparison.Ordinal);

    /// <summary>Checks the keys the engine needs before a custom profile can be used. Returns false with a reason.</summary>
    public static bool Validate(string toml, out string error, out IReadOnlyList<string> warnings)
    {
        var warn = new List<string>();
        warnings = warn;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(toml))
        {
            error = "The profile is empty.";
            return false;
        }
        if (Get(toml, "meta", "console") is null)
        {
            error = "Missing [meta] console = \"series-x\".";
            return false;
        }
        var frameRate = Get(toml, "display", "frame_rate");
        if (frameRate is null || !int.TryParse(frameRate, NumberStyles.Integer, CultureInfo.InvariantCulture, out var fps) || fps < 0 || fps > 1000)
        {
            error = "display.frame_rate must be a whole number from 0 (uncapped) to 1000.";
            return false;
        }
        if (Get(toml, "graphics", "upscaler") is null)
        {
            error = "Missing graphics.upscaler (for example \"dlss\").";
            return false;
        }
        var fg = Get(toml, "graphics", "fg_backend");
        if (fg is null)
        {
            error = "Missing graphics.fg_backend (use \"off\" for no frame generation).";
            return false;
        }
        if (!string.Equals(fg, "off", StringComparison.OrdinalIgnoreCase))
            warn.Add("frame generation is ON in this profile - Fidelity 30 expects fg_backend = \"off\".");
        if (GetBool(toml, "graphics", "ray_reconstruction", false) && !string.Equals(Get(toml, "graphics", "upscaler"), "dlss", StringComparison.OrdinalIgnoreCase))
            warn.Add("ray_reconstruction is on but the upscaler is not DLSS; the engine ignores the mismatch.");
        if (fps > 60 && fps != 0)
            warn.Add($"frame_rate = {fps} is above the 30 fps reference profile; expect dropped frames and heavier GPU load.");
        if (!GetBool(toml, "graphics", "hair_tile_shadows", false))
            warn.Add("hair_tile_shadows is off - character hair can flash grey at 30 fps (the grey-hair bug).");
        if (!GetBool(toml, "graphics", "weather_fix", false))
            warn.Add("weather_fix is off - weather transitions may glitch.");
        warnings = warn;
        return true;
    }

    public static string Bool(bool value) => value ? "true" : "false";

    public static string Str(string value) => "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    public static string Int(int value) => value.ToString(CultureInfo.InvariantCulture);

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
