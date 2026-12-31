using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Suspicion.Launcher;

internal enum ScanState { Idle, Running, Done, Cancelled, Failed }

internal enum ScanKind { Quick, Full, Folder, Zip }

internal enum ScanFileKind { SaveSlot, SaveChunk, Backup, Manifest, Archive, Other }

internal sealed record ScanRow(
    string DisplayPath,
    string Name,
    ScanFileKind Kind,
    long Bytes,
    DateTime ModifiedUtc,
    string Container,
    string Slot = "");

internal sealed record ScanSummary(
    int TotalEntries,
    int SaveFiles,
    int Archives,
    long Bytes,
    int Skipped,
    int MatchedRows,
    TimeSpan Elapsed,
    bool CapHit = false);

internal sealed record ScanOutcome(ScanState State, ScanSummary Summary, IReadOnlyList<ScanRow> Rows, string Error);

/// <summary>Read-only save/store/archive scanner behind the Saves page. Never writes, extracts or deletes anything.</summary>
internal static class SavesScanner
{
    public const int MaxRows = 500;
    public const int QuickEntryCap = 5_000;
    public const int FullEntryCap = 50_000;
    public const int QuickDepth = 8;
    public const int FullDepth = 16;
    private const int PerKindCap = 500;

    private static readonly Regex SlotName = new("^[0-9A-Fa-f]{16}$", RegexOptions.Compiled);

    public static ScanOutcome Scan(ScanKind kind, string root, Action<int>? progress, CancellationToken token)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        var buckets = new Dictionary<ScanFileKind, List<ScanRow>>();
        var total = 0;
        var saveFiles = 0;
        var archives = 0;
        long bytes = 0;
        var skipped = 0;
        var capHit = false;

        void AddRow(ScanRow row)
        {
            if (!buckets.TryGetValue(row.Kind, out var list))
                buckets[row.Kind] = list = [];
            if (list.Count < PerKindCap)
                list.Add(row);
            else
            {
                // Keep the newest rows inside each kind bucket; the final merge hard-caps at MaxRows.
                var oldest = 0;
                for (var i = 1; i < list.Count; i++)
                {
                    if (list[i].ModifiedUtc < list[oldest].ModifiedUtc)
                        oldest = i;
                }
                if (row.ModifiedUtc > list[oldest].ModifiedUtc)
                    list[oldest] = row;
            }
        }

        ScanOutcome Finish(ScanState state, string error = "")
        {
            started.Stop();
            var rows = new List<ScanRow>(Math.Min(MaxRows, buckets.Values.Sum(v => v.Count)));
            foreach (var list in buckets.Values)
                rows.AddRange(list);
            rows.Sort(CompareRows);
            if (rows.Count > MaxRows)
                rows.RemoveRange(MaxRows, rows.Count - MaxRows);
            var summary = new ScanSummary(total, saveFiles, archives, bytes, skipped, rows.Count, started.Elapsed, capHit);
            return new ScanOutcome(state, summary, rows, error);
        }

