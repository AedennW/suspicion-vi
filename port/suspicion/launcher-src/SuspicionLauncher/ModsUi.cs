using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.IO.Compression;

namespace Suspicion.Launcher;

// Mods page: add by drop or picker (look first, put in on confirm), enable/disable, remove to backups.
internal sealed partial class ShellView
{
    private readonly List<PreparedMod> _modPending = [];
    private readonly List<string> _modResults = [];
    private bool _modWorking;
    private bool _dropActive;
    private bool _dropHover;

    public void AddModsPaths(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
            return;
        if (_modWorking)
        {
            _app.Notify("Still reading the last mod - give it a second.", 3);
            return;
        }
        _modWorking = true;
        _modResults.Clear();
        ClearPending();
        if (Page != Pages.Mods)
            SetPage(Pages.Mods);
        Refresh();
        _ = PrepareModsAsync(paths.ToArray());
    }

    private async Task PrepareModsAsync(string[] paths)
    {
        try
        {
            var prepared = await Task.Run(() => _app.Mods.PrepareAll(paths));
            if (IsDisposed)
            {
                foreach (var p in prepared)
                    p.Dispose();
                return;
            }
            _modPending.AddRange(prepared);
            if (_modPending.Count == 0)
                _modResults.Add("Nothing to add.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            _modResults.Add("Could not read what was given: " + ex.Message);
        }
        _modWorking = false;
        if (!IsDisposed)
            Refresh();
    }

    private void ClearPending()
    {
        foreach (var p in _modPending)
            p.Dispose();
        _modPending.Clear();
    }

    private void AdvancePending()
    {
        if (_modPending.Count == 0)
            return;
        _modPending[0].Dispose();
        _modPending.RemoveAt(0);
    }

    private void PutPendingIn(PreparedMod prepared, bool replace)
    {
        var (added, error) = _app.Mods.Commit(prepared, replace);
        if (error is not null)
        {
            _app.Notify(error, 5);
            return;
        }
        var look = prepared.Look!;
        var line = $"Added {look.Name} ({look.Files.Count} file{(look.Files.Count == 1 ? "" : "s")})";
        if (added is not null && added.BackupDir.Length > 0)
            line += " - replaced files backed up to " + added.BackupDir;
        _modResults.Add(line);
        TrimResults();
        AdvancePending();
        _app.Notify($"Added {look.Name}.", 3.5);
        Refresh();
    }

    private void CancelPending()
    {
        if (_modPending.Count == 0)
            return;
        _modResults.Add($"Left {_modPending[0].Name} out.");
        TrimResults();
        AdvancePending();
        Refresh();
    }

    private void TrimResults()
    {
        while (_modResults.Count > 4)
            _modResults.RemoveAt(0);
    }

    // ---------- drag and drop ----------

    private void WireModsDragDrop()
    {
        DragEnter += OnModsDragEnter;
        DragOver += OnModsDragOver;
        DragLeave += (_, _) =>
        {
            if (!_dropActive && !_dropHover)
                return;
            _dropActive = false;
            _dropHover = false;
            Invalidate();
        };
        DragDrop += OnModsDragDrop;
    }

    private static bool HasFiles(DragEventArgs e) => e.Data?.GetDataPresent(DataFormats.FileDrop) == true;

    private void OnModsDragEnter(object? sender, DragEventArgs e)
    {
        if (!HasFiles(e))
        {
            e.Effect = DragDropEffects.None;
            return;
        }
        e.Effect = DragDropEffects.Copy;
        _dropActive = true;
        _dropHover = Page == Pages.Mods;
        Invalidate();
    }

    private void OnModsDragOver(object? sender, DragEventArgs e)
    {
        e.Effect = HasFiles(e) ? DragDropEffects.Copy : DragDropEffects.None;
        var pt = Logical(PointToClient(new Point(e.X, e.Y)));
        UpdateDropHover(pt);
    }

    private void OnModsDragDrop(object? sender, DragEventArgs e)
    {
        _dropActive = false;
        _dropHover = false;
        if (e.Data?.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            AddModsPaths(files);
        else
            Refresh();
    }

    private void UpdateDropHover(PointF pt)
    {
        var inside = _content.Contains(pt) && Page == Pages.Mods;
        if (inside != _dropHover)
        {
            _dropHover = inside;
            Invalidate();
        }
    }

    private void DrawDropOverlay(Graphics g, float w, float h)
    {
        var r = _content;
        if (r.Width <= 0 || r.Height <= 0)
            return;
        var hover = _dropHover;
        var acc = _app.Settings.SeasonalFx ? Brand.SeasonAccent(_season) : Brand.Cyan;
        Ui.FillRound(g, r, 16, Brand.Alpha(acc, hover ? 0.075f : 0.035f));
        using (var pen = new Pen(Brand.Alpha(acc, hover ? 0.9f : 0.5f), 1.6f) { DashStyle = DashStyle.Dash, DashPattern = [7f, 4f] })
        using (var path = Ui.Round(r, 16))
            g.DrawPath(pen, path);
        var label = hover ? "Release to add this mod" : "Drop on the Mods page to add a mod";
        const string sub = "Look first - nothing is copied until you confirm";
        var tw = Math.Max(Typo.Width(g, label, 14f, FontStyle.Bold), Typo.Width(g, sub, 10.5f));
        var bw = tw + 98;
        var box = new RectangleF(r.X + (r.Width - bw) / 2f, r.Y + r.Height / 2f - 34, bw, 68);
        Ui.FillRound(g, box, 14, Brand.Base);
        Ui.StrokeRound(g, box, 14, Brand.Alpha(acc, hover ? 0.75f : 0.42f), 1f);
        var tile = new RectangleF(box.X + 16, box.Y + 16, 36, 36);
        Ui.FillRound(g, tile, 10, Brand.Alpha(acc, hover ? 0.2f : 0.12f));
        Brand.DrawGlyph(g, "mods", new RectangleF(tile.X + 8, tile.Y + 8, 20, 20), acc, 1.5f);
        Typo.Draw(g, label, box.X + 64, box.Y + 14, Typo.Font(14f, FontStyle.Bold), Brand.Text);
        Typo.Draw(g, sub, box.X + 64, box.Y + 38, Typo.Font(10.5f), Brand.Text3);
    }

    // ---------- page ----------

    private static readonly string[] DropKinds = [".zip", ".7z", ".rar", "folder", ".dll", ".asi"];

    private void DrawModsPage(Graphics g, RectangleF c)
    {
        var mods = _app.Mods;
        var ownEntries = SafeTopEntries(mods.ModsDir);
        var ownedTop = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rec in mods.Records)
            foreach (var f in rec.Files)
                ownedTop.Add(f.Split('/')[0]);
        var untracked = ownEntries.Where(e => !ownedTop.Contains(Path.GetFileName(e))).ToList();
        var shared = SafeTopEntries(_app.Paths.SuspectModsDir);

        var activeCount = mods.Records.Count(mods.IsActive);
        foreach (var path in untracked)
        {
            var name = Path.GetFileName(path);
            if (!Directory.Exists(path) && ModsManager.IsLibraryEntry(name) && !name.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase))
                activeCount++;
        }
        var installedCount = mods.Records.Count + untracked.Count;

        var conflicts = mods.Conflicts();
        var hero = new RectangleF(c.X, c.Y, c.Width, 108f);
        DrawModsHero(g, hero, installedCount, activeCount, shared.Count, conflicts.Files.Count);

        var gap = 18f;
        var bodyY = hero.Bottom + gap;
        var bodyH = Math.Max(160f, c.Bottom - bodyY);
        var leftW = (c.Width - gap) * 0.57f;
        var rightW = c.Width - gap - leftW;
        var rx = c.X + leftW + gap;

        var pending = _modPending.Count > 0 ? _modPending[0] : null;
        var shownResults = Math.Min(3, _modResults.Count);
        var addH = pending is not null ? 248f : 134f + (shownResults > 0 ? 12f + shownResults * 22f : 0f);
        var addCard = new RectangleF(c.X, bodyY, leftW, addH);
        Ui.Card(g, addCard, 14);
        var ai = RectangleF.Inflate(addCard, -20, -16);
        CardHeader(g, ai, "Add a mod",
            _modWorking ? "READING..." : _dropHover ? "RELEASE TO ADD" : _modPending.Count > 0 ? $"{_modPending.Count} READY" : "DROP OR PICK",
            _modWorking || _dropHover || _modPending.Count > 0 ? (_app.Settings.SeasonalFx ? Brand.SeasonAccent(_season) : Brand.Cyan) : Brand.Text3);
        var ay = ai.Y + 30;
        if (_modWorking)
        {
            DrawReadingState(g, new RectangleF(ai.X, ay, ai.Width, 68));
        }
        else if (pending is not null)
        {
            DrawPendingMod(g, ai, ay, pending);
        }
        else
        {
            DrawDropZone(g, new RectangleF(ai.X, ay, ai.Width, 68));
            if (shownResults > 0)
            {
                var ry = ay + 68 + 10;
                var start = _modResults.Count - shownResults;
                for (var i = 0; i < shownResults; i++)
                {
                    var line = _modResults[start + i];
                    var isLast = i == shownResults - 1;
                    Brand.DrawGlyph(g, "check", new RectangleF(ai.X + 2, ry + 4, 12, 12), Brand.Green, 1.8f);
                    var textW = ai.Width - 28 - (isLast ? 22 : 0);
                    Typo.Draw(g, Fit(g, line, 10.2f, textW), ai.X + 20, ry + 1, Typo.Font(10.2f), isLast ? Brand.Text2 : Brand.Text3);
                    if (isLast)
                    {
                        var closeR = new RectangleF(ai.Right - 22, ry - 1, 22, 20);
                        var cg = Glow("mods:said-close");
                        if (cg > 0.01f)
                            Ui.FillRound(g, closeR, 6, Brand.Alpha(Brand.Hover, cg * 0.8f));
                        Brand.DrawGlyph(g, "close", new RectangleF(closeR.X + 5, closeR.Y + 4, 12, 12), Brand.Mix(Brand.Text3, Brand.Text, cg), 1.5f);
                        Hit("mods:said-close", closeR, () => { _modResults.Clear(); Refresh(); });
                    }
                    ry += 22;
                }
            }
        }

        var listY = addCard.Bottom + gap;
        var listCard = new RectangleF(c.X, listY, leftW, Math.Max(150f, c.Bottom - listY));
        Ui.Card(g, listCard, 14);
        var li = RectangleF.Inflate(listCard, -20, -16);
        DrawModsList(g, li, conflicts);

        // ---------- right: what the launcher passes + scope notes ----------
        var envRows = new (string Key, string Value)[]
        {
            ("SUSPECT_MODS_DIR", _app.Settings.ModsEnabled ? _app.Paths.ModsDir : "(not set - mods off)"),
            ("(auto) shared mods", Path.Combine("%LOCALAPPDATA%", "Suspect", "mods")),
            ("SUSPECT_NO_MODS", _app.Settings.ModsEnabled ? "(not set)" : "1"),
            ("SUSPECT_CACHE_DIR", _app.Paths.CacheDir),
            ("SUSPECT_DATA_DIR", _app.Paths.DataDir),
            ("SUSPECT_SCREENSHOTS", _app.Paths.ScreenshotsDir),
            ("SUSPECT_BUG_REPORTS", _app.Paths.ReportsDir),
        };
        var howH = 16f + 30f + envRows.Length * 31f + 12f;
        var howCard = new RectangleF(rx, bodyY, rightW, howH);
        Ui.Card(g, howCard, 14);
        var hi = RectangleF.Inflate(howCard, -20, -16);
        CardHeader(g, hi, "What the launcher passes", _app.Settings.ModsEnabled ? "MODS ON" : "MODS OFF", _app.Settings.ModsEnabled ? Brand.Green : Brand.Text3);
        var ey = hi.Y + 30;
        foreach (var (key, value) in envRows)
        {
            Typo.Draw(g, key, hi.X + 2, ey, Typo.Font(10f, FontStyle.Bold, Typo.Mono), Brand.Cyan);
            Typo.Draw(g, Fit(g, value, 9.6f, hi.Width - 10, FontStyle.Regular, Typo.Mono), hi.X + 2, ey + 13, Typo.Font(9.6f, FontStyle.Regular, Typo.Mono), Brand.Text3);
            ey += 31;
        }

        var limitsCard = new RectangleF(rx, howCard.Bottom + gap, rightW, Math.Max(150f, bodyY + bodyH - howCard.Bottom - gap));
        Ui.Card(g, limitsCard, 14);
        var mi = RectangleF.Inflate(limitsCard, -20, -16);
        CardHeader(g, mi, "Mod scope & limits");
        var notes = new (string Title, string Body, Color Accent)[]
        {
            ("Look first, copy on confirm", "Adding a mod reads the archive or folder and shows what would be copied, replaced or skipped before anything lands in the mods folder. Old files that get replaced are moved to the store's backups folder.", Brand.Cyan),
            ("Switch off, remove to backups", "Switching a mod off renames its .dll / .asi libraries to .disabled so the engine skips them. Removing moves the files to backups; nothing is deleted outright.", Brand.Lavender),
            ("Shared folder stays read-only", "Mods under %LOCALAPPDATA%\\Suspect\\mods are discovered by the engine and listed here without switches or remove buttons. Game install C:\\Games\\GTA6 is never touched.", Brand.Green),
        };
        var my = mi.Y + 30;
        foreach (var (nt, nb, accent) in notes)
        {
            Ui.FillRound(g, new RectangleF(mi.X, my + 2, 3, 12), 1.5f, accent);
            Typo.Draw(g, nt, mi.X + 14, my, Typo.Font(11.5f, FontStyle.Bold), Brand.Text);
            Paragraph(g, nb, mi.X + 14, my + 17, mi.Width - 14, 10.2f, Brand.Text3, 3, 2.6f);
            my += 74;
        }
    }

