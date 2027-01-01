namespace Suspicion.Launcher;

// Mods, Library, Diagnostics, News and Settings pages.
internal sealed partial class ShellView
{
    // =====================================================================================
    // MODS
    // =====================================================================================
    private void DrawMods(Graphics g, RectangleF c)
    {
        DrawModsPage(g, c);
    }

    // =====================================================================================
    // LIBRARY
    // =====================================================================================
    private void DrawLibrary(Graphics g, RectangleF c)
    {
        var gap = 18f;
        var leftW = (c.Width - gap) * 0.46f;
        var rightW = c.Width - gap - leftW;
        var rx = c.X + leftW + gap;

        // ---------- left: profiles ----------
        var presets = PresetCatalog.All;
        var cardH = 122f;
        var totalNeeded = presets.Count * (cardH + 12) + 44;
        var profCard = new RectangleF(c.X, c.Y, leftW, Math.Min(c.Height, totalNeeded + 12));
        Ui.Card(g, profCard, 14);
        var pi = RectangleF.Inflate(profCard, -22, -18);
        CardHeader(g, pi, "Profiles", _app.CustomActive ? "CUSTOM ACTIVE" : _app.CurrentPreset.Id.ToUpperInvariant(), _app.CustomActive ? Brand.Amber : Brand.Cyan);
        var y = pi.Y + 30;
        foreach (var preset in presets)
        {
            var selected = string.Equals(_app.Settings.Preset, preset.Id, StringComparison.OrdinalIgnoreCase);
            var r = new RectangleF(pi.X, y, pi.Width, cardH);
            var id = "lib:preset:" + preset.Id;
            var glow = Glow(id);
            Ui.FillRound(g, r, 12, selected ? Brand.Overlay : Brand.Mix(Brand.Base, Brand.Hover, glow * 0.7f));
            Ui.StrokeRound(g, r, 12, selected ? Brand.Alpha(Brand.Cyan, 0.6f) : Brand.Mix(Brand.Line, Brand.Alpha(Brand.Cyan, 0.4f), glow), 1f);
            var shortName = preset.Name.Split(" - ")[0];
            Typo.Draw(g, shortName, r.X + 16, r.Y + 12, Typo.Font(14.5f, FontStyle.Bold), Brand.Text);
            var tag = preset.Id == PresetCatalog.UncappedId ? "DIAGNOSTIC" : "TARGET";
            var tagColor = preset.Id == PresetCatalog.UncappedId ? Brand.Amber : Brand.Cyan;
            var tw = Ui.PillWidth(g, tag, 8.6f, 7f);
            Ui.Pill(g, r.Right - 16 - tw, r.Y + 13, tag, tagColor, Brand.Alpha(tagColor, 0.12f), 8.6f, 7f, 18f);
            Paragraph(g, preset.Summary, r.X + 16, r.Y + 38, r.Width - 32, 10.5f, Brand.Text3, 4, 2.5f);
            if (selected)
            {
                Brand.DrawGlyph(g, "check", new RectangleF(r.X + 16, r.Bottom - 26, 14, 14), Brand.Cyan, 1.6f);
                Typo.Draw(g, _app.CustomActive ? "Base preset for the active custom profile" : "Active profile", r.X + 36, r.Bottom - 27, Typo.Font(10.5f, FontStyle.Bold), Brand.Cyan);
            }
            else
            {
                Typo.Draw(g, "Click to activate", r.X + 16, r.Bottom - 27, Typo.Font(10.5f), Brand.Text3);
            }
            Hit(id, r, () => _app.SetPreset(preset.Id));
            y += cardH + 12;
        }

        // ---------- right: files ----------
        var filesCard = new RectangleF(rx, c.Y, rightW, 372);
        Ui.Card(g, filesCard, 14);
        var fi = RectangleF.Inflate(filesCard, -22, -18);
        CardHeader(g, fi, "Configuration & folders");
        var files = new (string Label, string Path, string Glyph)[]
        {
            ("Active config (suspect.toml)", _app.Paths.ConfigFile, "edit"),
            ("Custom profile (custom.toml)", _app.Paths.CustomConfigFile, "edit"),
            ("Launcher preferences", _app.Paths.SettingsFile, "settings"),
            ("Shader cache", _app.Paths.CacheDir, "chip"),
            ("Engine logs", _app.Paths.LogsDir, "news"),
            ("Screenshots", _app.Paths.ScreenshotsDir, "graphics"),
            ("Bug reports", _app.Paths.ReportsDir, "shield"),
            ("Mods", _app.Paths.ModsDir, "mods"),
        };
        var fy = fi.Y + 32;
        const float fh = 38f;
        foreach (var (label, path, glyph) in files)
        {
            var exists = File.Exists(path) || Directory.Exists(path);
            Brand.DrawGlyph(g, glyph, new RectangleF(fi.X + 4, fy + 8, 17, 17), exists ? Brand.Cyan : Brand.Muted, 1.5f);
            Typo.Draw(g, label, fi.X + 30, fy + 1, Typo.Font(11.5f), Brand.Text);
            Typo.Draw(g, Fit(g, path, 9.8f, fi.Width - 132, FontStyle.Regular, Typo.Mono), fi.X + 30, fy + 17, Typo.Font(9.8f, FontStyle.Regular, Typo.Mono), Brand.Text3);
            var isFile = Path.HasExtension(path) && !label.Contains("folders", StringComparison.OrdinalIgnoreCase) && label is not ("Shader cache" or "Engine logs" or "Screenshots" or "Bug reports" or "Mods");
            var btnId = "lib:open:" + label;
            Button(g, btnId, new RectangleF(fi.Right - 92, fy + 4, 92, 28), "Open", "outline", isFile ? "external" : "folder", true,
                () => _app.OpenFolder(isFile ? Path.GetDirectoryName(path)! : path), 10.5f);
            fy += fh;
        }

        // ---------- right: store summary ----------
        var storeCard = new RectangleF(rx, filesCard.Bottom + gap, rightW, Math.Max(170, c.Bottom - filesCard.Bottom - gap));
        Ui.Card(g, storeCard, 14);
        var si = RectangleF.Inflate(storeCard, -22, -18);
        CardHeader(g, si, "Store", _app.Paths.Root, Brand.Text3);
        var sy = si.Y + 32;
        var cols = 4;
        var colW = si.Width / cols;
        var (logCount, cacheEntries, shotCount, reportCount) = StoreCounts();
        var items = new (string Label, string Value)[]
        {
            ("LOG FILES", logCount.ToString()),
            ("CACHE ENTRIES", cacheEntries.ToString()),
            ("SCREENSHOTS", shotCount.ToString()),
            ("REPORTS", reportCount.ToString()),
        };
        for (var i = 0; i < cols; i++)
            Stat(g, new RectangleF(si.X + i * colW, sy, colW - 8, 46), items[i].Label, items[i].Value, Brand.Text, 20f);
        sy += 58;
        Ui.Divider(g, si.X, sy, si.Width, Brand.LineSoft);
        sy += 14;
        var lastRun = _app.Settings.LastRunUtc is { } stamp
            ? DateTime.Parse(stamp, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind).ToLocalTime().ToString("yyyy-MM-dd HH:mm")
            : "never";
        Typo.Draw(g, "Last launch", si.X, sy, Typo.Font(11f), Brand.Text3);
        Typo.Draw(g, lastRun, si.Right, sy, Typo.Font(11f, FontStyle.Bold), Brand.Text, StringAlignment.Far, 220);
        sy += 22;
        var lastCode = _app.Settings.LastExitCode;
        var lastResult = lastCode is { } code
            ? $"exit {code}" + (_app.Settings.LastAvgFps is { } a ? $" · avg {a:0.0} fps" : string.Empty)
            : "no session recorded";
        Typo.Draw(g, "Last result", si.X, sy, Typo.Font(11f), Brand.Text3);
        Typo.Draw(g, lastResult, si.Right, sy, Typo.Font(11f, FontStyle.Bold), lastCode == 0 ? Brand.Green : Brand.Text, StringAlignment.Far, 260);
        sy += 28;
        var bw = (si.Width - 10) / 2f;
        Button(g, "lib:store", new RectangleF(si.X, si.Bottom - 38, bw, 38), "Open store folder", "outline", "folder", true, () => _app.OpenFolder(_app.Paths.Root), 11.5f);
        Button(g, "lib:refresh", new RectangleF(si.X + bw + 10, si.Bottom - 38, bw, 38), "Refresh counters", "ghost", "refresh", true, () => Refresh(), 11.5f);
    }

