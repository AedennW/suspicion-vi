using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text.Json;

namespace Suspicion.Launcher;

internal sealed record SkippedFile(string File, string Why);
internal sealed record ReplacedFile(string File, string Of);

/// <summary>What would become of what was given, before anything is copied into the mods folder.</summary>
internal sealed class ModLook
{
    public string Name { get; init; } = "";
    /// <summary>Candidate folders that could be the mod when there is more than one.</summary>
    public IReadOnlyList<string> Bases { get; init; } = [];
    public IReadOnlyList<string> Files { get; init; } = [];
    public IReadOnlyList<ReplacedFile> Replaces { get; init; } = [];
    /// <summary>Settings files the player already changed; the mod's own goes beside them as &lt;name&gt;.new.</summary>
    public IReadOnlyList<string> Kept { get; init; } = [];
    public IReadOnlyList<SkippedFile> Skipped { get; init; } = [];
    /// <summary>It brings xinput1_4.dll, a loader of its own.</summary>
    public bool Loader { get; init; }
}

internal sealed class ModRecord
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string AddedUtc { get; set; } = "";
    public List<string> Files { get; set; } = [];
}

internal sealed record ModAdded(string Id, string BackupDir, ModLook Look);

public sealed record ModConflict(string RelativePath, IReadOnlyList<string> ModIds, IReadOnlyList<string> ModNames);

public sealed record ModConflictReport(IReadOnlyList<ModConflict> Files, IReadOnlyList<string> ModIds);