    private void DrawModsHero(Graphics g, RectangleF hero, int installed, int active, int shared, int sharedFiles = 0)
    {
        Ui.Card(g, hero, 16, accent: true);
        var seasonal = _app.Settings.SeasonalFx;
        var acc1 = seasonal ? Brand.SeasonAccent(_season) : Brand.Cyan;
        var acc2 = seasonal ? Brand.SeasonAccent2(_season) : Brand.Lavender;
        var saved = g.Save();
        try
        {
            using (var clip = Ui.Round(hero, 16))
                g.SetClip(clip);
            Ui.GradientFill(g, new RectangleF(hero.Right - 400, hero.Y, 400, hero.Height),
                [Brand.Alpha(acc1, 0f), Brand.Alpha(acc2, 0.045f), Brand.Alpha(acc1, 0.10f)],
                [0f, 0.55f, 1f], 0f);
            // faint ion line at the bottom edge
            using var edge = new LinearGradientBrush(new RectangleF(hero.X, hero.Bottom - 2, hero.Width, 2), Brand.Alpha(acc1, 0f), Brand.Alpha(acc1, 0f), 0f);
            edge.InterpolationColors = new ColorBlend(3)
            {
                Colors = [Brand.Alpha(acc1, 0f), Brand.Alpha(acc1, 0.35f), Brand.Alpha(acc2, 0f)],
                Positions = [0f, 0.5f, 1f],
            };
            g.FillRectangle(edge, hero.X, hero.Bottom - 2, hero.Width, 2);
        }
        finally
        {
            g.Restore(saved);
        }

        var tile = new RectangleF(hero.X + 20, hero.Y + 26, 56, 56);
        Ui.FillRoundGradient(g, tile, 14, Brand.Alpha(acc1, 0.22f), Brand.Alpha(acc2, 0.16f), 45f);
        Ui.StrokeRound(g, tile, 14, Brand.Alpha(acc1, 0.42f), 1f);
        Brand.DrawGlyph(g, "mods", new RectangleF(tile.X + 14, tile.Y + 14, 28, 28), acc1, 1.5f);

        var tx = tile.Right + 16;
        Typo.Tracked(g, "MOD WORKSHOP", tx, hero.Y + 15, 9.2f, acc1, 1.5f);
        var titleFont = Typo.Font(25f, FontStyle.Bold, Typo.Display);
        Typo.Draw(g, "Mods", tx, hero.Y + 29, titleFont, Brand.Text);
        var titleW = Typo.Measure(g, "Mods", titleFont).Width;

        // buttons on the right
        var addFileR = new RectangleF(hero.Right - 20 - 160, hero.Y + 35, 160, 38);
        var addFolderR = new RectangleF(addFileR.X - 10 - 132, hero.Y + 35, 132, 38);
        var refreshR = new RectangleF(addFolderR.X - 10 - 104, hero.Y + 36, 104, 36);
        Button(g, "mods:add-file", addFileR, "Add mod file", "primary", "folder", true, () => _app.ModsAddFiles(), 11.5f);
        Button(g, "mods:add-folder", addFolderR, "Add folder", "outline", "mods", true, () => _app.ModsAddFolder(), 11.5f);
        Button(g, "mods:refresh", refreshR, "Refresh", "outline", "refresh", true, () => { _app.Mods.Reload(); Refresh(); }, 11f);

        var subX = tx + titleW + 16;
        var subW = refreshR.X - subX - 16;
        if (subW > 90)
            Typo.Draw(g, Fit(g, "Drop a mod, check what it contains, then put it in.", 11f, subW), subX, hero.Y + 41, Typo.Font(11f), Brand.Text3);

        var px = tx;
        var py = hero.Y + 72;
        void Pill(string text, Color color, bool dot = false)
        {
            var w = Ui.PillWidth(g, text, 8.8f, 8f, dot) + 8f;
            if (px + w > refreshR.X)
                return;
            Ui.Pill(g, px, py, text, color, Brand.Alpha(color, 0.12f), 8.8f, 8f, 20f, dot);
            px += w;
        }
        Pill($"{installed} INSTALLED", installed > 0 ? acc1 : Brand.Text3);
        Pill($"{active} ACTIVE", active > 0 ? Brand.Green : Brand.Text3);
        Pill($"{shared} SHARED", shared > 0 ? acc2 : Brand.Text3);
        Pill(sharedFiles > 0 ? $"{sharedFiles} SHARED FILE{(sharedFiles == 1 ? "" : "S")} · CONFLICT" : "0 SHARED FILES", sharedFiles > 0 ? Brand.Amber : Brand.Text3);
        if (_modWorking)
            Pill("READING", Brand.Amber, dot: true);
        else if (_dropHover)
            Pill("RELEASE TO ADD", acc1, dot: true);
        else if (_modPending.Count > 0)
            Pill($"{_modPending.Count} PENDING", Brand.Amber, dot: true);
    }

