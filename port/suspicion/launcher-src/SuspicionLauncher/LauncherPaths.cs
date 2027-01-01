namespace Suspicion.Launcher;

/// <summary>Own store layout under %LOCALAPPDATA%\SuspicionVI (never the Suspect launcher's store).</summary>
public sealed class LauncherPaths
{
    public const string StoreFolderName = "SuspicionVI";

    public LauncherPaths(string root)
    {
        Root = Path.GetFullPath(root);
    }

    public string Root { get; }
    public string ConfigDir => Path.Combine(Root, "config");
    public string ConfigFile => Path.Combine(ConfigDir, "suspect.toml");
    public string CustomConfigFile => Path.Combine(ConfigDir, "custom.toml");
    public string SettingsFile => Path.Combine(ConfigDir, "launcher.json");
    public string CacheDir => Path.Combine(Root, "cache");
    /// <summary>Native's own shader cache subtree; kept separate so clearing Classic's cache never clobbers Native's.</summary>
    public string NativeCacheDir => Path.Combine(Root, "native-cache");
    public string DataDir => Path.Combine(Root, "data");
    public string LogsDir => Path.Combine(Root, "logs");
    public string ModsDir => Path.Combine(Root, "mods");
    public string MusicDir => Path.Combine(Root, "music");
    /// <summary>music.html + music.js copied from the launcher's embedded resources on first host use.</summary>
    public string MusicWebDir => Path.Combine(MusicDir, "web");
    /// <summary>WebView2 user-data folder: persistent profile (embed cookies + Spotify session) under the store.</summary>
    public string WebView2Dir => Path.Combine(MusicDir, "webview2");
    /// <summary>DPAPI-protected Spotify tokens (CurrentUser); never in tracked files.</summary>
    public string SpotifyTokenFile => Path.Combine(MusicDir, "spotify-token.dat");
    /// <summary>Written only when the WebView2 host fails to start; diagnostics, never read for logic.</summary>
    public string MusicStatusFile => Path.Combine(MusicDir, "last-error.txt");
    public string BackupsDir => Path.Combine(Root, "backups");
    /// <summary>Timestamped launcher.json snapshots: config\backups\launcher-yyyyMMdd-HHmmss.json.</summary>
    public string SettingsBackupsDir => Path.Combine(ConfigDir, "backups");
    /// <summary>Shared mods folder the engine also discovers on its own (Suspect home). Read-only for us.</summary>
    public string SuspectModsDir
    {
        get
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(local))
                local = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? AppContext.BaseDirectory;
            return Path.Combine(local, "Suspect", "mods");
        }
    }
    public string ScreenshotsDir => Path.Combine(Root, "screenshots");
    public string ReportsDir => Path.Combine(Root, "reports");
    public string StateDir => Path.Combine(Root, "state");
    public string UpdatesDir => Path.Combine(Root, "updates");
    public string ProgressFile => Path.Combine(StateDir, "progress.json");
    public string SessionFile => Path.Combine(StateDir, "session.json");

    public static LauncherPaths Create(string? rootOverride = null)
    {
        if (!string.IsNullOrWhiteSpace(rootOverride))
            return new LauncherPaths(rootOverride);

        var env = Environment.GetEnvironmentVariable("SUSPICION_STORE");
        if (!string.IsNullOrWhiteSpace(env))
            return new LauncherPaths(env);

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(local))
            local = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? AppContext.BaseDirectory;
        var root = Path.Combine(local, StoreFolderName);
        return new LauncherPaths(MigrateLegacyStore(local, root));
    }

    /// <summary>Legacy store folder from before the Suspicion rename; moved once so saves and shader caches carry over.</summary>
    private const string LegacyStoreFolderName = "CompatLabVI";

    private static string MigrateLegacyStore(string local, string root)
    {
        try
        {
            var legacy = Path.Combine(local, LegacyStoreFolderName);
            if (Directory.Exists(root) || !Directory.Exists(legacy))
                return root;

            // One migration at a time when the GUI and a CLI call start together.
            using var mutex = new Mutex(false, @"Local\SuspicionVI.StoreMigration");
            var owned = false;
            try
            {
                try { owned = mutex.WaitOne(TimeSpan.FromSeconds(20)); }
                catch (AbandonedMutexException) { owned = true; }
                if (!owned)
                    return Directory.Exists(root) ? root : legacy;
                if (Directory.Exists(root) || !Directory.Exists(legacy))
                    return Directory.Exists(root) ? root : Directory.Exists(legacy) ? legacy : root;
                return MigrateLocked(legacy, root);
            }
            finally
            {
                if (owned)
                {
                    try { mutex.ReleaseMutex(); }
                    catch (ApplicationException) { }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException)
        {
            return root;
        }
    }

    private static string MigrateLocked(string legacy, string root)
    {
        try
        {
            // Same volume: a rename is instant and keeps the multi-GB cache intact.
            Directory.Move(legacy, root);
            return root;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Cross-volume or a locked file: copy into a staging folder and promote it only when complete,
            // so a half-copied root never shadows the intact legacy store on the next launch.
            var staging = root + ".migrating";
            try
            {
                if (Directory.Exists(staging))
                    Directory.Delete(staging, recursive: true);
                CopyTree(legacy, staging);
                Directory.Move(staging, root);
                return root;
            }
            catch (Exception copyEx) when (copyEx is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                try
                {
                    if (Directory.Exists(staging) && !Directory.Exists(root))
                        Directory.Delete(staging, recursive: true);
                }
                catch (Exception cleanupEx) when (cleanupEx is IOException or UnauthorizedAccessException) { }
                return Directory.Exists(root) ? root : Directory.Exists(legacy) ? legacy : root;
            }
        }
    }

    private static void CopyTree(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var dir in Directory.GetDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, dir)));
        foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            File.Copy(file, Path.Combine(to, Path.GetRelativePath(from, file)), overwrite: true);
    }

    public void EnsureDirectories()
    {
        foreach (var dir in new[] { Root, ConfigDir, CacheDir, DataDir, LogsDir, ModsDir, MusicDir, BackupsDir, ScreenshotsDir, ReportsDir, StateDir, UpdatesDir })
            Directory.CreateDirectory(dir);
    }
}
