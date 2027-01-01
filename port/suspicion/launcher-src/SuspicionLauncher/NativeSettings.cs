using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Suspicion.Launcher;

/// <summary>Resolved installation of Suspect Native: root, starter, shared home, profile and its two INI files.</summary>
public sealed record NativeLayout(
    string Root,
    string StarterExe,
    string HomeDir,
    string ProfileDir,
    string SettingsIni,
    string MenuStyleIni);

/// <summary>Result of writing Fidelity 30 into Native's INIs: layout, detected vendor, files changed and backups made.</summary>
public sealed record NativeApplyResult(
    NativeLayout Layout,
    bool Nvidia,
    bool NvidiaRtx,
    IReadOnlyList<string> ChangedFiles,
    IReadOnlyList<string> Backups);

/// <summary>
/// Suspect Native's installed layout and Fidelity 30 INI writer. Root is %LOCALAPPDATA%\Suspect\native unless
/// SUSPICION_NATIVE_ROOT overrides it (tests only; never the live install from a harness). Native edits are keyed
/// on line-preserving text so comments, unknown keys, sections, BOM and newline style survive every write.
/// </summary>
public static class NativeSettings
{
    public const string RootEnvVar = "SUSPICION_NATIVE_ROOT";
    public const string DefaultRootEnvVar = "SUSPICION_NATIVE_DEFAULT_ROOT";
    public const string SuspectFolderName = "Suspect";
    public const string NativeFolderName = "native";
    public const string BundledFolderName = "native";
    public const string ProfileTitleId = "7952987A";
    public const string StarterName = "suspect-native.exe";
    public const string HomeFolderName = "home";
    public const string DataFolderName = "data";
    public const string SettingsIniName = "settings.ini";
    public const string MenuStyleIniName = "menu_style.ini";
    public const string GraphicsProfilesName = "GraphicsProfiles";
    public const string ConsoleProfile = "series-x";
    public const string RunningGameError = "Close the running game before changing Play Options.";
    private const string SettingsMutexName = @"Local\SuspicionVI.NativeSettings";
    private static readonly object ProvisionLock = new();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkW(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);