    private void DrawReadingState(Graphics g, RectangleF zone)
    {
        Ui.FillRound(g, zone, 12, Brand.Alpha(Brand.Void, 0.55f));
        Ui.StrokeRound(g, zone, 12, Brand.LineSoft, 1f);
        var tile = new RectangleF(zone.X + 14, zone.Y + 16, 36, 36);
        Ui.FillRound(g, tile, 10, Brand.Alpha(Brand.Amber, 0.14f));
        Brand.DrawGlyph(g, "refresh", new RectangleF(tile.X + 8, tile.Y + 8, 20, 20), Brand.Amber, 1.5f);
        Typo.Draw(g, "Reading the mod...", zone.X + 62, zone.Y + 15, Typo.Font(12.5f, FontStyle.Bold), Brand.Text);
        Typo.Draw(g, Fit(g, "Checking what is inside before anything is copied. Large archives take a few seconds.", 10.2f, zone.Width - 78), zone.X + 62, zone.Y + 36, Typo.Font(10.2f), Brand.Text3);
    }

    private void DrawDropZone(Graphics g, RectangleF zone)
    {
        var hover = _dropHover;
        var zacc = _app.Settings.SeasonalFx ? Brand.SeasonAccent(_season) : Brand.Cyan;
        Ui.FillRound(g, zone, 12, Brand.Alpha(Brand.Void, 0.55f));
        if (hover)
            Ui.FillRound(g, zone, 12, Brand.Alpha(zacc, 0.06f));
        using (var pen = new Pen(Brand.Alpha(zacc, hover ? 0.85f : 0.34f), 1.2f) { DashStyle = DashStyle.Dash, DashPattern = [5f, 4f] })
        using (var path = Ui.Round(zone, 12))
            g.DrawPath(pen, path);
        var tile = new RectangleF(zone.X + 14, zone.Y + 16, 36, 36);
        Ui.FillRound(g, tile, 10, Brand.Alpha(zacc, hover ? 0.22f : 0.1f));
        Brand.DrawGlyph(g, "mods", new RectangleF(tile.X + 8, tile.Y + 8, 20, 20), zacc, 1.5f);
        Typo.Draw(g, hover ? "Release to add this mod" : "Drop a mod here", zone.X + 62, zone.Y + 14, Typo.Font(12f, FontStyle.Bold), Brand.Text);
        var hintX = zone.X + 62;
        var line = Fit(g, "or use Add mod file / Add folder - archive, folder, or loose library", 10.2f, zone.Width - 76);
        Typo.Draw(g, line, hintX, zone.Y + 36, Typo.Font(10.2f), Brand.Text3);
    }

