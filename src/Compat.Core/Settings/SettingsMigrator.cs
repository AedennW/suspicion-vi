using System.Text.Json;
using System.Text.Json.Nodes;
using CompatLab.Core.Models;

namespace CompatLab.Core.Settings;

public sealed record MigrationResult(bool Success, JsonObject? Root, SettingsIssue? Issue, bool Changed);

/// <summary>Pure JSON migration keeping unknown fields intact. The caller owns persistence.</summary>
public static class SettingsMigrator
{
    public static MigrationResult Migrate(string rawJson)
    {
        JsonObject? root;
        try
        {
            root = JsonNode.Parse(rawJson, documentOptions: new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            }) as JsonObject;
        }
        catch (JsonException ex)
        {
            return new(false, null, new("$", SettingsSeverity.Error, $"Configuration is not valid JSON: {ex.Message}"), false);
        }

        if (root is null)
            return new(false, null, new("$", SettingsSeverity.Error, "Configuration root must be a JSON object."), false);

        var versionNode = FindProperty(root, "schemaVersion");
        var version = AppSettings.CurrentSchemaVersion;
        if (versionNode is null)
        {
            // A file with no schemaVersion is treated as legacy v1 only when it carries v1 keys.
            version = (FindProperty(root, "targetPath") is not null || FindProperty(root, "vsync") is not null) ? 1 : 0;
        }
        else if (versionNode is JsonValue value && value.TryGetValue<int>(out var parsed))
        {
            version = parsed;
        }
        else
        {
            return new(false, null, new("schemaVersion", SettingsSeverity.Error, "schemaVersion must be an integer."), false);
        }

        if (version <= 0)
            return new(false, null, new("schemaVersion", SettingsSeverity.Error, "Missing or invalid schemaVersion."), false);

        if (version > AppSettings.CurrentSchemaVersion)
        {
            // Forward-compatible read. The caller will not rewrite the file unless the user explicitly saves.
            return new(true, root, new("schemaVersion", SettingsSeverity.Warning,
                $"Configuration schema {version} is newer than supported schema {AppSettings.CurrentSchemaVersion}; unknown data will be preserved."), false);
        }

        if (version == AppSettings.CurrentSchemaVersion)
            return new(true, root, null, false);

        if (version == 1)
        {
            var v2 = MigrateV1ToV2(root);
            return new(true, v2, new("schemaVersion", SettingsSeverity.Info, "Configuration migrated from schema 1 to schema 2."), true);
        }

        return new(false, null, new("schemaVersion", SettingsSeverity.Error, $"No migration path from schema {version}."), false);
    }

    private static JsonObject MigrateV1ToV2(JsonObject original)
    {
        var v2 = (JsonObject)original.DeepClone();

        var target = EnsureObject(v2, "target");
        MoveIfPresent(v2, "targetPath", target, "path");
        MoveIfPresent(v2, "authorizationConfirmed", target, "authorizationConfirmed");

        var graphics = EnsureObject(v2, "graphics");
        MoveIfPresent(v2, "vsync", graphics, "vsync");
        MoveIfPresent(v2, "frameCapFps", graphics, "frameCapFps");
        // Legacy fields with no supported equivalent are preserved under 'legacy' instead of being dropped.
        var legacy = new JsonObject();
        foreach (var key in new[] { "resolution", "upscale", "frameGeneration" })
        {
            var node = RemoveProperty(v2, key);
            if (node is not null) legacy[key] = node;
        }
        if (legacy.Count > 0)
        {
            v2["legacy"] = legacy;
        }

        var diagnostics = EnsureObject(v2, "diagnostics");
        var logLevel = RemoveProperty(v2, "logLevel");
        if (logLevel is not null && FindProperty(diagnostics, "minimumLevel") is null)
            diagnostics["minimumLevel"] = logLevel;

        var benchmark = EnsureObject(v2, "benchmark");
        MoveIfPresent(v2, "warmupSeconds", benchmark, "warmupSeconds");
        MoveIfPresent(v2, "durationSeconds", benchmark, "durationSeconds");

        var general = EnsureObject(v2, "general");
        MoveIfPresent(v2, "startPage", general, "startPage");
        var experimental = EnsureObject(v2, "experimental");
        MoveIfPresent(v2, "experimentalEnabled", experimental, "enabled");

        v2["schemaVersion"] = AppSettings.CurrentSchemaVersion;
        return v2;
    }

    private static JsonObject EnsureObject(JsonObject parent, string name)
    {
        var existing = FindProperty(parent, name);
        if (existing is JsonObject obj) return obj;
        var created = new JsonObject();
        parent[name] = created;
        return created;
    }

    private static void MoveIfPresent(JsonObject source, string oldName, JsonObject destination, string newName)
    {
        var node = RemoveProperty(source, oldName);
        if (node is not null && FindProperty(destination, newName) is null)
            destination[newName] = node;
    }

    private static JsonNode? RemoveProperty(JsonObject obj, string name)
    {
        var actual = obj.Select(kvp => kvp.Key).FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));
        if (actual is null) return null;
        var node = obj[actual];
        obj.Remove(actual);
        return node;
    }

    private static JsonNode? FindProperty(JsonObject obj, string name)
    {
        foreach (var kvp in obj)
        {
            if (string.Equals(kvp.Key, name, StringComparison.OrdinalIgnoreCase))
                return kvp.Value;
        }
        return null;
    }
}