        try
        {
            if (kind == ScanKind.Zip)
                return ScanZip(root, AddRow, ref total, ref saveFiles, ref archives, ref bytes, ref skipped, progress, token, Finish);

            var cap = kind == ScanKind.Full ? FullEntryCap : QuickEntryCap;
            var maxDepth = kind == ScanKind.Full ? FullDepth : QuickDepth;
            var stack = new Stack<(string Dir, int Depth)>();
            stack.Push((root, 0));
            var lastReport = 0;

            while (stack.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                if (total >= cap)
                {
                    capHit = true;
                    break;
                }
                var (dir, depth) = stack.Pop();
                string[] files;
                string[] dirs;
                try
                {
                    files = Directory.GetFiles(dir);
                    dirs = Directory.GetDirectories(dir);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    skipped++;
                    continue;
                }

                foreach (var file in files)
                {
                    token.ThrowIfCancellationRequested();
                    if (total >= cap)
                        break;
                    FileInfo info;
                    try
                    {
                        info = new FileInfo(file);
                        if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                        {
                            skipped++;
                            continue;
                        }
                        total++;
                        bytes += Math.Max(0, info.Length);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        skipped++;
                        continue;
                    }

                    var rel = Path.GetRelativePath(root, file);
                    var kindOf = Classify(rel, out var slot);
                    if (kindOf == ScanFileKind.Archive)
                        archives++;
                    if (kindOf is ScanFileKind.SaveChunk or ScanFileKind.SaveSlot or ScanFileKind.Backup
                        && HasSavesTree(rel))
                        saveFiles++;
                    if (kindOf != ScanFileKind.Other || total <= PerKindCap)
                    {
                        AddRow(new ScanRow(file, info.Name, kindOf, info.Length, info.LastWriteTimeUtc, string.Empty, slot));
                    }

                    if (progress is not null && total - lastReport >= 256)
                    {
                        lastReport = total;
                        progress(total);
                    }
                }

                if (depth + 1 < maxDepth)
                {
                    foreach (var sub in dirs)
                    {
                        if (total >= cap)
                            break;
                        try
                        {
                            var attrs = File.GetAttributes(sub);
                            if ((attrs & FileAttributes.ReparsePoint) != 0)
                            {
                                skipped++;
                                continue;
                            }
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            skipped++;
                            continue;
                        }
                        stack.Push((sub, depth + 1));
                    }
                }
                else if (dirs.Length > 0)
                {
                    // Children exist past the depth limit; count each skipped directory once.
                    skipped += dirs.Length;
                }
            }

            progress?.Invoke(total);
            return Finish(ScanState.Done);
        }
        catch (OperationCanceledException)
        {
            progress?.Invoke(total);
            return Finish(ScanState.Cancelled);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException)
        {
            return new ScanOutcome(ScanState.Failed, new ScanSummary(total, saveFiles, archives, bytes, skipped, 0, started.Elapsed), [], ex.Message);
        }
    }

    private delegate ScanOutcome FinishScan(ScanState state, string error = "");

    private static ScanOutcome ScanZip(
        string zipPath,
        Action<ScanRow> addRow,
        ref int total,
        ref int saveFiles,
        ref int archives,
        ref long bytes,
        ref int skipped,
        Action<int>? progress,
        CancellationToken token,
        FinishScan finish)
    {
        if (!File.Exists(zipPath))
            return new ScanOutcome(ScanState.Failed, new ScanSummary(0, 0, 0, 0, 0, 0, TimeSpan.Zero), [], "Archive not found: " + zipPath);

        archives = 1;
        var lastReport = 0;
        using var fs = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Read, leaveOpen: false);
        foreach (var entry in zip.Entries)
        {
            token.ThrowIfCancellationRequested();
            if (total >= FullEntryCap)
            {
                skipped++;
                continue;
            }
            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
                continue;
            total++;
            var len = Math.Max(0, entry.Length);
            bytes += len;
            var entryPath = entry.FullName.Replace('\\', '/');
            var kind = Classify(entryPath, out var slot);
            if (entryPath.StartsWith("saves/", StringComparison.OrdinalIgnoreCase)
                || entryPath.Contains("/saves/", StringComparison.OrdinalIgnoreCase))
                saveFiles++;
            addRow(new ScanRow(
                zipPath.Replace('\\', '/') + "/" + entryPath,
                Path.GetFileName(entryPath),
                kind,
                len,
                entry.LastWriteTime.UtcDateTime == DateTime.MinValue ? DateTime.UnixEpoch : entry.LastWriteTime.UtcDateTime,
                zipPath,
                slot));
            if (progress is not null && total - lastReport >= 256)
            {
                lastReport = total;
                progress(total);
            }
        }
        progress?.Invoke(total);
        return finish(ScanState.Done);
    }

    private static int CompareRows(ScanRow a, ScanRow b)
    {
        var pa = Priority(a.Kind);
        var pb = Priority(b.Kind);
        if (pa != pb)
            return pa.CompareTo(pb);
        var time = b.ModifiedUtc.CompareTo(a.ModifiedUtc);
        if (time != 0)
            return time;
        return string.Compare(a.DisplayPath, b.DisplayPath, StringComparison.OrdinalIgnoreCase);
    }

    private static int Priority(ScanFileKind kind) => kind switch
    {
        ScanFileKind.SaveSlot or ScanFileKind.SaveChunk => 0,
        ScanFileKind.Backup => 1,
        ScanFileKind.Manifest => 2,
        ScanFileKind.Archive => 3,
        _ => 4,
    };

    private static string[] Segments(string relative) =>
        relative.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);

    internal static bool HasSavesTree(string relative) =>
        Segments(relative).Any(s => s.Equals("saves", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith("saves-backup", StringComparison.OrdinalIgnoreCase)
            || s.Equals("save-backups", StringComparison.OrdinalIgnoreCase));

    internal static ScanFileKind Classify(string relative, out string slot)
    {
        slot = string.Empty;
        var segs = Segments(relative);
        var name = segs.Length > 0 ? segs[^1] : relative;

        for (var i = 0; i < segs.Length; i++)
        {
            if (segs[i].StartsWith("saves-backup", StringComparison.OrdinalIgnoreCase)
                || segs[i].Equals("save-backups", StringComparison.OrdinalIgnoreCase))
                return ScanFileKind.Backup;
        }

        for (var i = 0; i < segs.Length - 1; i++)
        {
            if (segs[i].Equals("saves", StringComparison.OrdinalIgnoreCase) && SlotName.IsMatch(segs[i + 1]))
            {
                slot = segs[i + 1].ToUpperInvariant();
                // Slot root files (loose manifest at saves/<slot>/...) are save metadata; chunk files live under
                // <unit>~<hash>\v<n>\ or a slot-level manifest.
                if (i + 2 >= segs.Length)
                    return ScanFileKind.SaveSlot;
                return ScanFileKind.SaveChunk;
            }
        }

        if (name.Equals("backup.json", StringComparison.OrdinalIgnoreCase)
            || name.Equals("manifest", StringComparison.OrdinalIgnoreCase)
            || name.Equals("achievements.json", StringComparison.OrdinalIgnoreCase)
            || name.Equals("settings.ini", StringComparison.OrdinalIgnoreCase))
            return ScanFileKind.Manifest;

        if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            return ScanFileKind.Archive;

        return ScanFileKind.Other;
    }
}
