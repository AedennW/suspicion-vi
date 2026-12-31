using System.Text.Json;
using System.Text.Json.Nodes;
using CompatLab.Core.Models;
using CompatLab.Core.Workspace;
using CompatLab.Core.Logging;

namespace CompatLab.Core.Settings;

public sealed record SettingsCodecResult(
    bool Success,
    AppSettings Settings,
    IReadOnlyList<SettingsIssue> Issues,
    bool Migrated,
    string? Error);

/// <summary>Pure parse + migrate + validate + normalize pipeline shared by the store, backups, and tests.</summary>
public static class SettingsCodec
{
    public static SettingsCodecResult Decode(string rawJson)
    {
        var issues = new List<SettingsIssue>();
        var migration = SettingsMigrator.Migrate(rawJson);
        if (!migration.Success || migration.Root is null)
        {
            return new(false, AppSettings.CreateDefault(), migration.Issue is null ? [] : [migration.Issue], false, migration.Issue?.Message ?? "Configuration could not be parsed.");
        }
        if (migration.Issue is not null) issues.Add(migration.Issue);

        AppSettings? settings;
        try
        {
            settings = JsonSerializer.Deserialize<AppSettings>(migration.Root.ToJsonString(), SettingsJson.Options);
        }
        catch (JsonException ex)
        {
            var message = $"Configuration has an invalid field type: {ex.Message}";
            issues.Add(new("$", SettingsSeverity.Error, message));
            return new(false, AppSettings.CreateDefault(), issues, migration.Changed, message);
        }
        if (settings is null)
        {
            issues.Add(new("$", SettingsSeverity.Error, "Configuration was empty."));
            return new(false, AppSettings.CreateDefault(), issues, migration.Changed, "Configuration was empty.");
        }

        // Record which values came from the user's file so the UI can show provenance.
        RecordExplicitFields(migration.Root, settings);

        var normalized = SettingsValidator.Normalize(settings);
        issues.AddRange(normalized.NormalizationIssues);
        issues.AddRange(SettingsValidator.Validate(normalized));
        return new(true, normalized, issues, migration.Changed, null);
    }

    private static void RecordExplicitFields(JsonObject root, AppSettings settings)
    {
        var sections = new (string Name, string[] Keys)[]
        {
            ("general", ["startPage"]),
            ("target", ["path", "authorizationConfirmed"]),
            ("graphics", ["backend", "adapterIndex", "vsync", "frameCapFps"]),
            ("benchmark", ["warmupSeconds", "durationSeconds", "capFrames"]),
            ("diagnostics", ["minimumLevel", "maxLogBytes", "retainedLogFiles"]),
            ("experimental", ["enabled", "selectedScene"]),
        };
        settings.ExplicitFields.Clear();
        foreach (var (section, keys) in sections)
        {
            var sectionNode = root.FirstOrDefault(kvp => string.Equals(kvp.Key, section, StringComparison.OrdinalIgnoreCase)).Value as JsonObject;
            if (sectionNode is null) continue;
            foreach (var key in keys)
            {
                if (sectionNode.Any(kvp => string.Equals(kvp.Key, key, StringComparison.OrdinalIgnoreCase)))
                    settings.ExplicitFields.Add($"{section}.{key}");
            }
        }
    }
}

public sealed record SettingsBackupInfo(string FileName, string FullPath, long SizeBytes, DateTimeOffset ModifiedUtc, bool Valid, string? Note);

/// <summary>Atomic settings persistence with dated backups and recovery. Never writes outside the workspace.</summary>
public sealed class SettingsStore
{
    private const int MaxBackups = 30;
    private readonly WorkspacePaths _paths;
    private readonly IPathGuard _guard;
    private readonly ISystemClock _clock;
    private readonly IAppLogger _logger;
    private readonly object _gate = new();

    public SettingsStore(WorkspacePaths paths, IPathGuard guard, ISystemClock clock, IAppLogger? logger = null)
    {
        _paths = paths;
        _guard = guard;
        _clock = clock;
        _logger = logger ?? NullLogger.Instance;
    }