    private void DrawPendingMod(Graphics g, RectangleF ai, float y, PreparedMod prepared)
    {
        var idx = _modPending.Count > 1 ? $"  ·  {_modPending.Count} waiting" : string.Empty;
        if (prepared.Error is not null)
        {
            var tile = new RectangleF(ai.X, y + 1, 26, 26);
            Ui.FillRound(g, tile, 8, Brand.Alpha(Brand.Amber, 0.14f));
            Brand.DrawGlyph(g, "close", new RectangleF(tile.X + 6, tile.Y + 6, 14, 14), Brand.Amber, 1.8f);
            Typo.Draw(g, Fit(g, prepared.Name, 13f, ai.Width - 46, FontStyle.Bold), ai.X + 36, y + 4, Typo.Font(13f, FontStyle.Bold), Brand.Text);
            Paragraph(g, prepared.Error, ai.X, y + 34, ai.Width - 8, 11f, Brand.Amber, 3, 3f);
            Button(g, "mods:pending-dismiss", new RectangleF(ai.X, ai.Bottom - 34, 110, 34), "Dismiss", "outline", null, true, () => { AdvancePending(); Refresh(); }, 11.5f);
            return;
        }
        var look = prepared.Look;
        if (look is null)
        {
            Typo.Draw(g, Fit(g, prepared.Name, 13f, ai.Width - 18, FontStyle.Bold), ai.X + 2, y + 4, Typo.Font(13f, FontStyle.Bold), Brand.Text);
            Typo.Draw(g, "Checking what is inside...", ai.X + 2, y + 30, Typo.Font(11f), Brand.Text3);
            return;
        }

        var badge = "READY TO ADD";
        Ui.Pill(g, ai.X, y, badge, Brand.Cyan, Brand.Alpha(Brand.Cyan, 0.12f), 8.6f, 8f, 18f, dot: true);
        var nameX = ai.X + Ui.PillWidth(g, badge, 8.6f, 8f, true) + 10;
        Typo.Draw(g, Fit(g, look.Name + idx, 13.5f, ai.Right - nameX, FontStyle.Bold), nameX, y + 1, Typo.Font(13.5f, FontStyle.Bold), Brand.Text);
        y += 26;

        if (look.Bases.Count > 0)
        {
            Typo.Draw(g, "Several folders could be the mod. Pick the one that is:", ai.X + 2, y, Typo.Font(11f), Brand.Text2);
            y += 22;
            var bx = ai.X + 2;
            foreach (var b in look.Bases.Take(3))
            {
                var label = b.Length == 0 ? "(files at the root)" : b;
                var bw = Math.Min(ai.Width - 4, Math.Max(90f, Typo.Width(g, label, 11f) + 26f));
                if (bx + bw > ai.Right - 2)
                    break;
                var captured = b;
                Button(g, "mods:base:" + b, new RectangleF(bx, y, bw, 30), Fit(g, label, 11f, bw - 20), "card", null, true, () =>
                {
                    if (!_app.Mods.ChooseBase(prepared, captured))
                        _app.Notify(prepared.Error ?? "That folder cannot be used.", 4);
                    Refresh();
                }, 11f);
                bx += bw + 8;
            }
            Button(g, "mods:pending-cancel", new RectangleF(ai.X, ai.Bottom - 34, 110, 34), "Cancel", "ghost", null, true, CancelPending, 11.5f);
            return;
        }

        var info = $"{look.Files.Count} file{(look.Files.Count == 1 ? "" : "s")} to copy into {_app.Paths.ModsDir}";
        Typo.Draw(g, Fit(g, info, 10.5f, ai.Width - 8), ai.X + 2, y, Typo.Font(10.5f), Brand.Text3);
        y += 19;
        void Detail(string text, Color color)
        {
            using (var dot = new SolidBrush(color))
                g.FillEllipse(dot, ai.X + 4, y + 5, 6, 6);
            Typo.Draw(g, Fit(g, text, 10.5f, ai.Width - 20), ai.X + 16, y, Typo.Font(10.5f), color);
            y += 17;
        }
        if (look.Replaces.Count > 0)
        {
            var names = string.Join(", ", look.Replaces.Take(3).Select(r => r.Of.Length > 0 ? $"{r.File} ({r.Of})" : r.File));
            var more = look.Replaces.Count > 3 ? $" +{look.Replaces.Count - 3} more" : string.Empty;
            Detail($"Replaces {look.Replaces.Count}: {names}{more}", Brand.Amber);
        }
        if (look.Kept.Count > 0)
            Detail($"Keeps your settings; writes {string.Join(", ", look.Kept.Take(2))}.new", Brand.Lavender);
        if (look.Skipped.Count > 0)
            Detail($"Skips {look.Skipped.Count}: {string.Join(", ", look.Skipped.Take(3).Select(s => s.File))}" + (look.Skipped.Count > 3 ? " ..." : string.Empty), Brand.Text3);
        if (look.Loader)
            Detail("Brings xinput1_4.dll - a loader of its own.", Brand.Amber);

        var replacing = look.Replaces.Count > 0;
        var by = ai.Bottom - 36;
        Button(g, "mods:put", new RectangleF(ai.X, by, replacing ? 168 : 132, 34), replacing ? "Replace & put in" : "Put mod in",
            replacing ? "danger" : "primary", replacing ? null : "check", true, () => PutPendingIn(prepared, replacing), 12f);
        Button(g, "mods:pending-cancel", new RectangleF(ai.X + (replacing ? 176 : 140), by, 96, 34), "Cancel", "ghost", null, true, CancelPending, 12f);
    }