    public static string DefaultRoot
    {
        get
        {
            // Test-only redirect so provisioning can be exercised without touching the live %LOCALAPPDATA% root.
            var redirect = Environment.GetEnvironmentVariable(DefaultRootEnvVar);
            if (!string.IsNullOrWhiteSpace(redirect))
                return Path.GetFullPath(redirect.Trim());
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(local))
                local = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? AppContext.BaseDirectory;
            return Path.Combine(local, SuspectFolderName, NativeFolderName);
        }
    }

    /// <summary>
    /// Seeds the default Native root from the runtime bundled beside the launcher (native\ in the ship folder):
    /// first run hardlinks (or copies) the starter and every vendor set, an existing install gets only missing
    /// files merged in, and a default profile is created when none exists. Never overwrites an existing file and
    /// never runs when SUSPICION_NATIVE_ROOT overrides the root (tests / isolated installs).
    /// </summary>
    public static void EnsureBundledInstall()
    {
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(RootEnvVar)))
            return;
        var payload = Path.Combine(AppContext.BaseDirectory, BundledFolderName);
        if (!File.Exists(Path.Combine(payload, StarterName)))
            return;
        lock (ProvisionLock)
        {
            try
            {
                var root = DefaultRoot;
                SeedPayload(payload, root);
                EnsureProfile(root);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                // Leave the missing-file report to Resolve(), which names what is still absent.
            }
        }
    }

    private static void SeedPayload(string payload, string root)
    {
        var rootFull = Path.GetFullPath(root);
        foreach (var dir in Directory.EnumerateDirectories(payload, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(rootFull, Path.GetRelativePath(payload, dir)));
        foreach (var src in Directory.EnumerateFiles(payload, "*", SearchOption.AllDirectories))
        {
            var dst = Path.Combine(rootFull, Path.GetRelativePath(payload, src));
            if (File.Exists(dst))
                continue;
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            if (!CreateHardLinkW(dst, src, IntPtr.Zero))
            {
                // Different volume (or a filesystem without hardlinks): copy through a temp name so an
                // interrupted seed never leaves a truncated DLL that a later run would mistake for present.
                var tmp = dst + ".seed.tmp";
                File.Copy(src, tmp, overwrite: true);
                try { File.Move(tmp, dst, overwrite: false); }
                catch (IOException) { try { File.Delete(tmp); } catch (IOException) { } }
            }
        }
    }

    private static void EnsureProfile(string root)
    {
        if (FindProfileDir(root) is not null)
            return;
        var profile = Path.Combine(root, HomeFolderName, DataFolderName, ProfileTitleId);
        Directory.CreateDirectory(Path.Combine(profile, GraphicsProfilesName));
        var settings = Path.Combine(profile, SettingsIniName);
        if (!File.Exists(settings))
            File.WriteAllText(settings, "[picture]\n", new UTF8Encoding(false));
        var menu = Path.Combine(profile, MenuStyleIniName);
        if (!File.Exists(menu))
            File.WriteAllText(menu, string.Empty, new UTF8Encoding(false));
    }

    public static string ResolveRoot(string? rootOverride = null)
    {
        var dir = !string.IsNullOrWhiteSpace(rootOverride)
            ? rootOverride!
            : Environment.GetEnvironmentVariable(RootEnvVar);
        return Path.GetFullPath(string.IsNullOrWhiteSpace(dir) ? DefaultRoot : dir.Trim());
    }

    /// <summary>
    /// Same rule as Set-VendorProfile.ps1 Find-NativeSettingsDir: direct 8-hex folders under home\data that hold
    /// settings.ini; the first with a GraphicsProfiles folder wins, else the first sorted by name.
    /// </summary>
    public static string? FindProfileDir(string root)
    {
        var dataDir = Path.Combine(root, HomeFolderName, DataFolderName);
        try
        {
            if (!Directory.Exists(dataDir))
                return null;
            var candidates = new List<string>();
            foreach (var dir in Directory.GetDirectories(dataDir))
            {
                var name = Path.GetFileName(dir);
                if (name.Length != 8 || !name.All(Uri.IsHexDigit))
                    continue;
                if (!File.Exists(Path.Combine(dir, SettingsIniName)))
                    continue;
                candidates.Add(dir);
            }
            if (candidates.Count == 0)
                return null;
            candidates.Sort((a, b) => string.Compare(Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase));
            foreach (var candidate in candidates)
                if (Directory.Exists(Path.Combine(candidate, GraphicsProfilesName)))
                    return candidate;
            return candidates[0];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Validates the installed Native layout; throws InvalidOperationException with the user-facing message.</summary>
    public static NativeLayout Resolve(string? rootOverride = null)
    {
        if (string.IsNullOrWhiteSpace(rootOverride))
            EnsureBundledInstall();
        var root = ResolveRoot(rootOverride);
        var starter = Path.Combine(root, StarterName);
        if (!File.Exists(starter))
            throw new InvalidOperationException($"Native engine not found: {starter}. Install Suspect Native once or choose Classic.");
        var profile = FindProfileDir(root);
        if (profile is null)
            throw new InvalidOperationException($"Native profile not initialised under {Path.Combine(root, HomeFolderName, DataFolderName)}. Start Native once, then press PLAY again.");
        return new NativeLayout(
            root,
            starter,
            Path.Combine(root, HomeFolderName),
            profile,
            Path.Combine(profile, SettingsIniName),
            Path.Combine(profile, MenuStyleIniName));
    }

    public static bool IsNvidiaGpu(string? gpuName)
    {
        var name = gpuName ?? string.Empty;
        return name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)
            || name.Contains("GeForce", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Quadro", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>NVIDIA RTX (DLSS + hardware ray tracing class): RTX name plus an NVIDIA brand in the adapter string.</summary>
    public static bool IsNvidiaRtxGpu(string? gpuName) =>
        IsNvidiaGpu(gpuName) && (gpuName ?? string.Empty).Contains("RTX", StringComparison.OrdinalIgnoreCase);

    /// <summary>AMD adapter: Radeon or Ryzen (covers discrete and APU/iGPU).</summary>
    public static bool IsAmdGpu(string? gpuName)
    {
        var name = gpuName ?? string.Empty;
        return name.Contains("AMD", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Radeon", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Ryzen", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Intel adapter: Arc, UHD, Iris or any Intel-named adapter.</summary>
    public static bool IsIntelGpu(string? gpuName)
    {
        var name = gpuName ?? string.Empty;
        return name.Contains("Intel", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Arc ", StringComparison.OrdinalIgnoreCase)
            || name.Contains("UHD", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Iris", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Live GPU adapter name; unavailable hardware reports as empty so the writer takes the FSR path.</summary>
    public static string CurrentGpuName()
    {
        try { return HardwareProbe.Collect().GpuName ?? string.Empty; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or PlatformNotSupportedException or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            return string.Empty;
        }
    }

    public static bool IsAnyGameRunning()
    {
        foreach (var name in new[] { "game_scarlett_master", "suspect-native" })
        {
            try
            {
                var processes = Process.GetProcessesByName(name);
                var any = processes.Length > 0;
                foreach (var process in processes)
                    process.Dispose();
                if (any)
                    return true;
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
            {
            }
        }
        return false;
    }

    /// <summary>
    /// Fidelity 30 in Native's INI words. Keys and allowed values mirror native_settings.rs DEFS: [picture] holds
    /// the standard options, [untested] the upstream At::Untested image keys (no vehicle_* key appears here).
    /// Installed INIs can hold stale 6x/native/off values, so every applicable key is written explicitly.
    /// </summary>
    public static List<(string Section, string Key, string Value)> Fidelity30Options(bool frameGen, bool nvidia, bool rtx, bool amd, bool intel)
    {
        // Vendor-specific upscaler selection: RTX gets DLSS; AMD and Intel get FSR. Native's frame generation
        // rejects XeSS as the upscaler (needs DLSS or FSR), so Intel keeps XeSS only as the FG backend.
        var upscaler = rtx ? "dlss"
            : amd ? "fsr"
            : intel ? "fsr"
            : nvidia ? "fsr"
            : "fsr";
        var frameGenBackend = rtx ? "dlss"
            : amd ? "fsr"
            : intel ? "xess"
            : "fsr";

        var list = new List<(string Section, string Key, string Value)>
        {
            ("picture", "frame_rate", "30"),
            ("picture", "frame_generation", frameGen ? "2x" : "off"),
            ("picture", "upscaler", upscaler),
            ("picture", "upscaler_mode", "quality"),
            ("picture", "ray_tracing", rtx ? "hardware" : "off"),
            ("picture", "motion_blur", "off"),
            ("picture", "vignette", "off"),
            ("picture", "aim_vignette", "off"),
        };
        if (rtx)
        {
            list.Add(("picture", "ray_reconstruction", "on"));
            list.Add(("picture", "neural_rendering", "off"));
        }
        if (nvidia)
            list.Add(("picture", "reflex", "boost"));
        // Frame generation is off by default; frame_generator only changes when the user enables 2x.
        // dlss_preset/rr_preset are omitted: Native expects k/j/m/l or d/e, Classic's "default" is invalid.
        if (frameGen)
            list.Add(("picture", "frame_generator", frameGenBackend));

        // Fidelity 30 load budget: hardware ray tracing and DLSS Quality stay on; the expensive secondary
        // layers (RT secondary rays, GI, tessellation, volumetrics, water, hair, props textures, object
        // detail) drop to low/medium so an 8 GB RTX card and 16 GB host hold an average 30 fps.
        list.AddRange(
        [
            ("untested", "object_detail_distance", "0.5"),
            ("untested", "reflection_quality", "medium"),
            ("untested", "mirror_quality", "low"),
            ("untested", "directional_shadow_quality", "low"),
            ("untested", "local_shadow_quality", "low"),
            ("untested", "shadow_soft_shadows", "low"),
            ("untested", "bvh_quality", "medium"),
            ("untested", "global_illumination_quality", "low"),
            ("untested", "rt_local_shadows", "low"),
            ("untested", "rt_directional_shadows", "low"),
            ("untested", "rt_lod_light_shadows", "off"),
            ("untested", "rt_dynamic_shadows", "off"),
            ("untested", "directional_screen_space_shadow_quality", "1"),
            ("untested", "shadow_alpha_shadow_quality", "low"),
            ("untested", "shadow_alpha_tinted_shadows", "off"),
            ("untested", "shadow_grass_shadows", "low"),
            ("untested", "shadow_particle_shadows", "off"),
            ("untested", "lighting_quality", "medium"),
            ("untested", "particle_quality", "low"),
            ("untested", "tessellation", "low"),
            ("untested", "subsurface_scatter_quality", "low"),
            ("untested", "decal_quality", "low"),
            ("untested", "hair_simulation_quality", "low"),
            ("untested", "hair_gpu_memory_budget", "low"),
            ("untested", "deepsurface_quality", "low"),
            ("untested", "fur_display_quality", "low"),
            ("untested", "damage_models_enabled", "on"),
            ("untested", "decoration_texture_shift", "0"),
            ("untested", "texture_upgrades_a_frame", "10"),
            ("untested", "people_props_texture_limit", "low"),
            ("untested", "weapon_texture_limit", "medium"),
            ("untested", "texture_streaming_quality", "medium"),
            ("untested", "volumetrics_lighting_quality", "low"),
            ("untested", "volumetrics_raymarch_resolution_unclamped", "off"),
            ("untested", "water_lighting_quality", "low"),
            ("untested", "water_simulation_quality", "low"),
            ("untested", "water_surface_wave_sim_quality", "low"),
            ("untested", "timecycle_quality", "medium"),
            ("untested", "tree_quality", "low"),
            ("untested", "imposter_quality", "low"),
            ("untested", "grass_lod", "0.5"),
        ]);
        return list;
    }

    /// <summary>menu_style.ini Fidelity 30 keys: Series X console, tearing off, 16x aniso.</summary>
    public static List<(string Key, string Value)> MenuFidelity30Options() =>
    [
        ("console", ConsoleProfile),
        ("tearing", "0"),
        ("aniso", "16"),
    ];

    /// <summary>Writes Native Fidelity 30 into settings.ini and menu_style.ini for the resolved install.</summary>
    public static NativeApplyResult ApplyFidelity30(LauncherPaths paths, bool frameGen, string? rootOverride = null, string? gpuName = null)
    {
        if (IsAnyGameRunning())
            throw new InvalidOperationException(RunningGameError);
        var layout = Resolve(rootOverride);
        var gpu = gpuName ?? CurrentGpuName();
        var nvidia = IsNvidiaGpu(gpu);
        var rtx = IsNvidiaRtxGpu(gpu);
        var amd = IsAmdGpu(gpu);
        var intel = IsIntelGpu(gpu);
        return ApplyFidelity30(paths, layout, frameGen, nvidia, rtx, amd, intel);
    }

    private static NativeApplyResult ApplyFidelity30(LauncherPaths paths, NativeLayout layout, bool frameGen, bool nvidia, bool rtx, bool amd, bool intel)
    {
        var settingsOptions = Fidelity30Options(frameGen, nvidia, rtx, amd, intel);
        var menuOptions = MenuFidelity30Options();

        var profileName = Path.GetFileName(layout.ProfileDir);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var changed = new List<string>();
        var backups = new List<string>();

        using var mutex = new Mutex(false, SettingsMutexName);
        var owned = false;
        try
        {
            try { owned = mutex.WaitOne(TimeSpan.FromSeconds(20)); }
            catch (AbandonedMutexException) { owned = true; }
            if (!owned)
                throw new InvalidOperationException("Native settings are being written by another Suspicion process; try again.");

            ApplyFile(layout.SettingsIni, layout.ProfileDir, settingsOptions,
                Path.Combine(paths.BackupsDir, $"native-{profileName}-settings-{stamp}.ini"), changed, backups);
            ApplyFile(layout.MenuStyleIni, layout.ProfileDir, menuOptions.Select(o => (string.Empty, o.Key, o.Value)).ToList(),
                Path.Combine(paths.BackupsDir, $"native-{profileName}-menu-style-{stamp}.ini"), changed, backups);
        }
        finally
        {
            if (owned)
            {
                try { mutex.ReleaseMutex(); }
                catch (ApplicationException) { }
            }
        }
        return new NativeApplyResult(layout, nvidia, rtx, changed, backups);
    }

    private static void ApplyFile(
        string path,
        string profileDir,
        IReadOnlyList<(string Section, string Key, string Value)> options,
        string backupPath,
        List<string> changed,
        List<string> backups)
    {
        var before = ReadIniText(path);
        var after = before;
        foreach (var (section, key, value) in options)
            after = SetIniValue(after, section, key, value);
        if (string.Equals(before, after, StringComparison.Ordinal))
            return;

        try
        {
            if (File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(backupPath)!);
                var unique = UniqueBackupPath(backupPath);
                File.Copy(path, unique, overwrite: false);
                backups.Add(unique);
            }
            Directory.CreateDirectory(profileDir);
            var tmp = Path.Combine(profileDir, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp");
            File.WriteAllText(tmp, after, new UTF8Encoding(false));
            File.Move(tmp, path, overwrite: true);
            changed.Add(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            throw new InvalidOperationException($"Could not write {path}: {ex.Message}", ex);
        }
    }

    private static string UniqueBackupPath(string wanted)
    {
        if (!File.Exists(wanted))
            return wanted;
        var dir = Path.GetDirectoryName(wanted)!;
        var stem = Path.GetFileNameWithoutExtension(wanted);
        var ext = Path.GetExtension(wanted);
        for (var n = 2; ; n++)
        {
            var candidate = Path.Combine(dir, $"{stem}-{n}{ext}");
            if (!File.Exists(candidate))
                return candidate;
        }
    }

    /// <summary>
    /// Reads an INI as UTF-8 preserving a leading BOM (as U+FEFF) and exact line endings. Only a missing file is
    /// empty; read failures propagate (fail-closed) so a locked INI is never overwritten as if it were absent.
    /// </summary>
    public static string ReadIniText(string path)
    {
        if (!File.Exists(path))
            return string.Empty;
        try
        {
            var bytes = File.ReadAllBytes(path);
            var hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            var text = Encoding.UTF8.GetString(bytes, hasBom ? 3 : 0, bytes.Length - (hasBom ? 3 : 0));
            return hasBom ? "\uFEFF" + text : text;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new InvalidOperationException($"Could not read {path}: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Returns `text` with `key = value` set in `section` (empty section = menu_style.ini flat top level).
    /// The last matching line in that section is replaced in place keeping its line ending; a missing key is
    /// appended after the last entry of its section, creating the section at the end of the file when absent.
    /// BOM, comments, unknown keys, other sections and the original newline style are untouched.
    /// </summary>
    public static string SetIniValue(string? text, string? section, string key, string value)
    {
        text ??= string.Empty;
        var hasBom = text.StartsWith('\uFEFF');
        var body = hasBom ? text[1..] : text;
        var newline = body.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = ParseIniLines(body);
        var replacement = $"{key} = {value}";
        var menu = string.IsNullOrEmpty(section);

        if (menu)
        {
            var match = -1;
            for (var i = 0; i < lines.Count; i++)
            {
                if (IsSectionHeader(lines[i].Content, out _))
                    break;
                if (TryEntry(lines[i].Content, out var entryKey, out _) && string.Equals(entryKey, key, StringComparison.OrdinalIgnoreCase))
                    match = i;
            }
            if (match >= 0)
                lines[match] = lines[match] with { Content = replacement };
            else
                AppendLine(lines, replacement, newline);
        }
        else
        {
            var header = -1;
            for (var i = 0; i < lines.Count; i++)
            {
                if (IsSectionHeader(lines[i].Content, out var name) && string.Equals(name, section, StringComparison.OrdinalIgnoreCase))
                {
                    header = i;
                    break;
                }
            }
            if (header < 0)
            {
                AppendLine(lines, $"[{section}]", newline);
                AppendLine(lines, replacement, newline);
            }
            else
            {
                var end = lines.Count;
                for (var i = header + 1; i < lines.Count; i++)
                {
                    if (IsSectionHeader(lines[i].Content, out _))
                    {
                        end = i;
                        break;
                    }
                }
                var match = -1;
                var lastEntry = header;
                for (var i = header + 1; i < end; i++)
                {
                    if (!TryEntry(lines[i].Content, out var entryKey, out _))
                        continue;
                    lastEntry = i;
                    if (string.Equals(entryKey, key, StringComparison.OrdinalIgnoreCase))
                        match = i;
                }
                if (match >= 0)
                    lines[match] = lines[match] with { Content = replacement };
                else
                    InsertLine(lines, lastEntry + 1, replacement, newline);
            }
        }

        var result = string.Concat(lines.Select(l => l.Content + l.Ending));
        return hasBom ? "\uFEFF" + result : result;
    }

    private sealed record IniLine(string Content, string Ending);

    private static List<IniLine> ParseIniLines(string body)
    {
        var lines = new List<IniLine>();
        var start = 0;
        while (start < body.Length)
        {
            var nl = body.IndexOf('\n', start);
            if (nl < 0)
            {
                lines.Add(new IniLine(body[start..], string.Empty));
                break;
            }
            var contentEnd = nl > start && body[nl - 1] == '\r' ? nl - 1 : nl;
            var ending = body[contentEnd..(nl + 1)];
            lines.Add(new IniLine(body[start..contentEnd], ending));
            start = nl + 1;
        }
        return lines;
    }

    private static void AppendLine(List<IniLine> lines, string content, string newline)
    {
        if (lines.Count > 0 && lines[^1].Ending.Length == 0)
            lines[^1] = lines[^1] with { Ending = newline };
        lines.Add(new IniLine(content, newline));
    }

    private static void InsertLine(List<IniLine> lines, int index, string content, string newline)
    {
        if (index > 0 && lines[index - 1].Ending.Length == 0)
            lines[index - 1] = lines[index - 1] with { Ending = newline };
        lines.Insert(index, new IniLine(content, newline));
    }

    private static bool IsSectionHeader(string line, out string name)
    {
        var t = line.Trim().TrimStart('\uFEFF');
        if (t.Length >= 2 && t[0] == '[' && t[^1] == ']')
        {
            name = t[1..^1].Trim();
            return true;
        }
        name = string.Empty;
        return false;
    }

    private static bool TryEntry(string line, out string key, out string value)
    {
        key = string.Empty;
        value = string.Empty;
        var t = line.TrimStart('\uFEFF').Trim();
        if (t.Length == 0 || t[0] is ';' or '#' or '[')
            return false;
        var eq = t.IndexOf('=');
        if (eq <= 0)
            return false;
        key = t[..eq].Trim();
        var rest = t[(eq + 1)..];
        var cut = rest.IndexOfAny([';', '#']);
        value = (cut >= 0 ? rest[..cut] : rest).Trim();
        return true;
    }
}