    public SettingsLoadResult Load()
    {
        lock (_gate)
        {
            var check = _guard.ValidateUnderRoot(_paths.SettingsFile, allowRoot: false);
            if (!check.IsValid)
                return new(AppSettings.CreateDefault(), SettingsLoadStatus.Failed, [new("$", SettingsSeverity.Error, check.Message ?? "Invalid settings path.")], null, false);

            if (!File.Exists(_paths.SettingsFile))
            {
                return new(AppSettings.CreateDefault(), SettingsLoadStatus.Loaded,
                    [new("$", SettingsSeverity.Info, "No settings file exists yet; documented defaults are active.")], null, false);
            }

            string raw;
            try
            {
                raw = File.ReadAllText(_paths.SettingsFile);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.Log(LogLevel.Error, "settings", "load.read_failed", new Dictionary<string, string?> { ["error"] = ex.Message, ["path"] = _paths.SettingsFile });
                return new(AppSettings.CreateDefault(), SettingsLoadStatus.Failed, [new("$", SettingsSeverity.Error, "Configuration could not be read. The original file was left untouched.")], null, true);
            }

            var decoded = SettingsCodec.Decode(raw);
            if (decoded.Success)
            {
                var issues = decoded.Issues.ToList();
                if (decoded.Migrated) issues.Add(new("schemaVersion", SettingsSeverity.Info, "Migration was applied in memory; save to persist the migrated schema."));
                var status = decoded.Migrated
                    ? SettingsLoadStatus.Migrated
                    : issues.Any(i => i.Severity is SettingsSeverity.Warning or SettingsSeverity.Error)
                        ? SettingsLoadStatus.LoadedWithIssues
                        : SettingsLoadStatus.Loaded;
                if (issues.Any(i => i.Severity == SettingsSeverity.Error))
                    status = SettingsLoadStatus.LoadedWithIssues;
                _logger.Log(LogLevel.Info, "settings", "load.ok", new Dictionary<string, string?> { ["status"] = status.ToString(), ["issues"] = issues.Count.ToString() });
                return new(decoded.Settings, status, issues, null, true);
            }

            // Parse or validation failure: never overwrite. Try the newest valid backup.
            _logger.Log(LogLevel.Warn, "settings", "load.invalid", new Dictionary<string, string?> { ["error"] = decoded.Error ?? "invalid" });
            var recovery = TryRecoverNewestBackup(out var recoveryIssue);
            if (recovery is not null)
            {
                var backupName = Path.GetFileName(recoveryIssue.BackupFile);
                var recoveryDecoded = SettingsCodec.Decode(File.ReadAllText(recoveryIssue.BackupFile));
                var issues = recoveryDecoded.Issues.Where(i => i.Severity != SettingsSeverity.Info).ToList();
                issues.Insert(0, new("$", SettingsSeverity.Warning, $"settings.json is invalid; loaded the newest valid backup '{backupName}'. The original file was preserved."));
                issues.AddRange(decoded.Issues.Where(i => i.Severity == SettingsSeverity.Error).Take(1));
                return new(recoveryDecoded.Settings, SettingsLoadStatus.RecoveredFromBackup, issues, recoveryIssue.BackupFile, true);
            }

            var failIssues = new List<SettingsIssue> { new("$", SettingsSeverity.Error, $"Configuration is invalid: {decoded.Error ?? "unknown error"}. The original file was preserved and defaults are shown in memory.") };
            failIssues.AddRange(decoded.Issues.Where(i => i.Severity == SettingsSeverity.Error).Take(5));
            return new(AppSettings.CreateDefault(), SettingsLoadStatus.Failed, failIssues, null, true);
        }
    }

    private sealed record RecoveryIssue(string BackupFile);