    private (int Logs, int Cache, int Screenshots, int Reports) StoreCounts()
    {
        static int CountTop(string dir)
        {
            try
            {
                return Directory.Exists(dir) ? Directory.EnumerateFileSystemEntries(dir).Take(100_000).Count() : 0;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return 0;
            }
        }
        var logs = 0;
        try
        {
            if (Directory.Exists(_app.Paths.LogsDir))
                logs = Directory.EnumerateFiles(_app.Paths.LogsDir, "*.log").Count(f => !f.EndsWith(".stdout.log", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return (logs, CountTop(_app.Paths.CacheDir), CountTop(_app.Paths.ScreenshotsDir), CountTop(_app.Paths.ReportsDir));
    }

    // =====================================================================================
    // DIAGNOSTICS
    // =====================================================================================
    private void DrawDiagnostics(Graphics g, RectangleF c)
    {
        var gap = 18f;
        var leftW = (c.Width - gap) * 0.52f;
        var rightW = c.Width - gap - leftW;
        var rx = c.X + leftW + gap;

        // ---------- left: hardware ----------
        var hwCard = new RectangleF(c.X, c.Y, leftW, 320);
        Ui.Card(g, hwCard, 14);
        var hi = RectangleF.Inflate(hwCard, -22, -18);
        var hw = _app.Hardware;
        CardHeader(g, hi, "Hardware report", _app.HardwareBusy ? "PROBING" : hw is null ? "NO DATA" : "REFERENCE BUILD",
            _app.HardwareBusy ? Brand.Amber : hw is null ? Brand.Text3 : Brand.Cyan);
        var y = hi.Y + 30;
        if (hw is null)
        {
            Typo.Draw(g, _app.HardwareBusy ? "Probing GPU, CPU and memory..." : "No hardware report yet - press Refresh.", hi.X, y, Typo.Font(12.5f), Brand.Text3);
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
            Typo.Draw(g, "Main reference build", hi.X, y + 4, Typo.Font(10.3f, FontStyle.Bold), Brand.Cyan);
            Paragraph(g, hw.ProfileNote, hi.X, y + 21, hi.Width - 170, 10.2f, Brand.Text3, 4, 2.2f);
        }
        Button(g, "diag:hw", new RectangleF(hi.Right - 160, hi.Bottom - 36, 160, 34), _app.HardwareBusy ? "Probing..." : "Refresh hardware", "outline", "refresh", !_app.HardwareBusy, () => _app.RefreshHardware(), 10.5f);

        // ---------- left: shader heap + plan ----------
        var heapCard = new RectangleF(c.X, hwCard.Bottom + gap, leftW, 188);
        Ui.Card(g, heapCard, 14);
        var ki = RectangleF.Inflate(heapCard, -22, -18);
        var heapColor = _app.HeapState switch { ShaderHeap.State.Set => Brand.Green, ShaderHeap.State.NotSet => Brand.Amber, _ => Brand.Text3 };
        CardHeader(g, ki, "NVIDIA shader heap profile", _app.HeapBusy ? "WORKING" : _app.HeapState switch { ShaderHeap.State.Set => "SET", ShaderHeap.State.NotSet => "NOT SET", _ => "UNKNOWN" }, heapColor);
        Paragraph(g, _app.HeapMessage, ki.X, ki.Y + 30, ki.Width, 11.2f, Brand.Text2, 2, 2.5f);
        Paragraph(g, "The driver grants the 2048 MiB shader heap only when a profile matching SuspicionVI.exe exists. Applying asks for UAC once and writes just that profile.",
            ki.X, ki.Y + 66, ki.Width, 10.2f, Brand.Text3, 2, 2.2f);
        var kbw = (ki.Width - 10) / 2f;
        Button(g, "diag:heap-apply", new RectangleF(ki.X, ki.Bottom - 36, kbw, 36), _app.HeapBusy ? "Working..." : "Apply heap profile", "outline", "shield", !_app.HeapBusy, () => _ = _app.ApplyHeapAsync(), 11.5f);
        Button(g, "diag:heap-check", new RectangleF(ki.X + kbw + 10, ki.Bottom - 36, kbw, 36), "Check again", "ghost", "refresh", !_app.HeapBusy, () => _ = _app.CheckHeapAsync(), 11.5f);

        var planY = heapCard.Bottom + gap;
        var planCard = new RectangleF(c.X, planY, leftW, Math.Max(80, c.Bottom - planY));
        Ui.Card(g, planCard, 14);
        var pi = RectangleF.Inflate(planCard, -22, -18);
        CardHeader(g, pi, "Launch plan", null);
        Button(g, "diag:plan-copy", new RectangleF(pi.Right - 150, pi.Y - 8, 150, 26), "Copy full plan", "ghost", "copy", true, () => _app.CopyPlan(), 10.2f);
        var split = _app.BuildPlanPreview().Split(Environment.NewLine);
        // Drop the plan's own title line (the card header already says it) unless the preview is a single error line.
        var preview = split.Length > 1 && split[0].StartsWith("Suspicion VI launch plan", StringComparison.Ordinal) ? split[1..] : split;
        var py = pi.Y + 32;
        var lines = Math.Max(1, (int)((pi.Bottom - py) / 15.5f));
        foreach (var line in preview.Take(lines))
        {
            Typo.Draw(g, Fit(g, line.Trim(), 9.8f, pi.Width, FontStyle.Regular, Typo.Mono), pi.X, py, Typo.Font(9.8f, FontStyle.Regular, Typo.Mono),
                line.Contains("MISSING", StringComparison.OrdinalIgnoreCase) ? Brand.Rose : line.TrimStart().StartsWith("note", StringComparison.OrdinalIgnoreCase) ? Brand.Amber : Brand.Text2);
            py += 15.5f;
        }

        // ---------- right: engine log ----------
        var logCard = new RectangleF(rx, c.Y, rightW, c.Height);
        Ui.Card(g, logCard, 14);
        var li = RectangleF.Inflate(logCard, -22, -18);
        var running = _app.IsRunning;
        CardHeader(g, li, "Engine log", running ? "LIVE" : _app.LogTail.Count == 0 ? "EMPTY" : $"{_app.LogTail.Count} LINES", running ? Brand.Green : Brand.Text3);
        var digestText = _app.LogDigestText;
        var digestColor = _app.LogDigestResult is { Errors: > 0 } ? Brand.Rose
            : _app.LogDigestResult is { Warnings: > 0 } or { ShaderFailures: > 0 } ? Brand.Amber
            : _app.LogDigestResult is null ? Brand.Text3 : Brand.Text2;
        Typo.Draw(g, Fit(g, digestText, 10f, li.Width), li.X, li.Y + 30, Typo.Font(10f), digestColor);
        var logName = _app.ActiveLogPath is { } lp ? Path.GetFileName(lp) : "no active log file";
        Typo.Draw(g, Fit(g, logName, 10f, li.Width, FontStyle.Regular, Typo.Mono), li.X, li.Y + 46, Typo.Font(10f, FontStyle.Regular, Typo.Mono), Brand.Text3);

        var logTop = li.Y + 66;
        var logBottom = li.Bottom - 48;
        Ui.FillRound(g, new RectangleF(li.X, logTop, li.Width, logBottom - logTop), 10, Brand.Alpha(Brand.Void, 0.78f));
        Ui.StrokeRound(g, new RectangleF(li.X, logTop, li.Width, logBottom - logTop), 10, Brand.LineSoft, 1f);
        var tail = _app.LogTail;
        var lh = 14.5f;
        var maxLines = Math.Max(3, (int)((logBottom - logTop - 20) / lh));
        if (tail.Count == 0)
        {
            Typo.Draw(g, "No engine log loaded.", li.X + 14, logTop + 18, Typo.Font(11.5f), Brand.Text3);
            Typo.Draw(g, "Start the game or press Load latest log.", li.X + 14, logTop + 38, Typo.Font(10.5f), Brand.Muted);
        }
        else
        {
            var ty = logTop + 10;
            foreach (var line in tail.TakeLast(maxLines))
            {
                var color = line.Contains(" ERROR ", StringComparison.OrdinalIgnoreCase) || line.Contains("error:", StringComparison.OrdinalIgnoreCase) ? Brand.Rose
                    : line.Contains(" WARN ", StringComparison.OrdinalIgnoreCase) ? Brand.Amber
                    : Brand.Text2;
                Typo.Draw(g, Fit(g, line.Trim(), 9.6f, li.Width - 26, FontStyle.Regular, Typo.Mono), li.X + 14, ty, Typo.Font(9.6f, FontStyle.Regular, Typo.Mono), color);
                ty += lh;
            }
        }
        var bw = (li.Width - 10) / 2f;
        Button(g, "diag:log-load", new RectangleF(li.X, li.Bottom - 38, bw, 38), "Load latest log", "outline", "refresh", true, () => _app.RefreshLogManual(), 11.5f);
        Button(g, "diag:log-open", new RectangleF(li.X + bw + 10, li.Bottom - 38, bw, 38), "Open logs folder", "ghost", "folder", true, () => _app.OpenFolder(_app.Paths.LogsDir), 11.5f);
    }

    // =====================================================================================
    // NEWS
    // =====================================================================================
    private void DrawNews(Graphics g, RectangleF c)
    {
        var gap = 18f;
        var leftW = (c.Width - gap) * 0.56f;
        var rightW = c.Width - gap - leftW;
        var rx = c.X + leftW + gap;

        var releases = new (string Tag, string Title, string Date, Color Accent, string Body)[]
        {
            ($"LAUNCHER {Brand.Version}", $"Suspicion VI {Brand.Version} - one-download release", "This release", Brand.Cyan,
                "Midnight-glass launcher on one canvas: 21 pages behind seven sidebar groups covering launch, graphics, display, NVIDIA, performance, boost, benchmark, mods, saves, achievements, storage, versions, diagnostics, this PC, news, community, settings, controls, overlay, options and presets. Fresh stores default to Native; Play Options switches Native / Classic with Fidelity 30 on both engines, Prepare Shaders warms the Classic pipeline cache, and the release zip bundles the Native runtime and NVIDIA / AMD / Intel vendor DLLs."),
            ($"ENGINE {Brand.Version}", "Native + Classic - Suspicion VI", "This release", Brand.Lavender,
                "Own SuspicionNative host with cache seed, log tee and live frames, plus the rebranded engine fork: S mark on the executables and in-game window, midnight-glass palette across the in-game UI and overlay, window title, Discord presence, credits and ten locales now read Suspicion VI. Fidelity 30 holds the 30 fps cap with DLSS Quality + Ray Reconstruction."),
            ("FIDELITY 30", "Grey-hair fix and 30 fps stability", "Verified baseline", Brand.Green,
                "Hair colour tables are read at the copy the title records, so hair keeps its colour at the 30 fps cap. Frame generation is off and every frame is rendered for real. The 300 s baseline run held the 30 fps cap with DLSS Quality reconstructing 1920x1080 from 1280x720 and Ray Reconstruction on."),
        };
        var y = c.Y;
        foreach (var rel in releases)
        {
            var card = new RectangleF(c.X, y, leftW, 196);
            Ui.Card(g, card, 14);
            var inner = RectangleF.Inflate(card, -22, -16);
            var pw = Ui.PillWidth(g, rel.Tag, 8.8f, 8f);
            Ui.Pill(g, inner.X, inner.Y, rel.Tag, rel.Accent, Brand.Alpha(rel.Accent, 0.12f), 8.8f, 8f, 20f);
            Typo.Draw(g, rel.Date, inner.Right, inner.Y + 3, Typo.Font(10f), Brand.Text3, StringAlignment.Far, 120);
            Typo.Draw(g, Fit(g, rel.Title, 16f, inner.Width, FontStyle.Bold), inner.X, inner.Y + 30, Typo.Font(16f, FontStyle.Bold), Brand.Text);
            Paragraph(g, rel.Body, inner.X, inner.Y + 58, inner.Width, 11f, Brand.Text2, 7, 3f);
            _ = pw;
            y += 196 + 14;
        }

        // ---------- right: verified numbers ----------
        var factsCard = new RectangleF(rx, c.Y, rightW, 236);
        Ui.Card(g, factsCard, 14);
        var fi = RectangleF.Inflate(factsCard, -22, -18);
        CardHeader(g, fi, "Baseline run", "FIDELITY 30", Brand.Cyan);
        var fy = fi.Y + 32;
        var (a, l1, run) = (_app.Settings.LastAvgFps, _app.Settings.LastLow1PctFps, _app.Settings.LastRunSeconds);
        var cols = 3;
        var cw = fi.Width / cols;
        Stat(g, new RectangleF(fi.X, fy, cw - 6, 44), "REAL AVG FPS", a is { } av ? av.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "--", Brand.Cyan, 20f);
        Stat(g, new RectangleF(fi.X + cw, fy, cw - 6, 44), "1% LOW", l1 is { } lv ? lv.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "--", Brand.Text, 20f);
        Stat(g, new RectangleF(fi.X + cw * 2, fy, cw - 6, 44), "LAST RUN", run is { } rs ? Ui.FormatDuration(TimeSpan.FromSeconds(rs)) : "--", Brand.Text, 20f);
        fy += 62;
        Paragraph(g, "Reference build: RTX 5060 8 GB, Core Ultra 5 225F, 16 GB RAM at 1920x1080 - other hardware runs the same profile with no frame-rate promise. Cap 30 fps, frame generation off, DLSS Quality (1280x720 render), Ray Reconstruction on, RT Crisp, hair colour tables on. The 300 s verification run on the reference build settled at the cap and finished its last minute at 29.8 fps average with no grey-hair fallback in the log.",
            fi.X, fy, fi.Width, 10.5f, Brand.Text3, 6, 3f);

        // ---------- right: scope & limits ----------
        var limCard = new RectangleF(rx, factsCard.Bottom + gap, rightW, Math.Max(180, c.Bottom - factsCard.Bottom - gap));
        Ui.Card(g, limCard, 14);
        var li = RectangleF.Inflate(limCard, -22, -18);
        CardHeader(g, li, "Known limits", "HONEST NOTES", Brand.Amber);
        var limits = new (string Title, string Body)[]
        {
            ("Game files stay untouched", "Textures and geometry shipped inside C:\\Games\\GTA6 are not patched; the overhaul lives in the engine, its overlay, shaders and presentation layer."),
            ("No account or store login", "The launcher has no remote login, payment or storefront. Profiles, cache seeding and the shader heap helper run offline; updates come straight from the GitHub release feed and are SHA-256 checked before install."),
            ("Mod browser not bundled", "Mods are loaded from the local mods folder; remote mod indexing and downloads from the reference launcher are not part of this build."),
        };
        var ly = li.Y + 32;
        foreach (var (t, b) in limits)
        {
            using (var dot = new SolidBrush(Brand.Amber))
                g.FillEllipse(dot, li.X + 2, ly + 5, 7, 7);
            Typo.Draw(g, t, li.X + 18, ly, Typo.Font(11.5f, FontStyle.Bold), Brand.Text);
            Paragraph(g, b, li.X + 18, ly + 17, li.Width - 18, 10.3f, Brand.Text3, 3, 2.5f);
            ly += 72;
        }
    }

    // =====================================================================================
    // SETTINGS
    // =====================================================================================
    private void DrawSettings(Graphics g, RectangleF c)
    {
        var gap = 18f;
        var leftW = (c.Width - gap) * 0.5f;
        var rightW = c.Width - gap - leftW;
        var rx = c.X + leftW + gap;

        // ---------- left: game folder ----------
        var dirCard = new RectangleF(c.X, c.Y, leftW, 128);
        Ui.Card(g, dirCard, 14);
        var di = RectangleF.Inflate(dirCard, -22, -18);
        CardHeader(g, di, "Game installation", File.Exists(EngineLauncher.ResolveGameExe(_app.Settings.GameDir)) ? "FOUND" : "NOT FOUND",
            File.Exists(EngineLauncher.ResolveGameExe(_app.Settings.GameDir)) ? Brand.Green : Brand.Rose);
        Typo.Draw(g, Fit(g, _app.Settings.GameDir, 12f, di.Width - 140, FontStyle.Regular, Typo.Mono), di.X, di.Y + 32, Typo.Font(12f, FontStyle.Regular, Typo.Mono), Brand.Text);
        Typo.Draw(g, Fit(g, "Exe: " + EngineLauncher.ResolveGameExe(_app.Settings.GameDir), 10f, di.Width - 140, FontStyle.Regular, Typo.Mono), di.X, di.Y + 50, Typo.Font(10f, FontStyle.Regular, Typo.Mono), Brand.Text3);
        Button(g, "settings:browse", new RectangleF(di.Right - 128, di.Y + 28, 128, 34), "Browse...", "outline", "folder", true, () => _app.BrowseGameDir(), 11f);
        Typo.Draw(g, "Read-only: the launcher never writes inside the game folder.", di.X, di.Bottom - 20, Typo.Font(10f), Brand.Text3);

        // ---------- left: identity ----------
        var idY = dirCard.Bottom + gap;
        var idCard = new RectangleF(c.X, idY, leftW, 150);
        Ui.Card(g, idCard, 14);
        var ii = RectangleF.Inflate(idCard, -22, -18);
        CardHeader(g, ii, "Identity");
        Typo.Draw(g, "Callsign", ii.X, ii.Y + 34, Typo.Font(12.5f), Brand.Text);
        Typo.Draw(g, "Shown in the status bar and session log", ii.X, ii.Y + 52, Typo.Font(10f), Brand.Text3);
        var nameRect = new RectangleF(ii.Right - 230, ii.Y + 30, 230, 36);
        _nameRect = nameRect;
        Ui.FillRound(g, nameRect, 10, Brand.Void);
        Ui.StrokeRound(g, nameRect, 10, _nameOpen ? Brand.Alpha(Brand.Cyan, 0.7f) : Brand.Line, 1f);
        if (!_nameOpen)
        {
            Typo.Draw(g, _app.Settings.Callsign, nameRect.X + 12, nameRect.Y + 9, Typo.Font(12f, FontStyle.Bold), Brand.Text);
            Brand.DrawGlyph(g, "edit", new RectangleF(nameRect.Right - 28, nameRect.Y + 10, 16, 16), Brand.Text3, 1.5f);
        }
        Hit("settings:name", nameRect, OpenNameEditor);
        Typo.Draw(g, "Slogan", ii.X, ii.Y + 90, Typo.Font(12.5f), Brand.Text);
        Typo.Draw(g, Brand.Slogan, ii.Right, ii.Y + 90, Typo.Font(12.5f, FontStyle.Italic), Brand.Alpha(Brand.Cyan, 0.9f), StringAlignment.Far, 240);

        // ---------- left: launcher behaviour ----------
        var behY = idCard.Bottom + gap;
        var behCard = new RectangleF(c.X, behY, leftW, Math.Max(190, c.Bottom - behY));
        Ui.Card(g, behCard, 14);
        var bi = RectangleF.Inflate(behCard, -22, -18);
        CardHeader(g, bi, "Launcher behaviour");
        var by = bi.Y + 28;
        const float bh = 46f;
        ToggleRow(g, new RectangleF(bi.X, by, bi.Width, bh), "Seed shader cache on first launch",
            "Copies the existing reference shader cache once into our own store; source stays read-only",
            "tg:settings.seed_cache", _app.Settings.SeedCache,
            () => { _app.Settings.SeedCache = !_app.Settings.SeedCache; _app.SaveSettings(); Refresh(); });
        by += bh;
        ToggleRow(g, new RectangleF(bi.X, by, bi.Width, bh), "Mods enabled",
            "Pass the mods folder to the engine (mirrored on the Mods page)",
            "tg:settings.mods_enabled2", _app.Settings.ModsEnabled,
            () => { _app.Settings.ModsEnabled = !_app.Settings.ModsEnabled; _app.SaveSettings(); Refresh(); });
        by += bh;
        ToggleRow(g, new RectangleF(bi.X, by, bi.Width, bh), "Discord rich presence",
            "Stored preference for the presence bridge; no network calls are made by the launcher",
            "tg:settings.discord", _app.Settings.DiscordPresence,
            () => { _app.Settings.DiscordPresence = !_app.Settings.DiscordPresence; _app.SaveSettings(); Refresh(); });
        by += bh;
        Typo.Draw(g, "Shortcuts", bi.X + 4, by + 6, Typo.Font(11.5f, FontStyle.Bold), Brand.Text2);
        Typo.Draw(g, "Ctrl+Tab next page  ·  Ctrl+Shift+Tab previous  ·  Ctrl+F5 refresh hardware  ·  double-click top bar to maximise", bi.X + 4, by + 24, Typo.Font(10.3f), Brand.Text3, StringAlignment.Near, bi.Width - 8);
        // Preferences backup: fixed absolute geometry at the reference 1360x880 shell, in the card's free band.
        Typo.Draw(g, "Preferences backup", bi.X + 4, bi.Y + 214f, Typo.Font(11.5f, FontStyle.Bold), Brand.Text2);
        Typo.Draw(g, Fit(g, "Snapshot launcher.json to config\\backups; restore re-applies it and keeps the newest 10.", 10f, bi.Width - 8), bi.X + 4, bi.Y + 232f, Typo.Font(10f), Brand.Text3);
        var bkSpace = 10f;
        var bkW = (bi.Width - bkSpace) / 2f;
        var bkSave = new RectangleF(bi.X, bi.Y + 252f, bkW, 36f);
        var bkRestore = new RectangleF(bi.X + bkW + bkSpace, bi.Y + 252f, bkW, 36f);
        Button(g, "settings:backup:save", bkSave, "Back up settings", "outline", "save", true, () => _app.BackupSettings(), 11.5f);
        Button(g, "settings:backup:restore", bkRestore, _app.RestoreArmed ? "Restore? Click again" : "Restore last backup", "outline", "restore", _app.HasSettingsBackups, () => _app.RestoreOrArmSettingsBackup(), 11.5f);
        var backupStatus = _app.SettingsBackupStatus;
        var backupStatusColor = backupStatus.StartsWith("Backup failed", StringComparison.Ordinal)
            || backupStatus.StartsWith("Restore failed", StringComparison.Ordinal)
            || backupStatus.StartsWith("No valid", StringComparison.Ordinal)
            ? Brand.Rose
            : Brand.Text3;
        Typo.Draw(g, Fit(g, backupStatus, 10f, bi.Width - 8), bi.X + 4, bi.Y + 296f, Typo.Font(10f), backupStatusColor);
        Typo.Draw(g, "Store: " + _app.Paths.Root, bi.X + 4, bi.Bottom - 22, Typo.Font(10f, FontStyle.Regular, Typo.Mono), Brand.Muted);

        // ---------- right: custom profile ----------
        var rGap = 12f;
        var profCard = new RectangleF(rx, c.Y, rightW, 172);
        Ui.Card(g, profCard, 14);
        var pi = RectangleF.Inflate(profCard, -22, -18);
        CardHeader(g, pi, "Graphics profiles", _app.CustomActive ? "CUSTOM ACTIVE" : "PRESET", _app.CustomActive ? Brand.Amber : Brand.Green);
        Typo.Draw(g, _app.CurrentPreset.Name.Split(" - ")[0], pi.X, pi.Y + 32, Typo.Font(16f, FontStyle.Bold), Brand.Text);
        Typo.Draw(g, (_app.CustomActive ? "Running custom.toml on top of " : "Running preset ") + _app.CurrentPreset.Id + ".toml", pi.X, pi.Y + 56, Typo.Font(11f), Brand.Text3);
        var flags = $"cap {FormatCap(_app.ValInt("display", "frame_rate", 30))} · frame gen {_app.Val("graphics", "fg_backend")} · {_app.Val("graphics", "upscaler").ToUpperInvariant()} {Pretty(_app.Val("graphics", "upscaler_mode"))}";
        Typo.Draw(g, Fit(g, flags, 11f, pi.Width), pi.X, pi.Y + 76, Typo.Font(11f), Brand.Text2);
        var pw = (pi.Width - 10) / 2f;
        var pby = pi.Bottom - 38;
        Button(g, "settings:toml", new RectangleF(pi.X, pby, pw, 38), "Open TOML editor", "outline", "edit", true, OpenEditor, 11.5f);
        Button(g, "settings:reset", new RectangleF(pi.X + pw + 10, pby, pw, 38), "Reset to preset", "outline", "refresh", _app.CustomActive || _app.CustomTomlText is not null, () => _app.ResetCustom(), 11.5f);

        // ---------- right: maintenance ----------
        var maintCard = new RectangleF(rx, profCard.Bottom + rGap, rightW, 180);
        Ui.Card(g, maintCard, 14);
        var mi = RectangleF.Inflate(maintCard, -22, -18);
        CardHeader(g, mi, "Maintenance");
        var my = mi.Y + 32;
        Typo.Draw(g, "Translated shader and pipeline cache", mi.X, my, Typo.Font(12f), Brand.Text);
        Typo.Draw(g, "Clear it after a driver update or if the engine reports stale pipelines.", mi.X, my + 17, Typo.Font(10f), Brand.Text3, StringAlignment.Near, mi.Width);
        my += 40;
        Typo.Draw(g, "Engine logs and frame-time captures", mi.X, my, Typo.Font(12f), Brand.Text);
        Typo.Draw(g, "Every launch writes a log and a .frames.txt beside it in the store's logs folder.", mi.X, my + 17, Typo.Font(10f), Brand.Text3, StringAlignment.Near, mi.Width);
        var mbw = (mi.Width - 10) / 2f;
        Button(g, "settings:clear-cache", new RectangleF(mi.X, mi.Bottom - 38, mbw, 38), "Clear shader cache", "outline", "trash", !_app.IsRunning, () => _app.ClearShaderCache(), 11.5f);
        Button(g, "settings:store", new RectangleF(mi.X + mbw + 10, mi.Bottom - 38, mbw, 38), "Open store folder", "ghost", "folder", true, () => _app.OpenFolder(_app.Paths.Root), 11.5f);

        // ---------- right: extras (seasonal FX + season picker + slime pet) ----------
        var extrasCard = new RectangleF(rx, maintCard.Bottom + rGap, rightW, 206);
        Ui.Card(g, extrasCard, 14);
        var xi = RectangleF.Inflate(extrasCard, -22, -16);
        var extrasAccent = _app.Settings.SeasonalFx ? Brand.SeasonAccent(_season) : Brand.Cyan;
        CardHeader(g, xi, "Extras", _app.Settings.SeasonalFx ? SeasonName.ToUpperInvariant() + " · " + SeasonFxLabel.ToUpperInvariant() : "OFF", extrasAccent);
        var xy = xi.Y + 24f;
        RowSegmented(g, new RectangleF(xi.X, xy, xi.Width, 42), "Season",
            "Auto follows the calendar; pick a season to pin the launcher backdrop and in-game menu",
            ["auto", "winter", "spring", "summer", "autumn"], LauncherSettings.NormalizeSeasonMode(_app.Settings.SeasonMode),
            "extras:season", picked =>
            {
                _app.Settings.SeasonMode = LauncherSettings.NormalizeSeasonMode(picked);
                _app.SaveSettings();
                ApplySeasonMode(_app.Settings.SeasonMode);
                ExtrasSettingsChanged();
                Refresh();
            }, true);
        xy += 44f;
        ToggleRow(g, new RectangleF(xi.X, xy, xi.Width, 38), "Seasonal effects",
            $"{SeasonFxLabel} particles + seasonal window edges; {SeasonFxLabel.ToLowerInvariant()} pops on your cursor",
            "tg:extras.seasonal", _app.Settings.SeasonalFx,
            () =>
            {
                _app.Settings.SeasonalFx = !_app.Settings.SeasonalFx;
                _app.SaveSettings();
                ExtrasSettingsChanged();
                Refresh();
            });
        xy += 38f;
        ToggleRow(g, new RectangleF(xi.X, xy, xi.Width, 38), "Slime pet",
            "Drag or throw · heavy shake splats slime everywhere · double-click, right-click pops",
            "tg:extras.slime", _app.Settings.SlimePet,
            () =>
            {
                _app.Settings.SlimePet = !_app.Settings.SlimePet;
                _app.SaveSettings();
                ExtrasSettingsChanged();
                Refresh();
            });
        xy += 38f;
        Typo.Draw(g, "Slime tint", xi.X + 10, xy + 2, Typo.Font(10f), Brand.Text3);
        var swSize = 16f;
        var swGap = 6f;
        var swX = xi.Right - 4 * swSize - 3 * swGap;
        for (var i = 0; i < 4; i++)
        {
            var sr = new RectangleF(swX + i * (swSize + swGap), xy, swSize, swSize);
            var selected = Math.Clamp(_app.Settings.SlimeColor, 0, 3) == i;
            var sw = SlimePalettes[i][0];
            Ui.FillRound(g, sr, 4, selected ? sw : Brand.Alpha(sw, 0.55f));
            if (selected)
                Ui.StrokeRound(g, new RectangleF(sr.X - 2, sr.Y - 2, sr.Width + 4, sr.Height + 4), 6, Brand.Alpha(Brand.Cyan, 0.9f), 1.5f);
            else
                Ui.StrokeRound(g, sr, 4, Brand.Alpha(Brand.Line, 0.9f), 1f);
            var idx = i;
            Hit($"extras:slime-color:{idx}", new RectangleF(sr.X - 3, sr.Y - 3, sr.Width + 6, sr.Height + 6), () =>
            {
                _app.Settings.SlimeColor = idx;
                _app.SaveSettings();
                Refresh();
            });
        }

        // ---------- right: about ----------
        var aboutY = extrasCard.Bottom + rGap;
        var aboutCard = new RectangleF(rx, aboutY, rightW, Math.Max(124, c.Bottom - aboutY));
        Ui.Card(g, aboutCard, 14, accent: true);
        var ai = RectangleF.Inflate(aboutCard, -22, -16);
        Brand.DrawMark(g, new RectangleF(ai.X, ai.Y + 2, 40, 40));
        Typo.Tracked(g, Brand.Name, ai.X + 54, ai.Y + 4, 15f, Brand.Text, 1.8f);
        Typo.Draw(g, Brand.Edition, ai.X + 54 + Typo.TrackedWidth(g, Brand.Name, 15f, 1.8f) + 10, ai.Y + 2, Typo.Font(15f, FontStyle.Bold), Brand.Cyan);
        Typo.Draw(g, Brand.Slogan, ai.X + 54, ai.Y + 26, Typo.Font(11f, FontStyle.Italic), Brand.Alpha(Brand.Cyan, 0.9f));
        Typo.Draw(g, $"Launcher {Brand.Version}  ·  Engine {EngineLauncher.EngineExeName} {Brand.Version}", ai.X, ai.Y + 52, Typo.Font(10.6f), Brand.Text2);
        Paragraph(g, "Independent compatibility research framework. Own launcher and own engine fork; the game install is only read. Not affiliated with the original engine authors.",
            ai.X, ai.Y + 70, ai.Width, 10.1f, Brand.Text3, 2, 2.5f);
    }
}