    private void DrawModsList(Graphics g, RectangleF li, ModConflictReport conflicts)
    {
        var mods = _app.Mods;
        var conflicted = new HashSet<string>(conflicts.Files.SelectMany(f => f.ModIds), StringComparer.OrdinalIgnoreCase);
        var ownEntries = SafeTopEntries(mods.ModsDir);
        var ownedTop = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rec in mods.Records)
            foreach (var f in rec.Files)
                ownedTop.Add(f.Split('/')[0]);
        var untracked = ownEntries.Where(e => !ownedTop.Contains(Path.GetFileName(e))).OrderBy(e => Path.GetFileName(e), StringComparer.OrdinalIgnoreCase).ToList();
        var shared = SafeTopEntries(_app.Paths.SuspectModsDir).OrderBy(e => Path.GetFileName(e), StringComparer.OrdinalIgnoreCase).ToList();
        var total = mods.Records.Count + untracked.Count + shared.Count;
        CardHeader(g, li, "Installed mods", total == 0 ? "EMPTY" : $"{total} ITEM{(total == 1 ? "" : "S")}", total == 0 ? Brand.Text3 : Brand.Cyan);
        var ly = li.Y + 32;
        const float rh = 54f;
        var footH = 34f;
        var maxRows = Math.Max(1, (int)((li.Bottom - footH - ly) / rh));
        var drawn = 0;

