using System.Diagnostics;
using System.Text.Json;
using CompatLab.Core.Models;
using CompatLab.Core.Settings;
using CompatLab.Core.Workspace;

namespace CompatLab.Tests;

public static class SettingsTests
{
    [Fact]
    public static void DefaultRoundTrip_IsValidAndStable()
    {
        var json = JsonSerializer.Serialize(AppSettings.CreateDefault(), SettingsJson.Options);
        var decoded = SettingsCodec.Decode(json);
        Assert.True(decoded.Success, decoded.Error);
        Assert.False(decoded.Migrated);
        Assert.Equal(AppSettings.CurrentSchemaVersion, decoded.Settings.SchemaVersion);
        Assert.False(SettingsValidator.HasErrors(decoded.Issues), string.Join("; ", decoded.Issues.Select(i => i.Message)));
        Assert.Equal("overview", decoded.Settings.General.StartPage);
        Assert.Equal("d3d12-testbed", decoded.Settings.Graphics.Backend);
        Assert.Equal(10, decoded.Settings.Benchmark.DurationSeconds);
        Assert.Equal(0, decoded.Settings.Graphics.FrameCapFps);
    }

    [Fact]
    public static void InvalidJson_IsRejectedWithoutThrowing()
    {
        var decoded = SettingsCodec.Decode("{ not valid json");
        Assert.False(decoded.Success);
        Assert.NotNull(decoded.Error);
        Assert.True(decoded.Issues.Any(i => i.Severity == SettingsSeverity.Error));
    }