    private AppSettings? TryRecoverNewestBackup(out RecoveryIssue issue)
    {
        issue = new RecoveryIssue(string.Empty);
        foreach (var backup in ListBackups().Where(b => b.Valid).OrderByDescending(b => b.ModifiedUtc))
        {
            try
            {
                var raw = File.ReadAllText(backup.FullPath);
                var decoded = SettingsCodec.Decode(raw);
                if (decoded.Success && !SettingsValidator.HasErrors(decoded.Issues))
                {
                    issue = new RecoveryIssue(backup.FullPath);
                    return decoded.Settings;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Try the next backup.
            }
        }
        return null;
    }

    public SettingsSaveResult Save(AppSettings settings)
    {
        lock (_gate)
        {
            var validation = SettingsValidator.Validate(settings);
            if (SettingsValidator.HasErrors(validation))
            {
                var message = string.Join(" ", validation.Where(v => v.Severity == SettingsSeverity.Error).Select(v => v.Message));
                _logger.Log(LogLevel.Warn, "settings", "save.invalid", new Dictionary<string, string?> { ["reason"] = message });
                return new(false, message, null);
            }

            var check = _guard.ValidateUnderRoot(_paths.SettingsFile, allowRoot: false);
            if (!check.IsValid)
                return new(false, check.Message, null);

            Directory.CreateDirectory(_paths.ConfigDir);
            var tempPath = Path.Combine(_paths.ConfigDir, $".settings-{Guid.NewGuid():N}.tmp");
            var tempCheck = _guard.ValidateUnderRoot(tempPath, allowRoot: false);
            if (!tempCheck.IsValid)
                return new(false, tempCheck.Message, null);

            string? backupPath = null;
            try
            {
                var json = JsonSerializer.Serialize(settings, SettingsJson.Options);
                using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                using (var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
                {
                    writer.Write(json);
                    writer.Flush();
                    stream.Flush(flushToDisk: true);
                }

                // Validate the staged file before replacing the live one.
                var staged = SettingsCodec.Decode(File.ReadAllText(tempPath));
                if (!staged.Success || SettingsValidator.HasErrors(staged.Issues))
                {
                    return new(false, staged.Error ?? "Staged configuration failed validation.", null);
                }

                if (File.Exists(_paths.SettingsFile))
                {
                    backupPath = CreateBackupFile(File.ReadAllText(_paths.SettingsFile), "settings");
                    if (backupPath is null)
                        return new(false, "Could not create a pre-save backup; live configuration was left untouched.", null);
                }

                File.Move(tempPath, _paths.SettingsFile, overwrite: true);
                _logger.Log(LogLevel.Info, "settings", "save.ok", new Dictionary<string, string?> { ["backupCreated"] = (backupPath is not null).ToString() });
                return new(true, null, backupPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                _logger.Log(LogLevel.Error, "settings", "save.failed", new Dictionary<string, string?> { ["error"] = ex.Message });
                return new(false, $"Could not save configuration safely: {ex.Message}", backupPath);
            }
            finally
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch (IOException) { }
            }
        }
    }

    private string? CreateBackupFile(string content, string label)
    {
        try
        {
            Directory.CreateDirectory(_paths.BackupsDir);
            var stamp = _clock.UtcNow.ToString("yyyyMMddTHHmmssfffZ");
            var fileName = $"{label}-{stamp}-{Guid.NewGuid():N}.json";
            var backupPath = Path.Combine(_paths.BackupsDir, fileName);
            if (!_guard.ValidateUnderRoot(backupPath, allowRoot: false).IsValid) return null;
            File.WriteAllText(backupPath, content, new System.Text.UTF8Encoding(false));
            PruneBackups();
            return backupPath;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void PruneBackups()
    {
        try
        {
            var files = Directory.EnumerateFiles(_paths.BackupsDir, "settings-*.json")
                .Select(p => new FileInfo(p))
                .OrderByDescending(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .Skip(MaxBackups)
                .ToList();
            foreach (var file in files)
            {
                if (_guard.ValidateUnderRoot(file.FullName, allowRoot: false).IsValid)
                    file.Delete();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Pruning is best effort; never delete outside backups.
        }
    }

    public IReadOnlyList<SettingsBackupInfo> ListBackups()
    {
        var list = new List<SettingsBackupInfo>();
        if (!Directory.Exists(_paths.BackupsDir)) return list;
        foreach (var path in Directory.EnumerateFiles(_paths.BackupsDir, "settings-*.json"))
        {
            if (!_guard.ValidateUnderRoot(path, allowRoot: false).IsValid) continue;
            try
            {
                var info = new FileInfo(path);
                var decoded = SettingsCodec.Decode(File.ReadAllText(path));
                var valid = decoded.Success && !SettingsValidator.HasErrors(decoded.Issues);
                list.Add(new(info.Name, path, info.Length, new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero), valid,
                    valid ? $"schema {decoded.Settings.SchemaVersion}" : (decoded.Error ?? "invalid")));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Skip unreadable backups.
            }
        }
        return list.OrderByDescending(b => b.ModifiedUtc).ToList();
    }

    public SettingsSaveResult RestoreBackup(string backupFileName)
    {
        if (string.IsNullOrWhiteSpace(backupFileName) ||
            backupFileName.Contains('/') || backupFileName.Contains('\\') || backupFileName.Contains(".."))
            return new(false, "Backup name must be a plain file name from the backups folder.", null);

        var path = Path.Combine(_paths.BackupsDir, backupFileName);
        var check = _guard.ValidateUnderRoot(path, allowRoot: false);
        if (!check.IsValid || !File.Exists(path))
            return new(false, "Backup file was not found inside the project backups folder.", null);

        var decoded = SettingsCodec.Decode(File.ReadAllText(path));
        if (!decoded.Success || SettingsValidator.HasErrors(decoded.Issues))
            return new(false, $"Backup '{backupFileName}' is not a valid configuration; current settings were left untouched.", null);

        return Save(decoded.Settings);
    }
}