        if (total == 0)
        {
            var tile = new RectangleF(li.X, ly + 6, 46, 46);
            Ui.FillRound(g, tile, 12, Brand.Alpha(Brand.Cyan, 0.08f));
            Ui.StrokeRound(g, tile, 12, Brand.Alpha(Brand.Cyan, 0.3f), 1f);
            Brand.DrawGlyph(g, "mods", new RectangleF(tile.X + 11, tile.Y + 11, 24, 24), Brand.Cyan, 1.5f);
            Typo.Draw(g, "No mods installed yet.", tile.Right + 14, ly + 8, Typo.Font(13f, FontStyle.Bold), Brand.Text);
            Paragraph(g, "Drop a .zip, folder, or .dll/.asi anywhere on the launcher, or use Add mod file / Add folder in the header. You will see what the mod contains before anything is copied.", tile.Right + 14, ly + 30, li.Width - 74, 10.8f, Brand.Text3, 3, 3f);
            return;
        }

        foreach (var rec in mods.Records)
        {
            if (drawn >= maxRows)
                break;
            var active = mods.IsActive(rec);
            var id = rec.Id;
            var conflict = conflicted.Contains(rec.Id);
            var conflictPath = conflict
                ? conflicts.Files.FirstOrDefault(f => f.ModIds.Contains(rec.Id, StringComparer.OrdinalIgnoreCase))?.RelativePath
                : null;
            var meta = ModRecordMeta(mods, rec, active) + (conflictPath is not null ? $"  ·  conflict: {conflictPath}" : string.Empty);
            DrawModRow(g, li, ly, rec.Name, meta, "mods", active ? Brand.Cyan : Brand.Text3, active, active, row =>
            {
                Toggle(g, row.Right - 130, row.Y + (row.Height - 24) / 2f, active, "mod:toggle:" + id, () =>
                {
                    var err = _app.Mods.SetMod(id, !active);
                    if (err is not null)
                        _app.Notify(err, 5);
                    Refresh();
                });
                Button(g, "mod:remove:" + id, new RectangleF(row.Right - 80, row.Y + (row.Height - 28) / 2f, 80, 28), "Remove", "ghost", "trash", true, () =>
                {
                    if (!_app.ConfirmModRemove(rec.Name, "Its files move to the store's backups folder."))
                        return;
                    var (backup, err) = _app.Mods.RemoveMod(id);
                    if (err is not null)
                        _app.Notify(err, 5);
                    else
                        _app.Notify(backup.Length > 0 ? $"Removed {rec.Name} - files moved to {backup}" : $"Removed {rec.Name}.", 4.5);
                    Refresh();
                }, 10.5f);
            }, pill: conflict ? "CONFLICT" : null);
            ly += rh;
            drawn++;
        }