    [Fact]
    public static void InvalidFieldType_IsRejected()
    {
        var decoded = SettingsCodec.Decode("""{"schemaVersion":2,"graphics":{"frameCapFps":"fast"}}""");
        Assert.False(decoded.Success);
        Assert.Contains("invalid field type", decoded.Error ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public static void OutOfRangeValues_AreNormalizedWithWarnings()
    {
        const string raw = """
            {
              "schemaVersion": 2,
              "general": { "startPage": "bogus-page" },
              "graphics": { "backend": "vulkan-magic", "adapterIndex": 99, "frameCapFps": 5 },
              "benchmark": { "warmupSeconds": -3, "durationSeconds": 999, "capFrames": 5 },
              "diagnostics": { "minimumLevel": "loud", "maxLogBytes": 10, "retainedLogFiles": 0 },
              "experimental": { "selectedScene": "unknown-scene" },
              "target": { "path": "relative\\path", "authorizationConfirmed": true }
            }
            """;
        var decoded = SettingsCodec.Decode(raw);
        Assert.True(decoded.Success, decoded.Error);
        var s = decoded.Settings;
        Assert.Equal("overview", s.General.StartPage);
        Assert.Equal("d3d12-testbed", s.Graphics.Backend);
        Assert.Null(s.Graphics.AdapterIndex);
        Assert.Equal(0, s.Graphics.FrameCapFps);
        Assert.Equal(2, s.Benchmark.WarmupSeconds);
        Assert.Equal(10, s.Benchmark.DurationSeconds);
        Assert.Equal(3600, s.Benchmark.CapFrames);
        Assert.Equal("info", s.Diagnostics.MinimumLevel);
        Assert.Equal(1_048_576, s.Diagnostics.MaxLogBytes);
        Assert.Equal(5, s.Diagnostics.RetainedLogFiles);
        Assert.Equal("compat-scene-v1", s.Experimental.SelectedScene);
        Assert.Equal(string.Empty, s.Target.Path);
        Assert.False(s.Target.AuthorizationConfirmed);
        Assert.False(SettingsValidator.HasErrors(decoded.Issues));
        Assert.True(decoded.Issues.Count(i => i.Severity == SettingsSeverity.Warning) >= 10, "Every repair should be reported as a warning.");
    }

    [Fact]
    public static void V1Migration_MovesFieldsAndPreservesUnknownData()
    {
        const string v1 = """
            {
              "schemaVersion": 1,
              "targetPath": "C:\\Games\\Example",
              "authorizationConfirmed": true,
              "vsync": false,
              "frameCapFps": 90,
              "resolution": "2560x1440",
              "upscale": "quality",
              "frameGeneration": "2x",
              "logLevel": "warn",
              "warmupSeconds": 3,
              "durationSeconds": 12,
              "startPage": "benchmarks",
              "experimentalEnabled": true,
              "customFlag": { "nested": 7 },
              "benchmark": { "capFrames": 1200 }
            }
            """;
        var decoded = SettingsCodec.Decode(v1);
        Assert.True(decoded.Success, decoded.Error);
        Assert.True(decoded.Migrated);
        var s = decoded.Settings;
        Assert.Equal(2, s.SchemaVersion);
        Assert.Equal("C:\\Games\\Example", s.Target.Path);
        Assert.True(s.Target.AuthorizationConfirmed);
        Assert.False(s.Graphics.VSync);
        Assert.Equal(90, s.Graphics.FrameCapFps);
        Assert.Equal(3, s.Benchmark.WarmupSeconds);
        Assert.Equal(12, s.Benchmark.DurationSeconds);
        Assert.Equal(1200, s.Benchmark.CapFrames);
        Assert.Equal("warn", s.Diagnostics.MinimumLevel);
        Assert.Equal("benchmarks", s.General.StartPage);
        Assert.True(s.Experimental.Enabled);
        Assert.NotNull(s.ExtensionData);
        Assert.True(s.ExtensionData!.Keys.Any(k => k.Equals("customFlag", StringComparison.OrdinalIgnoreCase)));
        Assert.True(s.ExtensionData.Keys.Any(k => k.Equals("legacy", StringComparison.OrdinalIgnoreCase)));
        Assert.False(SettingsValidator.HasErrors(decoded.Issues));

        using var sandbox = new TestSandbox();
        var store = new SettingsStore(sandbox.Paths, sandbox.Guard, sandbox.Clock);
        var saved = store.Save(s);
        Assert.True(saved.Success, saved.Error);
        var persisted = File.ReadAllText(sandbox.Paths.SettingsFile);
        Assert.Contains("\"customFlag\"", persisted);
        Assert.Contains("\"nested\": 7", persisted);
        Assert.Contains("\"legacy\"", persisted);
        Assert.Contains("\"resolution\"", persisted);
        Assert.DoesNotContain("\"targetPath\"", persisted);
        var reloaded = store.Load();
        Assert.Equal(SettingsLoadStatus.Loaded, reloaded.Status);
        Assert.NotNull(reloaded.Settings.ExtensionData);
        Assert.True(reloaded.Settings.ExtensionData!.Keys.Any(k => k.Equals("customFlag", StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(90, reloaded.Settings.Graphics.FrameCapFps);
    }

    [Fact]
    public static void NewerSchema_IsReadForwardCompatibleAndUnknownFieldsSurviveSave()
    {
        const string future = """
            {
              "schemaVersion": 99,
              "general": { "startPage": "overview", "futureGeneral": "keep-me" },
              "graphics": { "frameCapFps": 60 },
              "futureTop": { "a": [1, 2, 3] }
            }
            """;
        var decoded = SettingsCodec.Decode(future);
        Assert.True(decoded.Success, decoded.Error);
        Assert.Equal(99, decoded.Settings.SchemaVersion);
        Assert.Equal(60, decoded.Settings.Graphics.FrameCapFps);
        Assert.True(decoded.Issues.Any(i => i.Severity == SettingsSeverity.Warning && i.Path == "schemaVersion"));
        Assert.True(decoded.Settings.ExtensionData!.Keys.Any(k => k.Equals("futureTop", StringComparison.OrdinalIgnoreCase)));
        Assert.True(decoded.Settings.General.ExtensionData!.Keys.Any(k => k.Equals("futureGeneral", StringComparison.OrdinalIgnoreCase)));

        using var sandbox = new TestSandbox();
        var store = new SettingsStore(sandbox.Paths, sandbox.Guard, sandbox.Clock);
        var saved = store.Save(decoded.Settings);
        Assert.True(saved.Success, saved.Error);
        var persisted = File.ReadAllText(sandbox.Paths.SettingsFile);
        Assert.Contains("\"schemaVersion\": 99", persisted);
        Assert.Contains("\"futureTop\"", persisted);
        Assert.Contains("\"futureGeneral\"", persisted);
        Assert.Contains("keep-me", persisted);
    }

    [Fact]
    public static void ExplicitFields_AreTrackedForProvenance()
    {
        var decoded = SettingsCodec.Decode("""{"schemaVersion":2,"graphics":{"frameCapFps":60}}""");
        Assert.True(decoded.Success, decoded.Error);
        Assert.Equal(SettingSource.UserSelected, SettingsProvenance.SourceOf(decoded.Settings, "graphics.frameCapFps"));
        Assert.Equal(SettingSource.Default, SettingsProvenance.SourceOf(decoded.Settings, "general.startPage"));
        Assert.Equal(SettingSource.Default, SettingsProvenance.SourceOf(decoded.Settings, "not.a.path"));
    }

    [Fact]
    public static void Store_LoadMissingFileReturnsDefaults()
    {
        using var sandbox = new TestSandbox();
        using var logger = sandbox.CreateLogger();
        var store = new SettingsStore(sandbox.Paths, sandbox.Guard, sandbox.Clock, logger);
        var loaded = store.Load();
        Assert.Equal(SettingsLoadStatus.Loaded, loaded.Status);
        Assert.False(loaded.OriginalPreserved);
        Assert.Equal(AppSettings.CurrentSchemaVersion, loaded.Settings.SchemaVersion);
        Assert.True(loaded.Issues.Any(i => i.Message.Contains("No settings file exists", StringComparison.Ordinal)));
        Assert.False(File.Exists(sandbox.Paths.SettingsFile));
    }

    [Fact]
    public static void Store_SaveIsAtomicCreatesBackupAndLeavesNoTempFiles()
    {
        using var sandbox = new TestSandbox();
        using var logger = sandbox.CreateLogger();
        var store = new SettingsStore(sandbox.Paths, sandbox.Guard, sandbox.Clock, logger);

        var first = AppSettings.CreateDefault();
        first.General.StartPage = "logs";
        var save1 = store.Save(first);
        Assert.True(save1.Success, save1.Error);
        Assert.Null(save1.BackupPath);
        Assert.True(File.Exists(sandbox.Paths.SettingsFile));
        Assert.Equal("logs", store.Load().Settings.General.StartPage);

        var second = first.Clone();
        second.General.StartPage = "benchmarks";
        var save2 = store.Save(second);
        Assert.True(save2.Success, save2.Error);
        Assert.NotNull(save2.BackupPath);
        var backupText = File.ReadAllText(save2.BackupPath!);
        Assert.Contains("\"startPage\": \"logs\"", backupText);
        Assert.Contains("\"startPage\": \"benchmarks\"", File.ReadAllText(sandbox.Paths.SettingsFile));

        var backups = store.ListBackups();
        Assert.Equal(1, backups.Count);
        Assert.True(backups[0].Valid);
        Assert.True(backups[0].FileName.StartsWith("settings-", StringComparison.Ordinal));
        Assert.Equal(0, Directory.EnumerateFiles(sandbox.Paths.ConfigDir, "*.tmp", SearchOption.AllDirectories).Count());
    }

    [Fact]
    public static void Store_SaveRejectsInvalidSettingsWithoutTouchingDisk()
    {
        using var sandbox = new TestSandbox();
        var store = new SettingsStore(sandbox.Paths, sandbox.Guard, sandbox.Clock);
        var invalid = AppSettings.CreateDefault();
        invalid.Graphics.FrameCapFps = 3;
        var result = store.Save(invalid);
        Assert.False(result.Success);
        Assert.Contains("frame cap", result.Error ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(sandbox.Paths.SettingsFile));
        Assert.Equal(0, Directory.EnumerateFiles(sandbox.Paths.ConfigDir, "*", SearchOption.AllDirectories).Count());
    }

    [Fact]
    public static void Store_CorruptLiveWithoutBackup_FailsSafely()
    {
        using var sandbox = new TestSandbox();
        using var logger = sandbox.CreateLogger();
        File.WriteAllText(sandbox.Paths.SettingsFile, "### not json ###");
        var store = new SettingsStore(sandbox.Paths, sandbox.Guard, sandbox.Clock, logger);
        var loaded = store.Load();
        Assert.Equal(SettingsLoadStatus.Failed, loaded.Status);
        Assert.True(loaded.OriginalPreserved);
        Assert.Equal(AppSettings.CurrentSchemaVersion, loaded.Settings.SchemaVersion);
        Assert.Equal("### not json ###", File.ReadAllText(sandbox.Paths.SettingsFile));
        Assert.True(loaded.Issues.Any(i => i.Severity == SettingsSeverity.Error));
    }

    [Fact]
    public static void Store_CorruptLive_RecoversNewestValidBackup()
    {
        using var sandbox = new TestSandbox();
        using var logger = sandbox.CreateLogger();
        var store = new SettingsStore(sandbox.Paths, sandbox.Guard, sandbox.Clock, logger);

        var a = AppSettings.CreateDefault();
        a.General.StartPage = "logs";
        Assert.True(store.Save(a).Success);
        var b = AppSettings.CreateDefault();
        b.General.StartPage = "target";
        Assert.True(store.Save(b).Success);      // backup of A
        var c = AppSettings.CreateDefault();
        c.General.StartPage = "plugins";
        Assert.True(store.Save(c).Success);      // backup of B

        var backups = store.ListBackups();
        Assert.Equal(2, backups.Count);
        var backupOfA = backups.First(bk => File.ReadAllText(bk.FullPath).Contains("\"startPage\": \"logs\"", StringComparison.Ordinal));
        var backupOfB = backups.First(bk => File.ReadAllText(bk.FullPath).Contains("\"startPage\": \"target\"", StringComparison.Ordinal));
        File.SetLastWriteTimeUtc(backupOfA.FullPath, new DateTime(2026, 12, 29, 12, 1, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(backupOfB.FullPath, new DateTime(2026, 12, 29, 12, 2, 0, DateTimeKind.Utc));

        File.WriteAllText(sandbox.Paths.SettingsFile, "{ corrupted live file");
        var loaded = store.Load();
        Assert.Equal(SettingsLoadStatus.RecoveredFromBackup, loaded.Status);
        Assert.Equal("target", loaded.Settings.General.StartPage);
        Assert.Equal(Path.GetFileName(backupOfB.FullPath), Path.GetFileName(loaded.BackupUsed));
        Assert.True(loaded.OriginalPreserved);
        Assert.Equal("{ corrupted live file", File.ReadAllText(sandbox.Paths.SettingsFile));
        Assert.Contains("preserved", string.Join(" ", loaded.Issues.Select(i => i.Message)), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public static void Store_RestoreBackupRejectsTraversalAndRestoresValidBackup()
    {
        using var sandbox = new TestSandbox();
        var store = new SettingsStore(sandbox.Paths, sandbox.Guard, sandbox.Clock);
        var a = AppSettings.CreateDefault();
        a.General.StartPage = "logs";
        Assert.True(store.Save(a).Success);
        var b = AppSettings.CreateDefault();
        b.General.StartPage = "updates";
        Assert.True(store.Save(b).Success);
        var backup = store.ListBackups().Single();

        var traversal = store.RestoreBackup("..\\settings.json");
        Assert.False(traversal.Success);
        var missing = store.RestoreBackup("settings-missing.json");
        Assert.False(missing.Success);

        var restored = store.RestoreBackup(backup.FileName);
        Assert.True(restored.Success, restored.Error);
        Assert.Equal("logs", store.Load().Settings.General.StartPage);
        Assert.Equal(2, store.ListBackups().Count);
    }
}

public static class WorkspaceTests
{
    [Fact]
    public static void PathGuard_RejectsTraversalOutsideAbsoluteAndAds()
    {
        using var sandbox = new TestSandbox();
        var guard = sandbox.Guard;
        var root = sandbox.Root;

        Assert.True(guard.ValidateUnderRoot(root).IsValid);
        Assert.Equal(PathIssue.OutsideWorkspace, guard.ValidateUnderRoot(root, allowRoot: false).Issue);
        var escape = guard.ValidateUnderRoot(Path.Combine(root, "..", "escape.txt"));
        Assert.False(escape.IsValid);
        Assert.True(escape.Issue is PathIssue.OutsideWorkspace or PathIssue.Traversal);
        Assert.Equal(PathIssue.AbsoluteNotAllowed, guard.ValidateUnderRoot("logs\\file.json").Issue);
        Assert.Equal(PathIssue.Empty, guard.ValidateUnderRoot("").Issue);
        Assert.Equal(PathIssue.InvalidCharacters, guard.ValidateUnderRoot(Path.Combine(root, "logs", "a.json:stream")).Issue);

        var inside = guard.CombineRelative("logs\\file.json");
        Assert.Equal(Path.GetFullPath(Path.Combine(root, "logs", "file.json")), inside);
        Assert.Throws<InvalidOperationException>(() => guard.CombineRelative("..\\escape.txt"));
        Assert.Throws<InvalidOperationException>(() => guard.CombineRelative("logs\\..\\..\\escape.txt"));
        Assert.Throws<InvalidOperationException>(() => guard.CombineRelative("C:\\Windows\\system32"));
        Assert.Throws<InvalidOperationException>(() => guard.CombineRelative("logs\\bad|name.json"));
    }

    [Fact]
    public static void PathGuard_RejectsReparsePointInsideWorkspace()
    {
        using var sandbox = new TestSandbox();
        var target = sandbox.SubDir("temp\\junction-target");
        var junction = Path.Combine(sandbox.Root, "logs", "junction");
        var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junction}\" \"{target}\"")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        using var process = Process.Start(psi);
        Assert.NotNull(process);
        var stderr = process!.StandardError.ReadToEnd();
        process.WaitForExit(10_000);
        Assert.Equal(0, process.ExitCode, "mklink /J failed: " + stderr);
        try
        {
            var result = sandbox.Guard.ValidateUnderRoot(Path.Combine(junction, "file.txt"));
            Assert.False(result.IsValid);
            Assert.Equal(PathIssue.ReparsePoint, result.Issue);
        }
        finally
        {
            try { Directory.Delete(junction); } catch (IOException) { }
        }
    }

    [Fact]
    public static void PathGuard_RedactPathHidesPersonalAndExternalPaths()
    {
        using var sandbox = new TestSandbox();
        var guard = sandbox.Guard;
        Assert.Equal("<workspace>", guard.RedactPath(sandbox.Root));
        Assert.Equal("<workspace>/logs/app.jsonl", guard.RedactPath(Path.Combine(sandbox.Root, "logs", "app.jsonl")));
        Assert.Equal("<external-path:C:/>", guard.RedactPath("C:\\Games\\Secret\\file.bin"));
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var redactedHome = guard.RedactPath(Path.Combine(home, "Documents", "notes.txt"));
        Assert.Contains("%USERPROFILE%", redactedHome);
        Assert.DoesNotContain("Documents", redactedHome);
        Assert.Equal("(none)", guard.RedactPath(null));
    }

    [Fact]
    public static void Bootstrap_CreatesStandardTreeMarkerAndCleansProbe()
    {
        using var sandbox = new TestSandbox();
        Assert.True(File.Exists(Path.Combine(sandbox.Root, WorkspacePaths.MarkerFileName)));
        Assert.Equal(9, sandbox.Paths.StandardDirectories.Count);
        foreach (var dir in sandbox.Paths.StandardDirectories)
            Assert.True(Directory.Exists(dir), "Missing " + dir);
        Assert.Equal(0, Directory.EnumerateFiles(sandbox.Paths.TempDir, ".write-probe-*").Count());
        var again = WorkspaceBootstrap.Ensure(sandbox.Paths, sandbox.Guard);
        Assert.True(again.Success, again.Error);
        Assert.Equal(9, again.DirectoriesEnsured.Count);
    }

    [Fact]
    public static void TempWorkspace_RemovesItselfAndConfinesFileNames()
    {
        using var sandbox = new TestSandbox();
        string path;
        using (var temp = new TempWorkspace(sandbox.Paths, sandbox.Guard, "unit test!"))
        {
            path = temp.DirectoryPath;
            Assert.True(Directory.Exists(path));
            var file = temp.CreateFile("probe.txt");
            File.WriteAllText(file, "x");
            Assert.True(file.StartsWith(path, StringComparison.OrdinalIgnoreCase));
            Assert.Throws<InvalidOperationException>(() => temp.CreateFile("..\\escape.txt"));
        }
        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public static void TempJanitor_RemovesOnlyStaleDirectories()
    {
        using var sandbox = new TestSandbox();
        var now = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        var old = new TempWorkspace(sandbox.Paths, sandbox.Guard, "stale");
        var fresh = new TempWorkspace(sandbox.Paths, sandbox.Guard, "fresh");
        try
        {
            File.WriteAllText(old.CreateFile("a.txt"), "old");
            Directory.SetLastWriteTimeUtc(old.DirectoryPath, now.UtcDateTime.AddDays(-3));
            var removed = TempJanitor.CleanupStale(sandbox.Paths, sandbox.Guard, TimeSpan.FromDays(1), now);
            Assert.Equal(1, removed);
            Assert.False(Directory.Exists(old.DirectoryPath));
            Assert.True(Directory.Exists(fresh.DirectoryPath));
        }
        finally
        {
            fresh.Dispose();
        }
    }

    [Fact]
    public static void RepositoryAuditor_ReportsStructureWithoutModifyingIt()
    {
        using var sandbox = new TestSandbox();
        var result = RepositoryAuditor.Audit(sandbox.Root, sandbox.Clock);
        Assert.True(result.Exists);
        Assert.False(result.IsGitRepository);
        Assert.True(result.TopLevelDirectoryCount >= 9);
        var logs = result.Entries.Single(e => e.Name == "logs");
        Assert.Contains("generated output", logs.Note ?? string.Empty);
        Assert.Contains(result.Observations, o => o.Contains("marker", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("generated output directory; excluded from source packaging", logs.Note);

        var missing = RepositoryAuditor.Audit(Path.Combine(sandbox.Root, "does-not-exist"), sandbox.Clock);
        Assert.False(missing.Exists);
        Assert.True(missing.Observations.Any(o => o.Contains("does not exist", StringComparison.OrdinalIgnoreCase)));
    }
}