/// <summary>One dropped or picked mod while its look is pending; owns the staging folder for archives.</summary>
internal sealed class PreparedMod : IDisposable
{
    public string Name { get; set; } = "";
    public Dictionary<string, string> Entries { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? StagingDir { get; set; }
    public string? Error { get; set; }
    public ModLook? Look { get; set; }
    public string ChosenBase { get; set; } = "";

    public void Dispose()
    {
        try
        {
            if (StagingDir is not null && Directory.Exists(StagingDir))
                Directory.Delete(StagingDir, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        StagingDir = null;
    }
}

/// <summary>
/// Mods in our own store's mods folder: look first, put in, switch libraries off and on, remove to backups.
/// The shared %LOCALAPPDATA%\Suspect\mods folder is never written to.
/// </summary>
internal sealed class ModsManager
{
    public const long MaxUnpackedBytes = 1L << 30;
    public const int MaxArchiveEntries = 20_000;

    private static readonly string[] ProgramExtensions =
    [
        ".exe", ".bat", ".cmd", ".ps1", ".vbs", ".msi", ".lnk", ".com", ".scr", ".pif", ".cpl", ".jse", ".vbe",
        ".wsf", ".wsh", ".hta", ".reg", ".url", ".scf", ".psm1", ".ps1xml", ".msp", ".mst", ".msix", ".appx",
        ".jar", ".inf", ".chm", ".msc", ".ws", ".wsc", ".sct", ".gadget", ".diagcab",
    ];

    private static readonly string[] SettingsExtensions = [".ini", ".json", ".toml", ".cfg", ".yaml", ".yml", ".xml", ".txt"];

    private readonly LauncherPaths _paths;
    private readonly string _notesFile;
    private List<ModRecord> _mods = [];

    public ModsManager(LauncherPaths paths)
    {
        _paths = paths;
        _notesFile = Path.Combine(paths.DataDir, "mods.json");
        LoadNotes();
    }

    public string ModsDir => _paths.ModsDir;
    public IReadOnlyList<ModRecord> Records => _mods;

    /// <summary>Re-read data\mods.json from disk so external edits and shared-folder changes show up without a restart.</summary>
    public void Reload()
    {
        _mods = [];
        LoadNotes();
    }

    // ---------- notes ----------

    private void LoadNotes()
    {
        try
        {
            if (!File.Exists(_notesFile))
                return;
            var loaded = JsonSerializer.Deserialize<List<ModRecord>>(File.ReadAllText(_notesFile), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (loaded is not null)
                _mods = loaded.Where(m => !string.IsNullOrWhiteSpace(m.Id) && m.Files is { Count: > 0 }).ToList();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            _mods = [];
        }
    }

    private void SaveNotes()
    {
        try
        {
            Directory.CreateDirectory(_paths.DataDir);
            var temp = _notesFile + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(_mods, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, _notesFile, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private ModRecord? OwnerOf(string rel)
    {
        foreach (var mod in _mods)
        {
            if (mod.Files.Any(f => string.Equals(f, rel, StringComparison.OrdinalIgnoreCase)))
                return mod;
        }
        return null;
    }

    public bool IsOwned(string rel) => OwnerOf(rel) is not null;

    public static bool IsLibraryFile(string rel)
    {
        var ext = Path.GetExtension(rel);
        return ext.Equals(".dll", StringComparison.OrdinalIgnoreCase) || ext.Equals(".asi", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsLibraryEntry(string name)
    {
        if (IsLibraryFile(name))
            return true;
        if (!name.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase))
            return false;
        var stem = name[..^".disabled".Length];
        return IsLibraryFile(stem);
    }

    public bool IsActive(ModRecord mod) =>
        mod.Files.Any(f => IsLibraryFile(f) && File.Exists(Path.Combine(_paths.ModsDir, f.Replace('/', Path.DirectorySeparatorChar))));

    // ---------- conflicts ----------

    private static string NormalizeRelative(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
            return string.Empty;
        var parts = raw.Replace('/', '\\').Split('\\', StringSplitOptions.RemoveEmptyEntries);
        return string.Join('\\', parts);
    }

    /// <summary>Game-relative files claimed by two or more records. Asset mods count too, so IsActive is not the filter.</summary>
    public ModConflictReport Conflicts()
    {
        var byPath = new Dictionary<string, List<(string Id, string Name)>>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        foreach (var mod in _mods)
        {
            if (string.IsNullOrWhiteSpace(mod.Id) || mod.Files is null)
                continue;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in mod.Files)
            {
                var rel = NormalizeRelative(raw);
                if (rel.Length == 0 || !seen.Add(rel))
                    continue;
                if (!byPath.TryGetValue(rel, out var owners))
                {
                    owners = [];
                    byPath[rel] = owners;
                    order.Add(rel);
                }
                if (!owners.Any(o => string.Equals(o.Id, mod.Id, StringComparison.OrdinalIgnoreCase)))
                    owners.Add((mod.Id, string.IsNullOrWhiteSpace(mod.Name) ? mod.Id : mod.Name));
            }
        }
        var files = new List<ModConflict>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rel in order)
        {
            var owners = byPath[rel];
            if (owners.Count < 2)
                continue;
            files.Add(new ModConflict(rel, owners.Select(o => o.Id).ToList(), owners.Select(o => o.Name).ToList()));
            foreach (var owner in owners)
                ids.Add(owner.Id);
        }
        files.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.RelativePath, b.RelativePath));
        return new ModConflictReport(files, ids.OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToList());
    }

    // ---------- prepare (look before copying) ----------

    public List<PreparedMod> PrepareAll(IReadOnlyList<string> paths)
    {
        var result = new List<PreparedMod>();
        var loose = new List<string>();
        foreach (var raw in paths)
        {
            var path = (raw ?? string.Empty).Trim();
            if (path.Length == 0)
                continue;
            bool isFile, isDir;
            string ext;
            try
            {
                isFile = File.Exists(path);
                isDir = Directory.Exists(path);
                ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
            {
                result.Add(Failed(Path.GetFileName(path), "That path cannot be read."));
                continue;
            }
            if (!isFile && !isDir)
            {
                result.Add(Failed(Path.GetFileName(path), "That file is no longer there."));
                continue;
            }
            if (isFile && ext is "zip" or "7z" or "rar")
                result.Add(PrepareArchive(path, ext));
            else if (isDir)
                result.Add(PrepareFolder(path));
            else
                loose.Add(path);
        }
        if (loose.Count > 0)
            result.Add(PrepareLooseFiles(loose));
        return result;
    }

    private static PreparedMod Failed(string name, string error) => new() { Name = name, Error = error };

    private PreparedMod PrepareFolder(string path)
    {
        var full = Path.GetFullPath(path);
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(full));
        if (string.IsNullOrWhiteSpace(name))
            name = "mod";
        var prepared = new PreparedMod { Name = name };
        try
        {
            long total = 0;
            var count = 0;
            var stack = new Stack<string>();
            stack.Push(full);
            while (stack.Count > 0)
            {
                var dir = stack.Pop();
                foreach (var info in new DirectoryInfo(dir).EnumerateFileSystemInfos())
                {
                    if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                        continue;
                    if (info is DirectoryInfo sub)
                    {
                        if (IsMacJunk(sub.Name + "/"))
                            continue;
                        stack.Push(sub.FullName);
                        continue;
                    }
                    var rel = Path.GetRelativePath(full, info.FullName).Replace('\\', '/');
                    if (IsMacJunk(rel))
                        continue;
                    if (++count > MaxArchiveEntries)
                    {
                        prepared.Dispose();
                        return Failed(name, "That folder has too many files to add (limit 20,000).");
                    }
                    total += ((FileInfo)info).Length;
                    if (total > MaxUnpackedBytes)
                    {
                        prepared.Dispose();
                        return Failed(name, "That folder is too large to add (limit 1 GB).");
                    }
                    if (!SafeRelative(rel))
                    {
                        prepared.Dispose();
                        return Failed(name, "That folder contains a file name the mods folder cannot take.");
                    }
                    prepared.Entries[rel] = info.FullName;
                }
            }
            if (prepared.Entries.Count == 0)
            {
                prepared.Dispose();
                return Failed(name, "That folder is empty.");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            prepared.Dispose();
            return Failed(name, "Could not read that folder: " + ex.Message);
        }
        ResolveBase(prepared);
        return prepared;
    }

    private PreparedMod PrepareLooseFiles(List<string> files)
    {
        var prepared = new PreparedMod();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var firstLibrary = string.Empty;
        foreach (var file in files)
        {
            var fileName = Path.GetFileName(file);
            if (string.IsNullOrEmpty(fileName) || IsMacJunk(fileName))
                continue;
            if (!SafeRelative(fileName))
                return Failed(fileName, "That file name cannot go in the mods folder.");
            if (!names.Add(fileName))
            {
                prepared.Dispose();
                return Failed(fileName, "Two files with the same name were dropped together.");
            }
            prepared.Entries[fileName] = file;
            if (firstLibrary.Length == 0 && IsLibraryFile(fileName))
                firstLibrary = Path.GetFileNameWithoutExtension(fileName);
        }
        if (prepared.Entries.Count == 0)
            return Failed("mod", "Nothing to add.");
        prepared.Name = files.Count == 1
            ? Path.GetFileNameWithoutExtension(files[0])
            : firstLibrary.Length > 0 ? firstLibrary : "mod";
        ResolveBase(prepared);
        return prepared;
    }

    private PreparedMod PrepareArchive(string path, string kind)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        var prepared = new PreparedMod { Name = name };
        try
        {
            var staging = Path.Combine(_paths.StateDir, "mods-stage-" + Guid.NewGuid().ToString("N")[..10]);
            Directory.CreateDirectory(staging);
            prepared.StagingDir = staging;
            var work = Path.Combine(staging, "mod");
            Directory.CreateDirectory(work);
            var error = kind == "zip" ? UnpackZip(path, work, prepared) : UnpackTar(path, kind, work, prepared);
            if (error is not null)
            {
                prepared.Dispose();
                return Failed(name, error);
            }
            if (prepared.Entries.Count == 0)
            {
                prepared.Dispose();
                return Failed(name, "That archive is empty.");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            prepared.Dispose();
            return Failed(name, "Could not read that archive: " + ex.Message);
        }
        ResolveBase(prepared);
        return prepared;
    }

    private string? UnpackZip(string path, string work, PreparedMod prepared)
    {
        var info = new FileInfo(path);
        if (info.Length > MaxUnpackedBytes)
            return "That archive is too large to add (limit 1 GB).";
        using var archive = ZipFile.OpenRead(path);
        long total = 0;
        var count = 0;
        foreach (var entry in archive.Entries)
        {
            var rel = entry.FullName.Replace('\\', '/').TrimStart('/');
            if (rel.Length == 0 || rel.EndsWith('/') || IsMacJunk(rel))
                continue;
            // Unix symlink mode bits in the upper 16 bits of the external attributes.
            if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                return "That archive contains links, which are not unpacked.";
            if (!SafeRelative(rel))
                return "That archive contains a file name the mods folder cannot take.";
            if (++count > MaxArchiveEntries)
                return "That archive has too many files to add (limit 20,000).";
            total += entry.Length;
            if (total > MaxUnpackedBytes)
                return "That archive unpacks to more than 1 GB.";
            var dest = Path.GetFullPath(Path.Combine(work, rel.Replace('/', Path.DirectorySeparatorChar)));
            if (!dest.StartsWith(work + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return "That archive contains a path outside its own folder.";
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            using (var input = entry.Open())
            using (var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                CopyBounded(input, output, MaxUnpackedBytes - (total - entry.Length));
            }
            prepared.Entries[rel] = dest;
        }
        return null;
    }

    private static void CopyBounded(Stream input, Stream output, long allowance)
    {
        var buffer = new byte[81920];
        long written = 0;
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            written += read;
            if (written > allowance)
                throw new InvalidDataException("archive entry is larger than its listing");
            output.Write(buffer, 0, read);
        }
    }

    private string? UnpackTar(string path, string kind, string work, PreparedMod prepared)
    {
        // Only a real 7z or rar goes to tar.exe (libarchive); it accepts other formats too.
        var magic = new byte[6];
        int got;
        using (var probe = File.OpenRead(path))
            got = probe.Read(magic, 0, magic.Length);
        var is7z = got >= 6 && magic.AsSpan(0, 6).SequenceEqual(new byte[] { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C });
        var isRar = got >= 6 && magic.AsSpan(0, 6).SequenceEqual(new byte[] { 0x52, 0x61, 0x72, 0x21, 0x1A, 0x07 });
        if ((kind == "7z" && !is7z) || (kind == "rar" && !isRar))
            return $"That file is not a real {kind} archive.";
        var tar = Path.Combine(Environment.SystemDirectory, "tar.exe");
        if (!File.Exists(tar))
            return $"{kind.ToUpperInvariant()} archives need Windows' tar.exe; unpack it and drop the folder instead.";
        var psi = new ProcessStartInfo(tar)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        psi.ArgumentList.Add("-xf");
        psi.ArgumentList.Add(path);
        psi.ArgumentList.Add("-C");
        psi.ArgumentList.Add(work);
        using var proc = Process.Start(psi);
        if (proc is null)
            return "Could not start tar.exe to unpack that archive.";
        _ = proc.StandardOutput.ReadToEndAsync();
        _ = proc.StandardError.ReadToEndAsync();
        if (!proc.WaitForExit(120_000))
        {
            try { proc.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            return "Unpacking that archive took too long and was stopped.";
        }
        if (proc.ExitCode != 0)
            return "That archive could not be unpacked (damaged or unsupported).";
        long total = 0;
        var count = 0;
        var stack = new Stack<string>();
        stack.Push(work);
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            foreach (var info in new DirectoryInfo(dir).EnumerateFileSystemInfos())
            {
                if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    return "That archive contains links, which are not unpacked.";
                if (info is DirectoryInfo sub)
                {
                    if (!IsMacJunk(sub.Name + "/"))
                        stack.Push(sub.FullName);
                    continue;
                }
                var rel = Path.GetRelativePath(work, info.FullName).Replace('\\', '/');
                if (IsMacJunk(rel))
                    continue;
                if (++count > MaxArchiveEntries)
                    return "That archive has too many files to add (limit 20,000).";
                total += ((FileInfo)info).Length;
                if (total > MaxUnpackedBytes)
                    return "That archive unpacks to more than 1 GB.";
                if (!SafeRelative(rel))
                    return "That archive contains a file name the mods folder cannot take.";
                prepared.Entries[rel] = info.FullName;
            }
        }
        return null;
    }

    // ---------- base selection and look ----------

    private void ResolveBase(PreparedMod prepared)
    {
        var libraries = prepared.Entries.Keys
            .Where(rel => !IsMacJunk(rel) && IsLibraryFile(rel) && !IsNvidia(Path.GetFileName(rel)))
            .ToList();
        if (libraries.Count == 0)
        {
            prepared.Error = prepared.Entries.Keys.Any(rel => IsNvidia(Path.GetFileName(rel)))
                ? "That only brings NVIDIA libraries (nvngx_* or sl.*); they belong in the game's DLSS folders, not the mods folder."
                : "No loadable mod files (.dll or .asi) were found in what you gave.";
            return;
        }
        var depth = libraries.Min(rel => Depth(DirOf(rel)));
        var bases = libraries
            .Select(DirOf)
            .Where(dir => Depth(dir) == depth)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(dir => dir, StringComparer.OrdinalIgnoreCase)
            .ToList();
        prepared.ChosenBase = string.Empty;
        if (bases.Count == 1)
        {
            BuildLook(prepared, bases[0], explicitBase: false);
            return;
        }
        // Several folders could be the mod: show the choices first.
        prepared.Look = new ModLook { Name = prepared.Name, Bases = bases };
    }

    /// <summary>Chooses one of the candidate base folders and computes the look. False when the choice is still open.</summary>
    public bool ChooseBase(PreparedMod prepared, string baseFolder)
    {
        if (prepared.Error is not null)
            return false;
        var libraries = prepared.Entries.Keys
            .Where(rel => !IsMacJunk(rel) && IsLibraryFile(rel) && !IsNvidia(Path.GetFileName(rel)))
            .ToList();
        var depth = libraries.Min(rel => Depth(DirOf(rel)));
        var bases = libraries.Select(DirOf).Where(dir => Depth(dir) == depth).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (bases.Count == 0)
            return false;
        string chosen;
        if (string.IsNullOrEmpty(baseFolder))
        {
            if (bases.Count != 1)
            {
                prepared.Look = new ModLook { Name = prepared.Name, Bases = bases };
                return false;
            }
            chosen = bases[0];
            BuildLook(prepared, chosen, explicitBase: false);
            return true;
        }
        var match = bases.FirstOrDefault(b => string.Equals(b, baseFolder.Trim('/'), StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            prepared.Error = "That folder is not one of the mod's folders.";
            return false;
        }
        BuildLook(prepared, match, explicitBase: bases.Count > 1);
        return true;
    }

    private void BuildLook(PreparedMod prepared, string baseFolder, bool explicitBase)
    {
        var lookName = prepared.Name;
        if (explicitBase)
        {
            var leaf = baseFolder.Split('/').LastOrDefault(s => s.Length > 0);
            if (!string.IsNullOrEmpty(leaf))
                lookName = leaf;
        }
        var files = new List<string>();
        var replaces = new List<ReplacedFile>();
        var kept = new List<string>();
        var skipped = new List<SkippedFile>();
        foreach (var rel in prepared.Entries.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
        {
            if (IsMacJunk(rel))
                continue;
            string inside;
            if (baseFolder.Length == 0)
            {
                inside = rel;
            }
            else if (rel.StartsWith(baseFolder + "/", StringComparison.OrdinalIgnoreCase))
            {
                inside = rel[(baseFolder.Length + 1)..];
            }
            else
            {
                continue;
            }
            if (inside.Length == 0)
                continue;
            if (IsProgram(inside))
            {
                skipped.Add(new SkippedFile(inside, "program"));
                continue;
            }
            if (!inside.Contains('/') && IsNvidia(inside))
            {
                skipped.Add(new SkippedFile(inside, "nvidia"));
                continue;
            }
            if (inside.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase))
            {
                skipped.Add(new SkippedFile(inside, "off"));
                continue;
            }
            files.Add(inside);
            var existing = Path.Combine(_paths.ModsDir, inside.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(existing) || Directory.Exists(existing))
            {
                var owner = OwnerOf(inside);
                if (owner is null && IsSettings(inside))
                    kept.Add(inside);
                else
                    replaces.Add(new ReplacedFile(inside, owner?.Name ?? string.Empty));
            }
        }
        prepared.ChosenBase = baseFolder;
        prepared.Look = new ModLook
        {
            Name = lookName,
            Files = files,
            Replaces = replaces,
            Kept = kept,
            Skipped = skipped,
            Loader = files.Any(f => !f.Contains('/') && f.Equals("xinput1_4.dll", StringComparison.OrdinalIgnoreCase)),
        };
    }

    // ---------- add / set / remove ----------

    public (ModAdded? Added, string? Error) Commit(PreparedMod prepared, bool replace)
    {
        if (prepared.Error is not null)
            return (null, prepared.Error);
        var look = prepared.Look;
        if (look is null || look.Bases.Count > 0 || look.Files.Count == 0)
            return (null, "Choose which folder is the mod first.");
        if (look.Replaces.Count > 0 && !replace)
            return (null, "That mod replaces files that are already there.");
        var baseFolder = prepared.ChosenBase;
        var modsDir = _paths.ModsDir;
        var stamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var backupDir = Path.Combine(_paths.BackupsDir, $"mods-{stamp}");
        if (Directory.Exists(backupDir))
            backupDir = Path.Combine(_paths.BackupsDir, $"mods-{stamp}-{Guid.NewGuid().ToString("N")[..4]}");
        var copied = new List<string>();
        var moved = new List<(string From, string To)>();
        try
        {
            Directory.CreateDirectory(modsDir);
            var installed = new List<string>();
            foreach (var file in look.Files)
            {
                var sourceKey = baseFolder.Length == 0 ? file : baseFolder + "/" + file;
                if (!prepared.Entries.TryGetValue(sourceKey, out var source))
                    throw new FileNotFoundException("Missing prepared file: " + file);
                var isKept = look.Kept.Contains(file, StringComparer.OrdinalIgnoreCase);
                var targetRel = isKept ? file + ".new" : file;
                var target = Path.Combine(modsDir, targetRel.Replace('/', Path.DirectorySeparatorChar));
                var targetDir = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(targetDir))
                    Directory.CreateDirectory(targetDir);
                if (File.Exists(target))
                {
                    var backupTarget = Path.Combine(backupDir, targetRel.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(backupTarget)!);
                    File.Move(target, backupTarget, overwrite: true);
                    moved.Add((backupTarget, target));
                }
                var temp = target + ".part";
                File.Copy(source, temp, overwrite: true);
                File.Move(temp, target, overwrite: true);
                copied.Add(target);
                installed.Add(targetRel);
            }
            var id = stamp.ToString();
            var suffix = 1;
            while (_mods.Any(m => m.Id == id))
                id = $"{stamp}-{++suffix}";
            var record = new ModRecord
            {
                Id = id,
                Name = look.Name,
                AddedUtc = DateTime.UtcNow.ToString("O"),
                Files = installed,
            };
            _mods.Add(record);
            SaveNotes();
            return (new ModAdded(id, moved.Count > 0 ? backupDir : string.Empty, look), null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            // Put back what was moved and drop what was copied; the mods folder stays as it was.
            foreach (var path in copied)
            {
                try { if (File.Exists(path)) File.Delete(path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            foreach (var (from, to) in moved)
            {
                try
                {
                    if (File.Exists(from) && !File.Exists(to))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                        File.Move(from, to, overwrite: true);
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            try
            {
                if (Directory.Exists(backupDir) && !Directory.EnumerateFileSystemEntries(backupDir).Any())
                    Directory.Delete(backupDir);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return (null, "Could not put the mod in: " + ex.Message);
        }
    }

    /// <summary>Turns a tracked mod's libraries on or off by renaming them to &lt;name&gt;.disabled.</summary>
    public string? SetMod(string id, bool on)
    {
        var record = _mods.FirstOrDefault(m => m.Id == id);
        if (record is null)
            return "That mod is no longer listed.";
        var modsDir = _paths.ModsDir;
        try
        {
            foreach (var file in record.Files.Where(IsLibraryFile))
            {
                var active = Path.Combine(modsDir, file.Replace('/', Path.DirectorySeparatorChar));
                var off = active + ".disabled";
                if (on)
                {
                    if (!File.Exists(active) && File.Exists(off))
                        File.Move(off, active);
                }
                else if (File.Exists(active))
                {
                    var shared = _mods.Any(o => o.Id != record.Id && o.Files.Any(f => string.Equals(f, file, StringComparison.OrdinalIgnoreCase)));
                    if (shared)
                        continue;
                    if (File.Exists(off))
                        return $"Could not switch {file} off: {Path.GetFileName(off)} is already there.";
                    File.Move(active, off);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "Could not switch the mod: " + ex.Message;
        }
        return null;
    }

    /// <summary>Renames an untracked library file in the mods folder between active and .disabled.</summary>
    public string? ToggleLibraryEntry(string name)
    {
        if (!IsSafeChildName(name) || !IsLibraryEntry(name))
            return "That file cannot be switched.";
        var modsDir = _paths.ModsDir;
        var active = Path.Combine(modsDir, name);
        try
        {
            if (name.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase))
            {
                var on = active[..^".disabled".Length];
                if (File.Exists(active) && !File.Exists(on))
                    File.Move(active, on);
            }
            else if (File.Exists(active))
            {
                var off = active + ".disabled";
                if (File.Exists(off))
                    return $"Could not switch {name} off: {Path.GetFileName(off)} is already there.";
                File.Move(active, off);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "Could not switch the file: " + ex.Message;
        }
        return null;
    }

    /// <summary>Takes a tracked mod out, to a new folder of backups, whose path it gives ("" when nothing was there).</summary>
    public (string BackupDir, string? Error) RemoveMod(string id)
    {
        var record = _mods.FirstOrDefault(m => m.Id == id);
        if (record is null)
            return (string.Empty, "That mod is no longer listed.");
        var stamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var backupDir = Path.Combine(_paths.BackupsDir, $"mods-{stamp}");
        if (Directory.Exists(backupDir))
            backupDir = Path.Combine(_paths.BackupsDir, $"mods-{stamp}-{Guid.NewGuid().ToString("N")[..4]}");
        var modsDir = _paths.ModsDir;
        try
        {
            var movedAny = false;
            foreach (var file in record.Files)
            {
                var shared = _mods.Any(o => o.Id != record.Id && o.Files.Any(f => string.Equals(f, file, StringComparison.OrdinalIgnoreCase)));
                if (shared)
                    continue;
                var relNative = file.Replace('/', Path.DirectorySeparatorChar);
                var active = Path.Combine(modsDir, relNative);
                var off = active + ".disabled";
                foreach (var (source, suffix) in new[] { (active, string.Empty), (off, ".disabled") })
                {
                    if (!File.Exists(source))
                        continue;
                    var dest = Path.Combine(backupDir, relNative + suffix);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    File.Move(source, dest, overwrite: true);
                    movedAny = true;
                }
            }
            _mods.Remove(record);
            SaveNotes();
            return (movedAny ? backupDir : string.Empty, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (string.Empty, "Could not remove the mod: " + ex.Message);
        }
    }

    /// <summary>Moves one untracked file or folder out of the mods folder into a new backups folder.</summary>
    public (string BackupDir, string? Error) RemoveEntry(string name)
    {
        if (!IsSafeChildName(name))
            return (string.Empty, "That file cannot be removed.");
        var source = Path.Combine(_paths.ModsDir, name);
        if (!File.Exists(source) && !Directory.Exists(source))
            return (string.Empty, "That file is no longer there.");
        var stamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var backupDir = Path.Combine(_paths.BackupsDir, $"mods-{stamp}");
        if (Directory.Exists(backupDir))
            backupDir = Path.Combine(_paths.BackupsDir, $"mods-{stamp}-{Guid.NewGuid().ToString("N")[..4]}");
        try
        {
            Directory.CreateDirectory(backupDir);
            var dest = Path.Combine(backupDir, name);
            if (Directory.Exists(source))
                Directory.Move(source, dest);
            else
                File.Move(source, dest);
            return (backupDir, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (string.Empty, "Could not remove it: " + ex.Message);
        }
    }

    // ---------- helpers ----------

    private static bool SafeRelative(string rel)
    {
        if (rel.Length == 0 || rel.Length > 240 || Path.IsPathRooted(rel))
            return false;
        if (rel.Contains(':') || rel.Contains('\0'))
            return false;
        foreach (var part in rel.Split('/', '\\'))
        {
            if (part.Length == 0 || part == "." || part == "..")
                return false;
            if (part.EndsWith('.') || part.EndsWith(' '))
                return false;
            if (part.IndexOfAny(['<', '>', '"', '|', '?', '*']) >= 0)
                return false;
        }
        return true;
    }

    private static bool IsSafeChildName(string name) =>
        !string.IsNullOrWhiteSpace(name) && name == Path.GetFileName(name) && name is not ("." or "..") && !name.Contains('/') && !name.Contains('\\');

    private static bool IsMacJunk(string rel)
    {
        var parts = rel.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return false;
        if (parts[0].Equals("__MACOSX", StringComparison.OrdinalIgnoreCase))
            return true;
        return parts[^1].StartsWith("._", StringComparison.Ordinal);
    }

    private static bool IsNvidia(string name) =>
        IsLibraryFile(name) && (name.StartsWith("nvngx_", StringComparison.OrdinalIgnoreCase) || name.StartsWith("sl.", StringComparison.OrdinalIgnoreCase));

    private static bool IsProgram(string rel)
    {
        var ext = Path.GetExtension(rel);
        return ProgramExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsSettings(string rel)
    {
        var ext = Path.GetExtension(rel);
        return SettingsExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase);
    }

    private static string DirOf(string rel)
    {
        var slash = rel.LastIndexOf('/');
        return slash < 0 ? string.Empty : rel[..slash];
    }

    private static int Depth(string dir) => dir.Length == 0 ? 0 : dir.Count(c => c == '/') + 1;
}