        foreach (var path in untracked)
        {
            if (drawn >= maxRows)
                break;
            var name = Path.GetFileName(path);
            var isDir = Directory.Exists(path);
            if (!isDir && ModsManager.IsLibraryEntry(name))
            {
                var active = !name.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase);
                var entryName = name;
                var meta = $"{(active ? "On" : "Off")}  ·  mods\\{name}  ·  {Ui.FormatBytes(SafeFileLength(path))}";
                DrawModRow(g, li, ly, name, meta, "library", active ? Brand.Cyan : Brand.Text3, active, active, row =>
                {
                    Toggle(g, row.Right - 130, row.Y + (row.Height - 24) / 2f, active, "mod:toggle:file:" + entryName, () =>
                    {
                        var err = _app.Mods.ToggleLibraryEntry(entryName);
                        if (err is not null)
                            _app.Notify(err, 5);
                        Refresh();
                    });
                    Button(g, "mod:remove:file:" + entryName, new RectangleF(row.Right - 80, row.Y + (row.Height - 28) / 2f, 80, 28), "Remove", "ghost", "trash", true, () =>
                    {
                        if (!_app.ConfirmModRemove(entryName, "It moves to the store's backups folder."))
                            return;
                        var (backup, err) = _app.Mods.RemoveEntry(entryName);
                        if (err is not null)
                            _app.Notify(err, 5);
                        else
                            _app.Notify($"Removed {entryName} - moved to {backup}", 4.5);
                        Refresh();
                    }, 10.5f);
                });
            }
            else
            {
                var entryName = name;
                var meta = isDir
                    ? $"Loose folder - not tracked  ·  mods\\{name}"
                    : $"Loose file - not tracked  ·  mods\\{name}  ·  {Ui.FormatBytes(SafeFileLength(path))}";
                DrawModRow(g, li, ly, name, meta, isDir ? "folder" : "library", Brand.Text2, false, false, row =>
                {
                    Button(g, "mod:remove:file:" + entryName, new RectangleF(row.Right - 80, row.Y + (row.Height - 28) / 2f, 80, 28), "Remove", "ghost", "trash", true, () =>
                    {
                        if (!_app.ConfirmModRemove(entryName, "It moves to the store's backups folder."))
                            return;
                        var (backup, err) = _app.Mods.RemoveEntry(entryName);
                        if (err is not null)
                            _app.Notify(err, 5);
                        else
                            _app.Notify($"Removed {entryName} - moved to {backup}", 4.5);
                        Refresh();
                    }, 10.5f);
                });
            }
            ly += rh;
            drawn++;
        }

        foreach (var path in shared)
        {
            if (drawn >= maxRows)
                break;
            var name = Path.GetFileName(path);
            var isDir = Directory.Exists(path);
            var meta = isDir
                ? $"Shared folder - read-only here  ·  {name}"
                : $"Shared folder - read-only here  ·  {Ui.FormatBytes(SafeFileLength(path))}";
            DrawModRow(g, li, ly, name, meta, isDir ? "folder" : "library", Brand.Lavender, false, false, row =>
            {
                var pw = Ui.PillWidth(g, "Shared", 8.8f, 8f);
                Ui.Pill(g, row.Right - 12 - pw, row.Y + (row.Height - 20) / 2f, "Shared", Brand.Lavender, Brand.Alpha(Brand.Lavender, 0.12f), 8.8f, 8f, 20f);
            }, 112f);
            ly += rh;
            drawn++;
        }

        var foot = total > drawn ? $"+{total - drawn} more not shown - enlarge the window to see the rest" : "Switching off renames libraries to .disabled; remove moves files to backups";
        Typo.Draw(g, Fit(g, foot, 10f, li.Width - 8), li.X + 2, li.Bottom - 22, Typo.Font(10f), Brand.Text3);
    }

    private void DrawModRow(Graphics g, RectangleF li, float ly, string name, string meta, string icon, Color iconColor, bool active, bool accent, Action<RectangleF> controls, float reserveRight = 150f, string? pill = null)
    {
        if (pill is not null)
            reserveRight = Math.Max(reserveRight, 224f);
        var rr = new RectangleF(li.X, ly, li.Width, 48);
        Ui.FillRound(g, rr, 10, Brand.Alpha(Brand.Overlay, accent ? 0.5f : 0.32f));
        Ui.StrokeRound(g, rr, 10, active ? Brand.Alpha(Brand.Cyan, 0.22f) : Brand.LineSoft, 1f);
        if (accent)
            Ui.FillRoundGradient(g, new RectangleF(rr.X, rr.Y + 11, 3, 26), 1.5f, Brand.Cyan, Brand.Azure, 90f);
        var it = new RectangleF(rr.X + 10, rr.Y + 9, 30, 30);
        Ui.FillRound(g, it, 8, Brand.Alpha(iconColor, active ? 0.16f : 0.08f));
        Ui.StrokeRound(g, it, 8, Brand.Alpha(iconColor, 0.32f), 1f);
        Brand.DrawGlyph(g, icon, new RectangleF(it.X + 7, it.Y + 7, 16, 16), iconColor, 1.5f);
        var textX = it.Right + 10;
        var textW = Math.Max(20f, rr.Right - textX - reserveRight);
        Typo.Draw(g, Fit(g, name, 12.5f, textW, FontStyle.Bold), textX, rr.Y + 6, Typo.Font(12.5f, FontStyle.Bold), Brand.Text, StringAlignment.Near, textW);
        Typo.Draw(g, Fit(g, meta, 10f, textW), textX, rr.Y + 25, Typo.Font(10f), active ? Brand.Text2 : Brand.Text3, StringAlignment.Near, textW);
        if (pill is not null)
            Ui.Pill(g, rr.Right - reserveRight + 2, rr.Y + (rr.Height - 20) / 2f, pill, Brand.Amber, Brand.Alpha(Brand.Amber, 0.14f), 8.4f, 7f, 20f);
        controls(rr);
    }

    private static string ModRecordMeta(ModsManager mods, ModRecord rec, bool active)
    {
        long bytes = 0;
        foreach (var f in rec.Files)
        {
            var activePath = Path.Combine(mods.ModsDir, f.Replace('/', Path.DirectorySeparatorChar));
            var len = SafeFileLength(activePath);
            if (len == 0)
                len = SafeFileLength(activePath + ".disabled");
            bytes += len;
        }
        var parts = new List<string> { active ? "On" : "Off" };
        if (rec.Files.Count > 1)
            parts.Add($"{rec.Files.Count} files");
        if (rec.Files.Count > 0)
            parts.Add("mods\\" + rec.Files[0].Replace('/', '\\'));
        if (bytes > 0)
            parts.Add(Ui.FormatBytes(bytes));
        if (DateTime.TryParse(rec.AddedUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var added))
            parts.Add("added " + added.ToLocalTime().ToString("MMM d", CultureInfo.InvariantCulture));
        return string.Join("  ·  ", parts);
    }

    private static long SafeFileLength(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? info.Length : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return 0;
        }
    }

    private static List<string> SafeTopEntries(string dir)
    {
        var list = new List<string>();
        try
        {
            if (!Directory.Exists(dir))
                return list;
            foreach (var info in new DirectoryInfo(dir).EnumerateFileSystemInfos())
                list.Add(info.FullName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return list;
    }
}
