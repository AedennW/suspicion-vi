using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Suspicion.Launcher;

// This PC, Saves, Achievements, Storage, Versions and Community pages.
internal sealed partial class ShellView
{
    private string ExtraTitleDir()
    {
        try
        {
            if (Directory.Exists(_app.Paths.DataDir))
            {
                var sub = Directory.GetDirectories(_app.Paths.DataDir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
                if (sub is not null)
                    return sub;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return Path.Combine(_app.Paths.DataDir, "7952987A");
    }

    private static void ExtraMeasure(string dir, out long bytes, out int files)
    {
        bytes = 0;
        files = 0;
        try
        {
            if (!Directory.Exists(dir))
                return;
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                if (files >= 40_000)
                    break;
                files++;
                try { bytes += new FileInfo(f).Length; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static (string Version, long Bytes, DateTime When) ExtraFileInfo(string path)
    {
        try
        {
            if (!File.Exists(path))
                return ("missing", 0, default);
            var fi = new FileInfo(path);
            var v = FileVersionInfo.GetVersionInfo(path).FileVersion ?? string.Empty;
            return (v, fi.Length, fi.LastWriteTime);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return ("unknown", 0, default);
        }
    }

    private int ExtraCacheEntries()
    {
        try
        {
            if (!Directory.Exists(_app.Paths.CacheDir))
                return 0;
            return new DirectoryInfo(_app.Paths.CacheDir).EnumerateFiles("*", SearchOption.AllDirectories).Take(20_000).Count();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private string ExtraPortDir()
    {
        try
        {
            return Path.GetDirectoryName(_app.Engine.ResolveEngineExe()) ?? AppContext.BaseDirectory;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return AppContext.BaseDirectory;
        }
    }

    // =====================================================================================
    // THIS PC
    // =====================================================================================
    private void DrawPc(Graphics g, RectangleF c)
    {
        var gap = 18f;
        var leftW = (c.Width - gap) * 0.54f;
        var rightW = c.Width - gap - leftW;
        var rx = c.X + leftW + gap;
        var hw = _app.Hardware;

        // ---------- left: hardware ----------
        var hwCard = new RectangleF(c.X, c.Y, leftW, 360);
        Ui.Card(g, hwCard, 14);
        var hi = RectangleF.Inflate(hwCard, -22, -18);
        CardHeader(g, hi, "This PC", _app.HardwareBusy ? "PROBING" : hw is null ? "NO DATA" : "REFERENCE BUILD",
            _app.HardwareBusy ? Brand.Amber : hw is null ? Brand.Text3 : Brand.Cyan);
        var y = hi.Y + 30;
        if (hw is null)
        {
            Typo.Draw(g, _app.HardwareBusy ? "Probing GPU, CPU and memory..." : "No hardware report yet - press Refresh hardware.", hi.X, y, Typo.Font(12.5f), Brand.Text3);
        }
        else
        {
            void Row(string label, string value)
            {
                Typo.Draw(g, label, hi.X, y, Typo.Font(11f), Brand.Text3);
                Typo.Draw(g, Fit(g, value, 11.3f, hi.Width - 100, FontStyle.Bold), hi.Right, y, Typo.Font(11.3f, FontStyle.Bold), Brand.Text, StringAlignment.Far, hi.Width - 100);
                y += 22f;
            }
            Row("GPU", hw.GpuName);
            Row("VRAM", $"{hw.VramMb} MB");
            Row("Driver", string.IsNullOrEmpty(hw.GpuDriver) ? "unknown" : hw.GpuDriver);
            Row("CPU", $"{hw.Cpu} · {hw.PhysicalCores}C/{hw.LogicalProcessors}T");
            Row("Memory", $"{hw.RamMb} MB");
            Row("OS", $"{hw.Os} ({hw.OsVersion})");
            Row("D3D12", hw.D3D12);
            Row("Displays", hw.Displays.Count > 0 ? string.Join(", ", hw.Displays) : "none detected");
            Typo.Draw(g, "Main reference build", hi.X, y + 2, Typo.Font(10.3f, FontStyle.Bold), Brand.Cyan);
            Paragraph(g, hw.ProfileNote, hi.X, y + 19, hi.Width, 10.2f, Brand.Text3, 4, 2.2f);
        }
        Button(g, "pc:hw", new RectangleF(hi.Right - 168, hi.Bottom - 36, 168, 34), _app.HardwareBusy ? "Probing..." : "Refresh hardware", "outline", "refresh", !_app.HardwareBusy, () => _app.RefreshHardware(), 10.5f);

        // ---------- left: capability checklist ----------
        var capY = hwCard.Bottom + gap;
        var capCard = new RectangleF(c.X, capY, leftW, Math.Max(180, c.Bottom - capY));
        Ui.Card(g, capCard, 14);
        var ci = RectangleF.Inflate(capCard, -22, -18);
        var cacheEntries = ExtraCacheEntries();
        var latest = _app.LatestLogFile();
        var caps = new (string Label, bool Ok, string State)[]
        {
            ("NVIDIA graphics adapter", hw is not null && !hw.GpuName.Contains("Unavailable", StringComparison.OrdinalIgnoreCase), hw?.GpuName ?? "probing"),
            ("8 GB class VRAM", hw is not null && hw.VramMb >= 7000, hw is null ? "--" : hw.VramMb + " MB"),
            ("16 GB class system RAM", hw is not null && hw.RamMb >= 15000, hw is null ? "--" : hw.RamMb + " MB"),
            ("10+ logical CPU threads", hw is not null && hw.LogicalProcessors >= 10, hw is null ? "--" : $"{hw.PhysicalCores}C/{hw.LogicalProcessors}T"),
            ("NVIDIA shader heap profile", _app.HeapState == ShaderHeap.State.Set, _app.HeapState == ShaderHeap.State.Set ? "set" : "not set"),
            ("Shader cache populated", cacheEntries > 0, cacheEntries.ToString(CultureInfo.InvariantCulture) + " entries"),
            ("Engine log on disk", latest is not null, latest is null ? "none yet" : Path.GetFileName(latest)),
        };
        var okCount = caps.Count(x => x.Ok);
        CardHeader(g, ci, "Capability checklist", $"{okCount}/{caps.Length} OK", okCount == caps.Length ? Brand.Green : okCount >= caps.Length - 2 ? Brand.Cyan : Brand.Amber);
        var cy = ci.Y + 34;
        foreach (var (label, ok, state) in caps)
        {
            if (ok)
                Brand.DrawGlyph(g, "check", new RectangleF(ci.X + 4, cy + 5, 15, 15), Brand.Green, 1.8f);
            else
            {
                using var dot = new SolidBrush(Brand.Amber);
                g.FillEllipse(dot, ci.X + 8, cy + 9, 7, 7);
            }
            Typo.Draw(g, label, ci.X + 28, cy + 3, Typo.Font(12f), ok ? Brand.Text : Brand.Text2);
            Typo.Draw(g, Fit(g, state, 10.5f, ci.Width * 0.46f, FontStyle.Bold), ci.Right, cy + 4, Typo.Font(10.5f, FontStyle.Bold), ok ? Brand.Green : Brand.Amber, StringAlignment.Far, ci.Width * 0.46f);
            cy += 34f;
        }

        // ---------- right: tuning hints ----------
        var hintCard = new RectangleF(rx, c.Y, rightW, c.Height);
        Ui.Card(g, hintCard, 14);
        var ti = RectangleF.Inflate(hintCard, -22, -18);
        CardHeader(g, ti, "Tuning hints", "GENERAL GUIDE", Brand.Cyan);
        var hints = new (string Title, string Body, Color Accent)[]
        {
            ("Start from Fidelity 30", "Tuned mainly around RTX 5060 8 GB, Core Ultra 5 225F and 16 GB RAM at 30 fps. Other hardware can run it too.", Brand.Cyan),
            ("Sharp menus and overlay", "Set HUD & UI resolution to Off on Display so the in-game F10 menu, F9 monitor and shader toasts draw at full output size instead of half resolution.", Brand.Lavender),
            ("Grey hair stays fixed", "Hair tile shadows on Graphics reads the hair colour tables where the title stores them. Leave it on; the Diagnostics log notes any fallback.", Brand.Green),
            ("Keeping 30 fps on 8 GB", "Leave the VRAM cap Off and streaming budget 0. If a capture drops below 30, lower Local shadow quality or Reflection quality by one step before touching the upscaler.", Brand.Amber),
            ("Measure real frames", "Run a 60 s benchmark on the Benchmark page. It lifts the cap only for the capture and records real average, 1% low and 0.1% low from the engine frame times.", Brand.Cyan),
        };
        var ty = ti.Y + 32;
        var blockH = Math.Max(64f, Math.Min(92f, (ti.Height - 60) / hints.Length));
        foreach (var (title, body, accent) in hints)
        {
            using (var dot = new SolidBrush(accent))
                g.FillEllipse(dot, ti.X + 2, ty + 5, 7, 7);
            Typo.Draw(g, title, ti.X + 18, ty, Typo.Font(12f, FontStyle.Bold), Brand.Text);
            Paragraph(g, body, ti.X + 18, ty + 18, ti.Width - 18, 10.5f, Brand.Text3, 3, 2.4f);
            ty += blockH;
        }
        var bw = (ti.Width - 10) / 2f;
        Button(g, "pc:presets", new RectangleF(ti.X, ti.Bottom - 38, bw, 38), "Open Presets", "outline", "save", true, () => SetPage(Pages.Presets), 11.5f);
        Button(g, "pc:diag", new RectangleF(ti.X + bw + 10, ti.Bottom - 38, bw, 38), "Open Diagnostics", "ghost", "diagnostics", true, () => SetPage(Pages.Diagnostics), 11.5f);
    }

    // =====================================================================================
    // SAVES
    // =====================================================================================
    // ---------- saves scanner state (read-only; never writes to the store or game dir) ----------
    private ScanState _scanState = ScanState.Idle;
    private ScanKind _scanKind = ScanKind.Quick;
    private string _scanRoot = string.Empty;
    private string _scanSource = "Store";
    private readonly List<ScanRow> _scanRows = [];
    private ScanSummary _scanSummary = new(0, 0, 0, 0, 0, 0, TimeSpan.Zero);
    private string _scanError = string.Empty;
    private int _scanVersion;
    private int _scanProgress;
    private long _scanLastRefreshTick;
    private CancellationTokenSource? _scanCts;
    private readonly Dictionary<string, (long Bytes, int Files)> _measureCache = new(StringComparer.OrdinalIgnoreCase);
    private long _measureCacheAt;

    /// <summary>Cached ExtraMeasure: avoids re-walking every slot/backup directory on each 64 Hz paint.</summary>
    private void MeasureCached(string dir, out long bytes, out int files)
    {
        var now = Environment.TickCount64;
        if (now - _measureCacheAt > 8000)
        {
            _measureCache.Clear();
            _measureCacheAt = now;
        }
        if (_measureCache.TryGetValue(dir, out var hit))
        {
            bytes = hit.Bytes;
            files = hit.Files;
            return;
        }
        ExtraMeasure(dir, out bytes, out files);
        if (_measureCache.Count < 512)
            _measureCache[dir] = (bytes, files);
    }

    private void CancelScan()
    {
        try { _scanCts?.Cancel(); } catch (ObjectDisposedException) { }
    }

    private void ClearScan()
    {
        var previous = _scanCts;
        CancelScan();
        _scanCts = null;
        try { previous?.Dispose(); } catch (ObjectDisposedException) { }
        _measureCache.Clear();
        _scanState = ScanState.Idle;
        _scanRows.Clear();
        _scanSummary = new ScanSummary(0, 0, 0, 0, 0, 0, TimeSpan.Zero);
        _scanError = string.Empty;
        _scanProgress = 0;
        _scanVersion++;
        Refresh();
    }

    private void PostScan(Action action)
    {
        if (IsDisposed || !IsHandleCreated)
            return;
        try { BeginInvoke(action); }
        catch (InvalidOperationException) { }
    }

    private void StartScan(ScanKind kind, string root)
    {
        var previous = _scanCts;
        CancelScan();
        var cts = new CancellationTokenSource();
        _scanCts = cts;
        try { previous?.Dispose(); } catch (ObjectDisposedException) { }
        _measureCache.Clear();
        _scanState = ScanState.Running;
        _scanKind = kind;
        _scanRoot = root;
        _scanSource = kind == ScanKind.Zip ? "Zip" : kind is ScanKind.Quick or ScanKind.Full ? "Store" : "Folder";
        _scanRows.Clear();
        _scanSummary = new ScanSummary(0, 0, 0, 0, 0, 0, TimeSpan.Zero);
        _scanError = string.Empty;
        _scanProgress = 0;
        _scanLastRefreshTick = 0;
        _scanVersion++;
        Refresh();
        var token = cts.Token;
        Task.Run(() =>
        {
            var outcome = SavesScanner.Scan(kind, root, count => PostScan(() =>
            {
                if (!ReferenceEquals(_scanCts, cts) || _scanState != ScanState.Running)
                    return;
                _scanProgress = count;
                _scanVersion++;
                var now = Environment.TickCount64;
                if (now - _scanLastRefreshTick >= 120)
                {
                    _scanLastRefreshTick = now;
                    Refresh();
                }
            }), token);
            PostScan(() =>
            {
                if (!ReferenceEquals(_scanCts, cts))
                    return;
                _measureCache.Clear();
                _scanState = outcome.State;
                _scanRows.Clear();
                _scanRows.AddRange(outcome.Rows);
                _scanSummary = outcome.Summary;
                _scanError = outcome.Error;
                _scanProgress = outcome.Summary.TotalEntries;
                _scanVersion++;
                _scanCts = null;
                cts.Dispose();
                Refresh();
            });
        });
    }

    private void PickScanFolder()
    {
        var overridePath = Environment.GetEnvironmentVariable("SUSPICION_SCAN_DIALOG_PATH");
        string? picked;
        if (!string.IsNullOrEmpty(overridePath))
        {
            picked = Directory.Exists(overridePath) ? overridePath : null;
        }
        else
        {
            using var dlg = new FolderBrowserDialog { Description = "Choose a folder to scan for GTA VI saves and data (read-only)" };
            picked = dlg.ShowDialog(_app) == DialogResult.OK ? dlg.SelectedPath : null;
        }
        if (!string.IsNullOrEmpty(picked))
            StartScan(ScanKind.Folder, picked);
    }

    private void PickScanZip()
    {
        var overridePath = Environment.GetEnvironmentVariable("SUSPICION_SCAN_DIALOG_PATH");
        string? picked;
        if (!string.IsNullOrEmpty(overridePath))
        {
            picked = overridePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && File.Exists(overridePath) ? overridePath : null;
        }
        else
        {
            using var dlg = new OpenFileDialog { Title = "Open a zip archive (read-only)", Filter = "Zip archives (*.zip)|*.zip|All files (*.*)|*.*" };
            picked = dlg.ShowDialog(_app) == DialogResult.OK ? dlg.FileName : null;
        }
        if (!string.IsNullOrEmpty(picked))
            StartScan(ScanKind.Zip, picked);
    }
    private void DrawSaves(Graphics g, RectangleF c)
    {
        var gap = 18f;
        var leftW = (c.Width - gap) * 0.55f;
        var rightW = c.Width - gap - leftW;
        var rx = c.X + leftW + gap;
        var titleDir = ExtraTitleDir();
        var savesDir = Path.Combine(titleDir, "saves");

        // ---------- left: save slots ----------
        var slotCard = new RectangleF(c.X, c.Y, leftW, c.Height);
        Ui.Card(g, slotCard, 14);
        var si = RectangleF.Inflate(slotCard, -22, -18);
        var slots = new List<(string Name, int Files, int Folders, long Bytes, DateTime When)>();
        try
        {
            if (Directory.Exists(savesDir))
            {
                foreach (var d in new DirectoryInfo(savesDir).EnumerateDirectories().OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).Take(12))
                {
                    MeasureCached(d.FullName, out var bytes, out var files);
                    int folders;
                    try { folders = d.EnumerateDirectories().Take(2000).Count(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { folders = 0; }
                    slots.Add((d.Name, files, folders, bytes, d.LastWriteTime));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        var totalBytes = slots.Sum(s => s.Bytes);
        CardHeader(g, si, "Save data", slots.Count == 0 ? "EMPTY" : $"{slots.Count} SLOT{(slots.Count == 1 ? "" : "S")} · {Ui.FormatBytes(totalBytes)}", slots.Count == 0 ? Brand.Text3 : Brand.Cyan);
        Typo.Draw(g, Fit(g, "Title " + Path.GetFileName(titleDir) + " · " + savesDir, 10f, si.Width, FontStyle.Regular, Typo.Mono), si.X, si.Y + 30, Typo.Font(10f, FontStyle.Regular, Typo.Mono), Brand.Text3);
        var y = si.Y + 56;
        if (slots.Count == 0)
        {
            Typo.Draw(g, "No save slots written yet.", si.X, y + 4, Typo.Font(13f, FontStyle.Bold), Brand.Text2);
            Paragraph(g, "Saves appear under data\\" + Path.GetFileName(titleDir) + "\\saves once the title writes its first slot. The engine owns this folder; the launcher only lists and opens it.",
                si.X, y + 28, si.Width, 10.8f, Brand.Text3, 3, 2.5f);
        }
        else
        {
            const float rh = 74f;
            var maxRows = Math.Max(1, (int)((si.Bottom - 54 - 46 - y) / rh));
            for (var i = 0; i < Math.Min(slots.Count, maxRows); i++)
            {
                var (name, files, folders, bytes, when) = slots[i];
                var r = new RectangleF(si.X, y, si.Width, rh - 8);
                Ui.FillRound(g, r, 10, Brand.Mix(Brand.Base, Brand.Overlay, 0.45f));
                Ui.StrokeRound(g, r, 10, Brand.LineSoft, 1f);
                Brand.DrawGlyph(g, "save", new RectangleF(r.X + 14, r.Y + 14, 20, 20), Brand.Cyan, 1.5f);
                Typo.Draw(g, "Slot " + name, r.X + 46, r.Y + 10, Typo.Font(13.5f, FontStyle.Bold), Brand.Text);
                Ui.Pill(g, r.Right - 96, r.Y + 12, "SAVE", Brand.Cyan, Brand.Alpha(Brand.Cyan, 0.10f), 8.4f, 7f, 18f);
                var meta = $"{files} files · {folders} character folder{(folders == 1 ? "" : "s")} · {Ui.FormatBytes(bytes)} · saved {when:yyyy-MM-dd HH:mm}";
                Typo.Draw(g, Fit(g, meta, 10.5f, r.Width - 62), r.X + 46, r.Y + 32, Typo.Font(10.5f), Brand.Text3);
                Typo.Draw(g, Fit(g, Path.Combine(savesDir, name), 9.8f, r.Width - 62, FontStyle.Regular, Typo.Mono), r.X + 46, r.Y + 48, Typo.Font(9.8f, FontStyle.Regular, Typo.Mono), Brand.Muted);
                y += rh;
            }
            if (slots.Count > maxRows)
                Typo.Draw(g, $"{slots.Count - maxRows} more slot{(slots.Count - maxRows == 1 ? "" : "s")} in the folder", si.X + 4, si.Bottom - 102, Typo.Font(10f), Brand.Text3);
        }
        var scanRunning = _scanState == ScanState.Running;
        var qw = (si.Width - 24) / 4f;
        var scanY = si.Bottom - 38 - 46;
        if (scanRunning)
        {
            Button(g, "saves:scan:cancel", new RectangleF(si.X, scanY, qw, 38), "Cancel", "danger", null, true, CancelScan, 10.5f);
            Button(g, "saves:scan:full", new RectangleF(si.X + (qw + 8), scanY, qw, 38), "Full scan", "outline", null, false, null, 10.5f);
            Button(g, "saves:scan:folder", new RectangleF(si.X + 2 * (qw + 8), scanY, qw, 38), "Open folder", "outline", null, false, null, 10.5f);
            Button(g, "saves:scan:zip", new RectangleF(si.X + 3 * (qw + 8), scanY, qw, 38), "Open zip", "ghost", null, false, null, 10.5f);
        }
        else
        {
            Button(g, "saves:scan:quick", new RectangleF(si.X, scanY, qw, 38), "Quick scan", "primary", "refresh", true, () => StartScan(ScanKind.Quick, ExtraTitleDir()), 10.5f);
            Button(g, "saves:scan:full", new RectangleF(si.X + (qw + 8), scanY, qw, 38), "Full scan", "outline", null, true, () => StartScan(ScanKind.Full, _app.Paths.DataDir), 10.5f);
            Button(g, "saves:scan:folder", new RectangleF(si.X + 2 * (qw + 8), scanY, qw, 38), "Open folder", "outline", "folder", true, PickScanFolder, 10.5f);
            Button(g, "saves:scan:zip", new RectangleF(si.X + 3 * (qw + 8), scanY, qw, 38), "Open zip", "ghost", "folder", true, PickScanZip, 10.5f);
        }
        var sw = (si.Width - 10) / 2f;
        Button(g, "saves:open", new RectangleF(si.X, si.Bottom - 38, sw, 38), "Open saves folder", "outline", "folder", true, () => _app.OpenPath(savesDir), 11.5f);
        Button(g, "saves:data", new RectangleF(si.X + sw + 10, si.Bottom - 38, sw, 38), "Open data folder", "ghost", "folder", true, () => _app.OpenPath(ExtraTitleDir()), 11.5f);

        // ---------- right: backups ----------
        var bacCard = new RectangleF(rx, c.Y, rightW, 300);
        Ui.Card(g, bacCard, 14);
        var bi = RectangleF.Inflate(bacCard, -22, -18);
        var backups = new List<(string Name, string Path, long Bytes, DateTime When)>();
        try
        {
            if (Directory.Exists(titleDir))
            {
                foreach (var d in new DirectoryInfo(titleDir).EnumerateDirectories("saves-backup*"))
                {
                    MeasureCached(d.FullName, out var b, out _);
                    backups.Add((d.Name, d.FullName, b, d.LastWriteTime));
                }
                foreach (var d in new DirectoryInfo(titleDir).EnumerateDirectories("save-backups"))
                {
                    foreach (var sub in d.EnumerateDirectories())
                    {
                        MeasureCached(sub.FullName, out var b, out _);
                        backups.Add((sub.Name, sub.FullName, b, sub.LastWriteTime));
                    }
                    if (!d.EnumerateDirectories().Any())
                        backups.Add((d.Name, d.FullName, 0, d.LastWriteTime));
                }
            }
            var shared = Path.Combine(_app.Paths.DataDir, "save-backups");
            if (Directory.Exists(shared))
            {
                foreach (var sub in new DirectoryInfo(shared).EnumerateDirectories())
                {
                    MeasureCached(sub.FullName, out var b, out _);
                    backups.Add((sub.Name, sub.FullName, b, sub.LastWriteTime));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        backups.Sort((a, b) => b.When.CompareTo(a.When));
        CardHeader(g, bi, "Backups", backups.Count == 0 ? "NONE" : $"{backups.Count} FOUND", backups.Count == 0 ? Brand.Text3 : Brand.Green);
        var by = bi.Y + 32;
        if (backups.Count == 0)
        {
            Typo.Draw(g, "No save backups yet.", bi.X, by + 4, Typo.Font(13f, FontStyle.Bold), Brand.Text2);
            Paragraph(g, "When a migration or schema upgrade runs, the engine copies the previous save folder here first and names it with a version tag and timestamp.",
                bi.X, by + 28, bi.Width, 10.8f, Brand.Text3, 3, 2.5f);
        }
        else
        {
            const float rh = 44f;
            var maxRows = Math.Max(1, (int)((bi.Bottom - 54 - by) / rh));
            for (var i = 0; i < Math.Min(backups.Count, maxRows); i++)
            {
                var (name, path, bytes, when) = backups[i];
                var rr = new RectangleF(bi.X, by, bi.Width, rh - 6);
                if (i % 2 == 1)
                    Ui.FillRound(g, rr, 7, Brand.Alpha(Brand.Overlay, 0.35f));
                Brand.DrawGlyph(g, "library", new RectangleF(rr.X + 6, rr.Y + 6, 16, 16), Brand.Lavender, 1.5f);
                Typo.Draw(g, Fit(g, name, 11.2f, rr.Width - 170), rr.X + 30, rr.Y + 2, Typo.Font(11.2f), Brand.Text);
                Typo.Draw(g, $"{when:yyyy-MM-dd HH:mm} · {Ui.FormatBytes(bytes)}", rr.X + 30, rr.Y + 18, Typo.Font(10f), Brand.Text3);
                var openId = "saves:backup:" + i;
                Button(g, openId, new RectangleF(rr.Right - 84, rr.Y + 3, 84, 26), "Open", "ghost", "folder", true, () => _app.OpenPath(path), 10f);
                by += rh;
            }
            if (backups.Count > maxRows)
                Typo.Draw(g, $"{backups.Count - maxRows} older backup{(backups.Count - maxRows == 1 ? "" : "s")} not shown", bi.X + 4, bi.Bottom - 42, Typo.Font(10f), Brand.Text3);
        }

        // ---------- right: file scanner (read-only) ----------
        var scannerTop = bacCard.Bottom + gap;
        var scanCard = new RectangleF(rx, scannerTop, rightW, Math.Max(200, c.Bottom - scannerTop));
        Ui.Card(g, scanCard, 14);
        var xi = RectangleF.Inflate(scanCard, -22, -18);
        var scanAccent = _app.Settings.SeasonalFx ? Brand.SeasonAccent(_season) : Brand.Cyan;
        var (statusLabel, statusColor) = _scanState switch
        {
            ScanState.Running => ("SCANNING…", scanAccent),
            ScanState.Done => ("DONE · " + _scanKind.ToString().ToUpperInvariant(), Brand.Green),
            ScanState.Cancelled => ("CANCELLED", Brand.Amber),
            ScanState.Failed => ("FAILED", Brand.Rose),
            _ => ("IDLE", Brand.Text3),
        };
        CardHeader(g, xi, "File scanner", statusLabel, statusColor);
        var scope = _scanSource switch
        {
            "Zip" => "Archive: " + Path.GetFileName(_scanRoot) + " (read-only)",
            "Folder" => "Folder: " + _scanRoot,
            _ => _scanState == ScanState.Idle ? "Store: " + _app.Paths.DataDir : "Store: " + _scanRoot,
        };
        Typo.Draw(g, Fit(g, scope, 9.8f, xi.Width, FontStyle.Regular, Typo.Mono), xi.X, xi.Y + 28, Typo.Font(9.8f, FontStyle.Regular, Typo.Mono), Brand.Text3);

        var bw4 = (xi.Width - 24) / 4f;
        var by4 = xi.Y + 46;
        var isZip = _scanSource == "Zip" && _scanKind == ScanKind.Zip;
        if (scanRunning)
        {
            Button(g, "saves:scan:cancel", new RectangleF(xi.X, by4, bw4, 34), "Cancel", "danger", null, true, CancelScan, 10.5f);
            Button(g, "saves:scan:full", new RectangleF(xi.X + (bw4 + 8), by4, bw4, 34), "Full scan", "outline", null, false, null, 10.5f);
            Button(g, "saves:scan:folder", new RectangleF(xi.X + 2 * (bw4 + 8), by4, bw4, 34), "Open folder", "outline", null, false, null, 10.5f);
            Button(g, "saves:scan:zip", new RectangleF(xi.X + 3 * (bw4 + 8), by4, bw4, 34), "Open zip", "ghost", null, false, null, 10.5f);
        }
        else
        {
            Button(g, "saves:scan:quick", new RectangleF(xi.X, by4, bw4, 34), "Quick scan", "outline", null, true, () => StartScan(ScanKind.Quick, ExtraTitleDir()), 10.5f);
            Button(g, "saves:scan:full", new RectangleF(xi.X + (bw4 + 8), by4, bw4, 34), "Full scan", "outline", null, true, () => StartScan(ScanKind.Full, _app.Paths.DataDir), 10.5f);
            Button(g, "saves:scan:folder", new RectangleF(xi.X + 2 * (bw4 + 8), by4, bw4, 34), "Open folder", "outline", null, true, PickScanFolder, 10.5f);
            if (isZip)
                Button(g, "saves:scan:archive-folder", new RectangleF(xi.X + 3 * (bw4 + 8), by4, bw4, 34), "Archive folder", "ghost", null, true, () => _app.RevealPath(_scanRoot), 10.5f);
            else
                Button(g, "saves:scan:zip", new RectangleF(xi.X + 3 * (bw4 + 8), by4, bw4, 34), "Open zip", "ghost", null, true, PickScanZip, 10.5f);
        }

        var sm = _scanSummary;
        var skippedText = sm.Skipped > 0 ? $" · {sm.Skipped:N0} skipped" : string.Empty;
        if (sm.CapHit)
            skippedText += " · cap hit";
        string summaryLine;
        Color summaryColor;
        switch (_scanState)
        {
            case ScanState.Running:
                summaryLine = $"Scanning… {_scanProgress:N0} entries";
                summaryColor = scanAccent;
                break;
            case ScanState.Done:
                summaryLine = $"{sm.TotalEntries:N0} entries · {sm.SaveFiles:N0} save files · {sm.Archives:N0} archives · {Ui.FormatBytes(sm.Bytes)} · {sm.Elapsed.TotalSeconds:0.0} s{skippedText}";
                summaryColor = Brand.Text2;
                break;
            case ScanState.Cancelled:
                summaryLine = $"Cancelled after {sm.TotalEntries:N0} entries · {sm.SaveFiles:N0} save files{skippedText}";
                summaryColor = Brand.Amber;
                break;
            case ScanState.Failed:
                summaryLine = "Scan failed: " + (string.IsNullOrEmpty(_scanError) ? "unknown error" : _scanError);
                summaryColor = Brand.Rose;
                break;
            default:
                summaryLine = "No scan run yet.";
                summaryColor = Brand.Text3;
                break;
        }
        var canClear = _scanState != ScanState.Idle || _scanRows.Count > 0;
        if (canClear)
            Button(g, "saves:scan:clear", new RectangleF(xi.Right - 64, xi.Y + 85, 64, 24), "Clear", "ghost", null, true, ClearScan, 9.8f);
        Typo.Draw(g, Fit(g, summaryLine, 10f, xi.Width - (canClear ? 72 : 0)), xi.X, xi.Y + 90, Typo.Font(10f), summaryColor);

        var listY = xi.Y + 112;
        const float rowH = 44f;
        var maxScanRows = Math.Max(1, (int)((xi.Bottom - 22 - listY) / rowH));
        if (_scanState == ScanState.Idle && _scanRows.Count == 0)
        {
            Typo.Draw(g, "No results yet.", xi.X, listY + 4, Typo.Font(12.5f, FontStyle.Bold), Brand.Text2);
            Paragraph(g, "Scan saves, the store, a folder or a .zip. Read-only; nothing is extracted or written.",
                xi.X, listY + 26, xi.Width, 10.4f, Brand.Text3, 2, 2.4f);
            Paragraph(g, "Quick checks the active title saves and backups. Full walks the whole store. Open folder and Open zip scan anything you pick. Own store lives under %LOCALAPPDATA%\\SuspicionVI\\data; the game install is never written.",
                xi.X, listY + 70, xi.Width, 10.2f, Brand.Text3, 3, 2.3f);
        }
        else if (_scanRows.Count == 0)
        {
            var empty = _scanState switch
            {
                ScanState.Running => "Scanning…",
                ScanState.Failed => "Nothing listed.",
                ScanState.Cancelled => "Cancelled before any entries were read.",
                _ => "No files matched that scope.",
            };
            Typo.Draw(g, empty, xi.X, listY + 4, Typo.Font(12.5f, FontStyle.Bold), Brand.Text2);
        }
        else
        {
            var shown = Math.Min(_scanRows.Count, maxScanRows);
            for (var i = 0; i < shown; i++)
            {
                var row = _scanRows[i];
                var rr = new RectangleF(xi.X, listY + i * rowH, xi.Width, rowH - 4);
                if (i % 2 == 1)
                    Ui.FillRound(g, rr, 8, Brand.Alpha(Brand.Overlay, 0.35f));
                var pillText = _scanKind == ScanKind.Zip && _scanSource == "Zip"
                    ? "ZIP"
                    : row.Kind switch
                    {
                        ScanFileKind.SaveChunk or ScanFileKind.SaveSlot => "SAVE",
                        ScanFileKind.Backup => "BACKUP",
                        ScanFileKind.Archive => "ARCHIVE",
                        _ => "FILE",
                    };
                var pillColor = row.Kind switch
                {
                    ScanFileKind.SaveChunk or ScanFileKind.SaveSlot => scanAccent,
                    ScanFileKind.Backup => Brand.Green,
                    ScanFileKind.Archive => Brand.Amber,
                    _ => Brand.Text3,
                };
                var glyph = row.Kind switch
                {
                    ScanFileKind.SaveChunk or ScanFileKind.SaveSlot or ScanFileKind.Backup => "save",
                    ScanFileKind.Archive => "folder",
                    _ => "library",
                };
                Brand.DrawGlyph(g, glyph, new RectangleF(rr.X + 6, rr.Y + 9, 17, 17), pillColor, 1.5f);
                Typo.Draw(g, Fit(g, row.Name, 11.5f, rr.Width - 100, FontStyle.Bold), rr.X + 30, rr.Y + 2, Typo.Font(11.5f, FontStyle.Bold), Brand.Text);
                var prefix = !string.IsNullOrEmpty(row.Slot) ? "slot " + row.Slot : row.Kind switch
                {
                    ScanFileKind.Backup => "backup",
                    ScanFileKind.Archive => "archive",
                    ScanFileKind.Manifest => "manifest",
                    _ => "file",
                };
                var meta = $"{prefix} · {Ui.FormatBytes(row.Bytes)} · {row.ModifiedUtc.ToLocalTime():yyyy-MM-dd HH:mm}";
                Typo.Draw(g, Fit(g, meta, 10f, rr.Width - 100), rr.X + 30, rr.Y + 19, Typo.Font(10f), Brand.Text3);
                Ui.Pill(g, rr.Right - 64, rr.Y + 11, pillText, pillColor, Brand.Alpha(pillColor, 0.10f), 8.2f, 6f, 17f);
                var inert = _scanKind == ScanKind.Zip && _scanSource == "Zip";
                if (!inert)
                {
                    var target = row.DisplayPath;
                    Hit("saves:scan:row:" + i, rr, () => _app.RevealPath(target), true);
                }
            }
            if (_scanRows.Count > shown)
                Typo.Draw(g, $"{_scanRows.Count - shown} more results not shown", xi.X + 4, listY + shown * rowH + 2, Typo.Font(10f), Brand.Text3);
        }
    }
    // =====================================================================================
    // ACHIEVEMENTS
    // =====================================================================================
    private void DrawAchievements(Graphics g, RectangleF c)
    {
        var gap = 18f;
        var leftW = (c.Width - gap) * 0.46f;
        var rightW = c.Width - gap - leftW;
        var rx = c.X + leftW + gap;
        var titleDir = ExtraTitleDir();
        var path = Path.Combine(titleDir, "achievements.json");

        var entries = new List<(int Id, int Percent, long? Unlocked, bool Imported)>();
        var schema = 0;
        var seeded = false;
        long fileBytes = 0;
        DateTime fileWhen = default;
        try
        {
            if (File.Exists(path))
            {
                var af = new FileInfo(path);
                fileBytes = af.Length;
                fileWhen = af.LastWriteTime;
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                var root = doc.RootElement;
                if (root.TryGetProperty("schema", out var s) && s.TryGetInt32(out var sv))
                    schema = sv;
                if (root.TryGetProperty("seeded_quiet_import", out var q) && q.ValueKind == JsonValueKind.True)
                    seeded = true;
                if (root.TryGetProperty("entries", out var ent) && ent.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in ent.EnumerateObject())
                    {
                        if (!int.TryParse(prop.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                            continue;
                        var pct = 0;
                        long? unlocked = null;
                        var imported = false;
                        if (prop.Value.ValueKind == JsonValueKind.Object)
                        {
                            if (prop.Value.TryGetProperty("percent", out var p) && p.TryGetInt32(out var pv))
                                pct = pv;
                            if (prop.Value.TryGetProperty("unlocked_at", out var u) && u.ValueKind == JsonValueKind.Number && u.TryGetInt64(out var uv))
                                unlocked = uv;
                            if (prop.Value.TryGetProperty("imported", out var im) && im.ValueKind == JsonValueKind.True)
                                imported = true;
                        }
                        entries.Add((id, pct, unlocked, imported));
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
        }
        entries.Sort((a, b) => a.Id.CompareTo(b.Id));
        var total = entries.Count;
        var complete = entries.Count(e => e.Percent >= 100);
        var unlockedCount = entries.Count(e => e.Unlocked is not null);
        var importedCount = entries.Count(e => e.Imported);
        var avgPct = total > 0 ? entries.Average(e => e.Percent) : 0;

        // ---------- left: progress ----------
        var progCard = new RectangleF(c.X, c.Y, leftW, 300);
        Ui.Card(g, progCard, 14, accent: true);
        var pi = RectangleF.Inflate(progCard, -22, -18);
        CardHeader(g, pi, "Completion", total == 0 ? "NO DATA" : $"{avgPct:0}% AVERAGE", total == 0 ? Brand.Text3 : Brand.Cyan);
        Typo.Draw(g, total == 0 ? "--" : avgPct.ToString("0", CultureInfo.InvariantCulture) + "%", pi.X, pi.Y + 30, Typo.Font(48f, FontStyle.Bold), Brand.Text);
        var bw = Typo.Width(g, total == 0 ? "--" : avgPct.ToString("0", CultureInfo.InvariantCulture) + "%", 48f, FontStyle.Bold);
        Typo.Draw(g, "across " + total + " entr" + (total == 1 ? "y" : "ies"), pi.X + bw + 12, pi.Y + 54, Typo.Font(11.5f), Brand.Text3);
        var my = pi.Y + 100;
        Ui.Meter(g, new RectangleF(pi.X, my, pi.Width, 10), (float)Math.Clamp(avgPct / 100.0, 0, 1), Brand.Cyan);
        my += 28;
        var cols = 3;
        var cw = pi.Width / cols;
        Stat(g, new RectangleF(pi.X, my, cw - 8, 44), "COMPLETE", complete.ToString(CultureInfo.InvariantCulture), Brand.Green, 20f);
        Stat(g, new RectangleF(pi.X + cw, my, cw - 8, 44), "UNLOCKED", unlockedCount.ToString(CultureInfo.InvariantCulture), Brand.Text, 20f);
        Stat(g, new RectangleF(pi.X + cw * 2, my, cw - 8, 44), "IMPORTED", importedCount.ToString(CultureInfo.InvariantCulture), Brand.Lavender, 20f);
        my += 66;
        Paragraph(g, total == 0
                ? "No achievements.json in this title folder yet. Launch the game once and the engine writes the progress file here."
                : $"Schema {schema}. Entries with 100% count as complete; unlocked carries a timestamp from the title; imported marks a seeded quiet import.{(seeded ? " This file was seeded on first run." : string.Empty)}",
            pi.X, my, pi.Width, 10.4f, Brand.Text3, 3, 2.4f);

        // ---------- left: recent unlocks ----------
        var recY = progCard.Bottom + gap;
        var recCard = new RectangleF(c.X, recY, leftW, Math.Max(150, c.Bottom - recY));
        Ui.Card(g, recCard, 14);
        var ri = RectangleF.Inflate(recCard, -22, -18);
        var recent = entries.Where(e => e.Unlocked is not null).OrderByDescending(e => e.Unlocked).Take(9).ToList();
        CardHeader(g, ri, "Recent unlocks", recent.Count == 0 ? "NONE TIMED" : $"{unlockedCount} TIMED", recent.Count == 0 ? Brand.Text3 : Brand.Cyan);
        var ry = ri.Y + 32;
        if (recent.Count == 0)
        {
            Typo.Draw(g, "No timed unlocks recorded.", ri.X, ry + 2, Typo.Font(12.5f, FontStyle.Bold), Brand.Text2);
            Paragraph(g, "Imported progress has no timestamp; entries unlocked in play carry a Unix time that is shown here.", ri.X, ry + 24, ri.Width, 10.5f, Brand.Text3, 2, 2.4f);
        }
        else
        {
            foreach (var e in recent)
            {
                if (ry + 26 > ri.Bottom)
                    break;
                var when = DateTimeOffset.FromUnixTimeSeconds(e.Unlocked!.Value).LocalDateTime;
                Brand.DrawGlyph(g, "check", new RectangleF(ri.X + 4, ry + 4, 14, 14), Brand.Green, 1.8f);
                Typo.Draw(g, $"Entry #{e.Id}", ri.X + 26, ry + 2, Typo.Font(11.5f, FontStyle.Bold), Brand.Text);
                Typo.Draw(g, $"{e.Percent}%", ri.Right - 76, ry + 2, Typo.Font(11f, FontStyle.Bold), e.Percent >= 100 ? Brand.Green : Brand.Amber, StringAlignment.Far, 40);
                Typo.Draw(g, when.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), ri.Right, ry + 3, Typo.Font(10f), Brand.Text3, StringAlignment.Far, 90);
                ry += 26;
            }
        }

        // ---------- right: all entries ----------
        var gridCard = new RectangleF(rx, c.Y, rightW, 512);
        Ui.Card(g, gridCard, 14);
        var gi = RectangleF.Inflate(gridCard, -22, -18);
        CardHeader(g, gi, "All entries", total == 0 ? "EMPTY" : $"{complete}/{total} AT 100%", total == 0 ? Brand.Text3 : complete == total ? Brand.Green : Brand.Cyan);
        var gy = gi.Y + 34;
        if (total == 0)
        {
            Typo.Draw(g, "No progress entries.", gi.X, gy + 4, Typo.Font(13f, FontStyle.Bold), Brand.Text2);
            Paragraph(g, "The engine writes achievements.json under data\\" + Path.GetFileName(titleDir) + " as the title reports progress.", gi.X, gy + 28, gi.Width, 10.8f, Brand.Text3, 2, 2.5f);
        }
        else
        {
            const int gridCols = 5;
            var cellW = (gi.Width + 8) / gridCols;
            const float cellH = 38f;
            var maxRows = Math.Max(1, (int)((gi.Bottom - gy) / cellH));
            var shown = Math.Min(entries.Count, gridCols * maxRows);
            for (var i = 0; i < shown; i++)
            {
                var e = entries[i];
                var col = i % gridCols;
                var row = i / gridCols;
                var r = new RectangleF(gi.X + col * cellW, gy + row * cellH, cellW - 8, cellH - 6);
                var done = e.Percent >= 100;
                var accent = done ? Brand.Green : e.Percent > 0 ? Brand.Cyan : Brand.Muted;
                Ui.FillRound(g, r, 8, done ? Brand.Alpha(Brand.Green, 0.10f) : Brand.Alpha(Brand.Base, 0.9f));
                Ui.StrokeRound(g, r, 8, done ? Brand.Alpha(Brand.Green, 0.45f) : Brand.LineSoft, 1f);
                Typo.Draw(g, "#" + e.Id, r.X + 9, r.Y + 7, Typo.Font(11f, FontStyle.Bold), done ? Brand.Text : Brand.Text2);
                Typo.Draw(g, e.Percent + "%", r.Right - 8, r.Y + 7, Typo.Font(10.5f, FontStyle.Bold), accent, StringAlignment.Far, 44);
            }
            if (entries.Count > shown)
                Typo.Draw(g, $"{entries.Count - shown} more entries in the file", gi.X + 2, gi.Bottom - 16, Typo.Font(10f), Brand.Text3);
        }

        // ---------- right: file ----------
        var fileY = gridCard.Bottom + gap;
        var fileCard = new RectangleF(rx, fileY, rightW, Math.Max(120, c.Bottom - fileY));
        Ui.Card(g, fileCard, 14);
        var fi = RectangleF.Inflate(fileCard, -22, -18);
        CardHeader(g, fi, "Progress file", File.Exists(path) ? "ON DISK" : "MISSING", File.Exists(path) ? Brand.Green : Brand.Amber);
        var fy = fi.Y + 32;
        Typo.Draw(g, Fit(g, path, 10f, fi.Width, FontStyle.Regular, Typo.Mono), fi.X, fy, Typo.Font(10f, FontStyle.Regular, Typo.Mono), Brand.Text2);
        fy += 18;
        Typo.Draw(g, File.Exists(path) ? $"{Ui.FormatBytes(fileBytes)} · modified {fileWhen:yyyy-MM-dd HH:mm} · {total} entries" : "not written yet", fi.X, fy, Typo.Font(10.5f), Brand.Text3);
        var fw = (fi.Width - 10) / 2f;
        Button(g, "ach:data", new RectangleF(fi.X, fi.Bottom - 38, fw, 38), "Open data folder", "outline", "folder", true, () => _app.OpenPath(titleDir), 11.5f);
        Button(g, "ach:refresh", new RectangleF(fi.X + fw + 10, fi.Bottom - 38, fw, 38), "Reload progress", "ghost", "refresh", true, () => Refresh(), 11.5f);
    }

    // =====================================================================================
    // STORAGE
    // =====================================================================================
    private void DrawStorage(Graphics g, RectangleF c)
    {
        var gap = 18f;
        var leftW = (c.Width - gap) * 0.56f;
        var rightW = c.Width - gap - leftW;
        var rx = c.X + leftW + gap;

        var dirs = new (string Name, string Path)[]
        {
            ("cache", _app.Paths.CacheDir),
            ("config", _app.Paths.ConfigDir),
            ("data", _app.Paths.DataDir),
            ("logs", _app.Paths.LogsDir),
            ("mods", _app.Paths.ModsDir),
            ("reports", _app.Paths.ReportsDir),
            ("screenshots", _app.Paths.ScreenshotsDir),
            ("state", _app.Paths.StateDir),
        };
        var rows = new List<(string Name, string Path, long Bytes, int Files)>();
        long totalBytes = 0;
        var totalFiles = 0;
        foreach (var (name, path) in dirs)
        {
            ExtraMeasure(path, out var b, out var f);
            rows.Add((name, path, b, f));
            totalBytes += b;
            totalFiles += f;
        }
        var maxBytes = Math.Max(1, rows.Max(r => r.Bytes));

        // ---------- left: store usage ----------
        var storeCard = new RectangleF(c.X, c.Y, leftW, 430);
        Ui.Card(g, storeCard, 14);
        var si = RectangleF.Inflate(storeCard, -22, -18);
        CardHeader(g, si, "Suspicion store", $"{Ui.FormatBytes(totalBytes)} · {totalFiles} FILES", Brand.Cyan);
        Typo.Draw(g, Fit(g, _app.Paths.Root, 10f, si.Width, FontStyle.Regular, Typo.Mono), si.X, si.Y + 30, Typo.Font(10f, FontStyle.Regular, Typo.Mono), Brand.Text3);
        var y = si.Y + 56;
        const float rh = 40f;
        foreach (var (name, path, bytes, files) in rows)
        {
            Typo.Draw(g, name, si.X + 2, y + 2, Typo.Font(12f, FontStyle.Bold), Brand.Text);
            Typo.Draw(g, $"{files} file{(files == 1 ? "" : "s")}", si.X + 112, y + 3, Typo.Font(10.5f), Brand.Text3);
            var sizeText = Ui.FormatBytes(bytes);
            Typo.Draw(g, sizeText, si.Right - 82, y + 3, Typo.Font(10.8f, FontStyle.Bold), bytes > 0 ? Brand.Text2 : Brand.Muted, StringAlignment.Far, 78);
            Ui.Meter(g, new RectangleF(si.X + 2, y + 21, si.Width - 86, 6), bytes / (float)maxBytes, bytes >= 256L * 1024 * 1024 ? Brand.Amber : Brand.Cyan);
            var openId = "storage:open:" + name;
            Button(g, openId, new RectangleF(si.Right - 72, y - 3, 72, 26), "Open", "ghost", "folder", true, () => _app.OpenFolder(path), 10f);
            y += rh;
        }

        // ---------- left: shared folders ----------
        var shareY = storeCard.Bottom + gap;
        var shareCard = new RectangleF(c.X, shareY, leftW, Math.Max(140, c.Bottom - shareY));
        Ui.Card(g, shareCard, 14);
        var hi = RectangleF.Inflate(shareCard, -22, -18);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var suspectRoot = Path.Combine(local, "Suspect");
        var suspectMods = _app.Paths.SuspectModsDir;
        var gameDir = _app.Settings.GameDir;
        ExtraMeasure(suspectMods, out var smBytes, out var smFiles);
        var shared = new (string Label, string Path, string Detail, Color Accent)[]
        {
            ("Shared mods folder", suspectMods, $"{smFiles} item{(smFiles == 1 ? "" : "s")} · {Ui.FormatBytes(smBytes)} · read-only for the launcher", Brand.Lavender),
            ("Legacy engine store", suspectRoot, Directory.Exists(suspectRoot) ? "existing data the engine can also read (logs, saves, versions)" : "not present on this machine", Brand.Text3),
            ("Game install", gameDir, Directory.Exists(gameDir) ? "read-only - the launcher and engine never write here" : "not found at the configured path", Brand.Green),
        };
        CardHeader(g, hi, "Related folders", "OUTSIDE OUR STORE", Brand.Text3);
        var sy = hi.Y + 34;
        foreach (var (label, path, detail, accent) in shared)
        {
            using (var dot = new SolidBrush(accent))
                g.FillEllipse(dot, hi.X + 2, sy + 5, 7, 7);
            Typo.Draw(g, label, hi.X + 18, sy, Typo.Font(11.5f, FontStyle.Bold), Brand.Text);
            Typo.Draw(g, Fit(g, path, 9.8f, hi.Width - 110, FontStyle.Regular, Typo.Mono), hi.X + 18, sy + 16, Typo.Font(9.8f, FontStyle.Regular, Typo.Mono), Brand.Text2);
            Typo.Draw(g, Fit(g, detail, 10f, hi.Width - 110), hi.X + 18, sy + 31, Typo.Font(10f), Brand.Text3);
            var btnId = "storage:rel:" + label;
            Button(g, btnId, new RectangleF(hi.Right - 86, sy + 6, 86, 28), "Open", "ghost", "folder", Directory.Exists(path), () => _app.OpenFolder(path), 10f);
            sy += 56;
        }

        // ---------- right: maintenance ----------
        var maintCard = new RectangleF(rx, c.Y, rightW, c.Height);
        Ui.Card(g, maintCard, 14);
        var mi = RectangleF.Inflate(maintCard, -22, -18);
        CardHeader(g, mi, "Maintenance");
        var my = mi.Y + 32;
        Typo.Draw(g, "Translated shader and pipeline cache", mi.X, my, Typo.Font(12f, FontStyle.Bold), Brand.Text);
        Paragraph(g, "Clear it after a driver update or if the engine reports stale pipelines; the game rebuilds it on the next launch.", mi.X, my + 18, mi.Width, 10.4f, Brand.Text3, 2, 2.3f);
        my += 58;
        Button(g, "storage:clear-cache", new RectangleF(mi.X, my, mi.Width, 38), "Clear shader cache", "outline", "trash", !_app.IsRunning, () => _app.ClearShaderCache(), 11.5f);
        my += 46;
        var cacheBytes = rows.First(r => r.Name == "cache").Bytes;
        Typo.Draw(g, cacheBytes > 0 ? $"{Ui.FormatBytes(cacheBytes)} in the cache folder" : "Cache is already empty", mi.X + 2, my, Typo.Font(10f), Brand.Text3);
        my += 24;
        Ui.Divider(g, mi.X, my, mi.Width, Brand.LineSoft);
        my += 16;
        Typo.Draw(g, "Folders", mi.X, my, Typo.Font(12f, FontStyle.Bold), Brand.Text);
        my += 24;
        var half = (mi.Width - 10) / 2f;
        var quick = new (string Label, string Glyph, string Path)[]
        {
            ("Store folder", "folder", _app.Paths.Root),
            ("Logs", "news", _app.Paths.LogsDir),
            ("Screenshots", "graphics", _app.Paths.ScreenshotsDir),
            ("Mods", "mods", _app.Paths.ModsDir),
            ("Data", "save", _app.Paths.DataDir),
            ("Reports", "shield", _app.Paths.ReportsDir),
        };
        for (var i = 0; i < quick.Length; i++)
        {
            var col = i % 2;
            var row = i / 2;
            var q = quick[i];
            Button(g, "storage:q:" + q.Label, new RectangleF(mi.X + col * (half + 10), my + row * 42, half, 36), q.Label, "ghost", q.Glyph, true, () => _app.OpenFolder(q.Path), 11f);
        }
        my += 3 * 42 + 6;
        Ui.Divider(g, mi.X, my, mi.Width, Brand.LineSoft);
        my += 14;
        Paragraph(g, "Storage here is only what the launcher and engine fork write: shader caches, the active config, logs, frame-time captures, screenshots, reports and state files. The GTA6 install in C:\\Games\\GTA6 stays untouched.",
            mi.X, my, mi.Width, 10.4f, Brand.Text3, 5, 2.4f);
        Button(g, "storage:rescan", new RectangleF(mi.X, mi.Bottom - 38, mi.Width, 38), "Rescan folders", "outline", "refresh", true, () => Refresh(), 11.5f);
    }

    // =====================================================================================
    // VERSIONS
    // =====================================================================================
    private void DrawVersions(Graphics g, RectangleF c)
    {
        var gap = 18f;
        var leftW = (c.Width - gap) * 0.55f;
        var rightW = c.Width - gap - leftW;
        var rx = c.X + leftW + gap;
        var portDir = ExtraPortDir();
        var engineExe = _app.Engine.ResolveEngineExe();
        var gameExe = EngineLauncher.ResolveGameExe(_app.Settings.GameDir);
        var launcherExe = Environment.ProcessPath ?? Application.ExecutablePath;

        // ---------- left: components ----------
        var compCard = new RectangleF(c.X, c.Y, leftW, 388);
        Ui.Card(g, compCard, 14);
        var ci = RectangleF.Inflate(compCard, -22, -18);
        CardHeader(g, ci, "Components", "LAUNCHER + ENGINE + GAME", Brand.Cyan);
        var comps = new (string Role, string Name, string Desc, string Path, Color Accent)[]
        {
            ("LAUNCHER", Brand.Name + " " + Brand.Edition + " · v" + Brand.Version, "Own WinForms launcher - original layout, 21 pages", launcherExe, Brand.Cyan),
            ("ENGINE", EngineLauncher.EngineExeName + " · " + Brand.Version, "Suspicion VI engine fork - runs the game with the active TOML", engineExe, Brand.Lavender),
            ("GAME", EngineLauncher.GameExeName, "Read-only game executable passed to the engine as its run target", gameExe, Brand.Green),
        };
        var y = ci.Y + 32;
        foreach (var (role, name, desc, path, accent) in comps)
        {
            var (ver, bytes, when) = ExtraFileInfo(path);
            var r = new RectangleF(ci.X, y, ci.Width, 92);
            Ui.FillRound(g, r, 10, Brand.Mix(Brand.Base, Brand.Overlay, 0.35f));
            Ui.StrokeRound(g, r, 10, Brand.LineSoft, 1f);
            Ui.Pill(g, r.X + 14, r.Y + 12, role, accent, Brand.Alpha(accent, 0.12f), 8.4f, 8f, 18f);
            Typo.Draw(g, Fit(g, name, 13f, r.Width - 190, FontStyle.Bold), r.X + 14, r.Y + 36, Typo.Font(13f, FontStyle.Bold), Brand.Text);
            var state = ver == "missing" ? "NOT FOUND" : $"file v{ver} · {Ui.FormatBytes(bytes)}";
            Typo.Draw(g, state, r.Right - 14, r.Y + 13, Typo.Font(10.3f, FontStyle.Bold), ver == "missing" ? Brand.Rose : Brand.Text3, StringAlignment.Far, 190);
            Typo.Draw(g, Fit(g, path, 9.6f, r.Width - 28, FontStyle.Regular, Typo.Mono), r.X + 14, r.Y + 55, Typo.Font(9.6f, FontStyle.Regular, Typo.Mono), Brand.Text2);
            Typo.Draw(g, Fit(g, desc, 10f, r.Width - 28), r.X + 14, r.Y + 72, Typo.Font(10f), Brand.Text3);
            y += 100;
        }
        Typo.Draw(g, Fit(g, "Port folder: " + portDir, 10f, ci.Width, FontStyle.Regular, Typo.Mono), ci.X + 2, ci.Bottom - 16, Typo.Font(10f, FontStyle.Regular, Typo.Mono), Brand.Muted);

        // ---------- left: presets ----------
        var preY = compCard.Bottom + gap;
        var preCard = new RectangleF(c.X, preY, leftW, Math.Max(150, c.Bottom - preY));
        Ui.Card(g, preCard, 14);
        var pi = RectangleF.Inflate(preCard, -22, -18);
        CardHeader(g, pi, "Profiles in this build", PresetCatalog.All.Count + " PRESETS", Brand.Text3);
        var py = pi.Y + 34;
        foreach (var preset in PresetCatalog.All)
        {
            var active = string.Equals(preset.Id, _app.Settings.Preset, StringComparison.OrdinalIgnoreCase);
            var r = new RectangleF(pi.X, py, pi.Width, 62);
            Ui.FillRound(g, r, 10, active ? Brand.Overlay : Brand.Base);
            Ui.StrokeRound(g, r, 10, active ? Brand.Alpha(Brand.Cyan, 0.55f) : Brand.LineSoft, 1f);
            Typo.Draw(g, preset.Name.Split(" - ")[0], r.X + 14, r.Y + 10, Typo.Font(13f, FontStyle.Bold), Brand.Text);
            Typo.Draw(g, preset.Id + ".toml", r.X + 14, r.Y + 31, Typo.Font(10f, FontStyle.Regular, Typo.Mono), Brand.Text3);
            var tag = active ? (_app.CustomActive ? "CUSTOM ON TOP" : "ACTIVE") : "STANDBY";
            var tagColor = active ? (_app.CustomActive ? Brand.Amber : Brand.Green) : Brand.Text3;
            var tw = Ui.PillWidth(g, tag, 8.4f, 8f);
            Ui.Pill(g, r.Right - 14 - tw, r.Y + 11, tag, tagColor, Brand.Alpha(tagColor, 0.12f), 8.4f, 8f, 18f);
            py += 70;
        }
        if (pi.Bottom - py > 34)
            Typo.Draw(g, Fit(g, _app.CustomActive ? "config\\custom.toml is active on top of " + _app.CurrentPreset.Id + ".toml" : "No custom.toml - running " + _app.CurrentPreset.Id + ".toml unmodified", 10.3f, pi.Width), pi.X + 2, py + 2, Typo.Font(10.3f), _app.CustomActive ? Brand.Amber : Brand.Text3);

        // ---------- right: runtime DLL folders ----------
        var dllCard = new RectangleF(rx, c.Y, rightW, 388);
        Ui.Card(g, dllCard, 14);
        var di = RectangleF.Inflate(dllCard, -22, -18);
        CardHeader(g, di, "Runtime DLL folders", "BESIDE THE ENGINE", Brand.Text3);
        var rtDirs = new (string Name, string Desc, Color Accent)[]
        {
            ("dlss", "DLSS Super Resolution and Ray Reconstruction", Brand.Cyan),
            ("dlssnr", "DLSS 5 Neural Rendering model files", Brand.Lavender),
            ("streamline", "NVIDIA Streamline interposer and Reflex", Brand.Green),
        };
        var dy = di.Y + 34;
        foreach (var (name, desc, accent) in rtDirs)
        {
            var dir = Path.Combine(portDir, name);
            var dlls = new List<(string Name, long Bytes)>();
            try
            {
                if (Directory.Exists(dir))
                {
                    foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories))
                        dlls.Add((f.Name, f.Length));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
            dlls.Sort((a, b) => b.Bytes.CompareTo(a.Bytes));
            var total = dlls.Sum(d => d.Bytes);
            var r = new RectangleF(di.X, dy, di.Width, 96);
            Ui.FillRound(g, r, 10, Brand.Mix(Brand.Base, Brand.Overlay, 0.35f));
            Ui.StrokeRound(g, r, 10, Brand.LineSoft, 1f);
            using (var dot = new SolidBrush(accent))
                g.FillEllipse(dot, r.X + 14, r.Y + 15, 8, 8);
            Typo.Draw(g, name, r.X + 30, r.Y + 9, Typo.Font(13.5f, FontStyle.Bold), Brand.Text);
            Typo.Draw(g, dlls.Count == 0 ? "not present" : $"{dlls.Count} file{(dlls.Count == 1 ? "" : "s")} · {Ui.FormatBytes(total)}", r.Right - 14, r.Y + 11, Typo.Font(10.5f, FontStyle.Bold), dlls.Count == 0 ? Brand.Amber : Brand.Text3, StringAlignment.Far, 170);
            Typo.Draw(g, Fit(g, desc, 10.2f, r.Width - 110), r.X + 30, r.Y + 29, Typo.Font(10.2f), Brand.Text3);
            var list = dlls.Count == 0 ? "(folder empty or missing)" : string.Join(", ", dlls.Take(4).Select(d => d.Name)) + (dlls.Count > 4 ? $" +{dlls.Count - 4} more" : string.Empty);
            Typo.Draw(g, Fit(g, list, 9.8f, r.Width - 110, FontStyle.Regular, Typo.Mono), r.X + 14, r.Y + 48, Typo.Font(9.8f, FontStyle.Regular, Typo.Mono), Brand.Text2);
            Typo.Draw(g, Fit(g, dir, 9.5f, r.Width - 110, FontStyle.Regular, Typo.Mono), r.X + 14, r.Y + 65, Typo.Font(9.5f, FontStyle.Regular, Typo.Mono), Brand.Muted);
            Button(g, "ver:open:" + name, new RectangleF(r.Right - 84, r.Y + 30, 70, 26), "Open", "ghost", "folder", Directory.Exists(dir), () => _app.OpenFolder(dir), 10f);
            dy += 104;
        }

        // ---------- right: notes ----------
        var noteY = dllCard.Bottom + gap;
        var noteCard = new RectangleF(rx, noteY, rightW, Math.Max(150, c.Bottom - noteY));
        Ui.Card(g, noteCard, 14);
        var ni = RectangleF.Inflate(noteCard, -22, -18);
        CardHeader(g, ni, "Version notes");
        var ny = ni.Y + 32;
        var notes = new (string Title, string Body, Color Accent)[]
        {
            ("One pair of binaries", "SuspicionLauncher.exe starts the engine and configures it; SuspicionVI.exe runs the game. Neither replaces the other.", Brand.Cyan),
            ("Game stays stock", "The game executable is launched with the generated config and environment; its files on disk are never patched.", Brand.Green),
            ("DLL folders are read-only", "Runtime DLLs ship beside the engine. This page lists what is present; the in-app updater replaces the whole install folder from a verified release zip.", Brand.Lavender),
        };
        foreach (var (title, body, accent) in notes)
        {
            using (var dot = new SolidBrush(accent))
                g.FillEllipse(dot, ni.X + 2, ny + 5, 7, 7);
            Typo.Draw(g, title, ni.X + 18, ny, Typo.Font(11.5f, FontStyle.Bold), Brand.Text);
            Paragraph(g, body, ni.X + 18, ny + 17, ni.Width - 18, 10.3f, Brand.Text3, 2, 2.3f);
            ny += 56;
        }
    }

    // =====================================================================================
    // COMMUNITY
    // =====================================================================================
    private void DrawCommunity(Graphics g, RectangleF c)
    {
        var gap = 18f;
        var leftW = (c.Width - gap) * 0.54f;
        var rightW = c.Width - gap - leftW;
        var rx = c.X + leftW + gap;
        var portDir = ExtraPortDir();

        // ---------- left: documents ----------
        var docCard = new RectangleF(c.X, c.Y, leftW, 372);
        Ui.Card(g, docCard, 14);
        var di = RectangleF.Inflate(docCard, -22, -18);
        CardHeader(g, di, "Project documents", "LOCAL FILES", Brand.Text3);
        var docs = new (string Name, string Desc, string Glyph)[]
        {
            ("README.md", "How the launcher, engine fork and preset fit together", "news"),
            ("NOTICE-SUSPICION.md", "Attribution and what changed against the reference engine", "shield"),
            ("NOTICE.md", "Upstream third-party notices carried by the engine", "library"),
            ("LICENSE", "Licence text for this port", "lock"),
        };
        var y = di.Y + 34;
        foreach (var (name, desc, glyph) in docs)
        {
            var path = Path.Combine(portDir, name);
            var exists = File.Exists(path);
            long bytes = 0;
            try { if (exists) bytes = new FileInfo(path).Length; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            Brand.DrawGlyph(g, glyph, new RectangleF(di.X + 4, y + 5, 18, 18), exists ? Brand.Cyan : Brand.Muted, 1.5f);
            Typo.Draw(g, name, di.X + 32, y, Typo.Font(12.5f, FontStyle.Bold), exists ? Brand.Text : Brand.Muted);
            Typo.Draw(g, Fit(g, desc, 10.2f, di.Width - 140), di.X + 32, y + 18, Typo.Font(10.2f), Brand.Text3);
            Typo.Draw(g, exists ? Ui.FormatBytes(bytes) : "not found", di.Right - 92, y + 7, Typo.Font(10f), exists ? Brand.Text3 : Brand.Amber, StringAlignment.Far, 56);
            Button(g, "comm:doc:" + name, new RectangleF(di.Right - 84, y + 3, 84, 28), "Open", "ghost", "external", exists, () => _app.OpenPath(path), 10f);
            y += 52;
        }
        Typo.Draw(g, Fit(g, "Docs live beside the engine: " + portDir, 9.8f, di.Width, FontStyle.Regular, Typo.Mono), di.X + 2, di.Bottom - 16, Typo.Font(9.8f, FontStyle.Regular, Typo.Mono), Brand.Muted);

        // ---------- left: credits ----------
        var creditY = docCard.Bottom + gap;
        var creditCard = new RectangleF(c.X, creditY, leftW, Math.Max(160, c.Bottom - creditY));
        Ui.Card(g, creditCard, 14);
        var ci = RectangleF.Inflate(creditCard, -22, -18);
        CardHeader(g, ci, "Credits", Brand.Slogan, Brand.Cyan);
        var credits = new (string Role, string Text, Color Accent)[]
        {
            ("LAUNCHER", "Suspicion VI launcher - midnight-glass WinForms shell, 21 pages, own store under %LOCALAPPDATA%\\SuspicionVI.", Brand.Cyan),
            ("ENGINE FORK", "Suspicion VI " + Brand.Version + " - fork of the reference engine with the Suspicion identity, overlay theme and graphics fixes.", Brand.Lavender),
            ("GRAPHICS", "NVIDIA DLSS, Ray Reconstruction and Reflex runtime components remain the property of their authors; see NOTICE.md.", Brand.Green),
        };
        var cy = ci.Y + 34;
        foreach (var (role, text, accent) in credits)
        {
            using (var dot = new SolidBrush(accent))
                g.FillEllipse(dot, ci.X + 2, cy + 5, 7, 7);
            Typo.Tracked(g, role, ci.X + 18, cy, 9.2f, accent, 1.2f);
            Paragraph(g, text, ci.X + 18, cy + 17, ci.Width - 18, 10.5f, Brand.Text2, 3, 2.4f);
            cy += 62;
        }

        // ---------- right: channels ----------
        var chCard = new RectangleF(rx, c.Y, rightW, 346);
        Ui.Card(g, chCard, 14);
        var chi = RectangleF.Inflate(chCard, -22, -18);
        CardHeader(g, chi, "Support & channels", "OFFLINE BY DESIGN", Brand.Amber);
        var channels = new (string Title, string Body, string Action, string Glyph, Action OnClick)[]
        {
            ("Bug reports folder", "Screenshots, logs and reports the engine writes stay in your store. Open reports to collect them into a report.", "Open reports", "shield", () => _app.OpenFolder(_app.Paths.ReportsDir)),
            ("Logs folder", "Every launch writes a log and a frame-time file under logs\\ - attach the newest pair when reporting a frame-rate issue.", "Open logs", "news", () => _app.OpenFolder(_app.Paths.LogsDir)),
            ("Screenshots", "In-game captures from the overlay land in the store's screenshots folder.", "Open screenshots", "graphics", () => _app.OpenFolder(_app.Paths.ScreenshotsDir)),
            ("Engine log", "The live engine log tail, hardware report and launch plan are on the Diagnostics page.", "Open Diagnostics", "diagnostics", () => SetPage(Pages.Diagnostics)),
        };
        var chy = chi.Y + 34;
        foreach (var (title, body, action, glyph, onClick) in channels)
        {
            Typo.Draw(g, title, chi.X + 2, chy, Typo.Font(12f, FontStyle.Bold), Brand.Text);
            Paragraph(g, body, chi.X + 2, chy + 18, chi.Width - 130, 10.3f, Brand.Text3, 3, 2.3f);
            Button(g, "comm:ch:" + action, new RectangleF(chi.Right - 122, chy + 2, 122, 30), action, "outline", glyph, true, onClick, 10.2f);
            chy += 68;
        }

        // ---------- right: honest scope ----------
        var scCard = new RectangleF(rx, chCard.Bottom + gap, rightW, Math.Max(150, c.Bottom - chCard.Bottom - gap));
        Ui.Card(g, scCard, 14);
        var si = RectangleF.Inflate(scCard, -22, -18);
        CardHeader(g, si, "What is not bundled", "HONEST NOTES", Brand.Amber);
        var scope = new (string Title, string Body)[]
        {
            ("No account or login", "The launcher has no sign-in, cloud sync, payment or remote profile. Everything runs from the local store."),
            ("Updates wait for your click", "A check runs once per launch, but nothing downloads or replaces files until you press Download and Restart & update; the old install stays intact if anything fails."),
            ("No remote mod browser", "Mods come from the local Suspicion mods folder and the shared legacy mods folder; see the Mods page."),
            ("No hosted community backend", "There is no chat, forum or telemetry endpoint in this build; the Logs and Reports folders are the support path."),
        };
        var sy = si.Y + 32;
        foreach (var (title, body) in scope)
        {
            using (var dot = new SolidBrush(Brand.Amber))
                g.FillEllipse(dot, si.X + 2, sy + 5, 7, 7);
            Typo.Draw(g, title, si.X + 18, sy, Typo.Font(11.5f, FontStyle.Bold), Brand.Text);
            Paragraph(g, body, si.X + 18, sy + 17, si.Width - 18, 10.3f, Brand.Text3, 2, 2.3f);
            sy += 52;
        }
    }
}
