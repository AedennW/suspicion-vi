using System.Drawing.Drawing2D;

namespace Suspicion.Launcher;

// Home, Graphics and Performance pages.
internal sealed partial class ShellView
{
    // =====================================================================================
    // HOME
    // =====================================================================================
    // Page bitmaps are drawn with _cachePass = true, so Glow() is always 0 inside DrawPage;
    // this live watcher flips the preparing-button label to Cancel when its hit is hovered.
    private System.Windows.Forms.Timer? _prepareCancelTimer;
    private bool _prepareCancelWired;
    private bool _prepareCancelHot;
    private System.Windows.Forms.Timer? _updateVerifyTimer;
    private bool _updateVerifyWired;

    private void DrawHome(Graphics g, RectangleF c)
    {
        var w = c.Width;
        // Update banner takes the top strip on Home; the whole page shifts down 52 px below it.
        if (_app.UpdateBannerVisible)
        {
            DrawUpdateBanner(g, new RectangleF(c.X, c.Y, w, 44));
            c = new RectangleF(c.X, c.Y + 52, c.Width, c.Height - 52);
        }
        var hero = new RectangleF(c.X, c.Y, w, 322);
        Ui.Card(g, hero, 16, accent: true);

        // ---- left: identity + play ----
        var seasonal = _app.Settings.SeasonalFx;
        var brandAccent = seasonal ? Brand.SeasonAccent(_season) : Brand.Cyan;
        var brandAccent2 = seasonal ? Brand.SeasonAccent2(_season) : Brand.Lavender;
        if (seasonal)
            Brand.DrawSeasonalHeroBackdrop(g, hero, _season);
        if (seasonal)
            Brand.DrawSeasonalAppMark(g, new RectangleF(c.X + 34, c.Y + 46, 136, 136), _season);
        else
        {
            Brand.DrawMarkHalo(g, new RectangleF(c.X + 38, c.Y + 52, 128, 128), 0.26f);
            Brand.DrawMark(g, new RectangleF(c.X + 38, c.Y + 52, 128, 128));
        }
        // aurora wedge in the hero's top-right corner
        {
            var wedge = new RectangleF(hero.Right - 380, hero.Y, 380, hero.Height);
            var ws = g.Save();
            using (var clip = Ui.Round(hero, 16))
            {
                g.SetClip(clip);
                using var wb = Ui.ClampedBrush(wedge, [Brand.Alpha(brandAccent, 0f), Brand.Alpha(brandAccent, 0.06f), Brand.Alpha(brandAccent2, 0.04f)], [0f, 0.55f, 1f], 0f);
                g.FillRectangle(wb, wedge);
            }
            g.Restore(ws);
        }
        var titleW = Typo.TrackedWidth(g, Brand.Name, 38f, 2.4f);
        Typo.Tracked(g, Brand.Name, c.X + 198, c.Y + 46, 38f, Brand.Text, 2.4f);
        Typo.Draw(g, Brand.Edition, c.X + 198 + titleW + 16, c.Y + 46, Typo.Font(38f, FontStyle.Bold), brandAccent);
        Typo.Draw(g, Brand.Slogan, c.X + 200, c.Y + 98, Typo.Font(16.5f, FontStyle.Italic), Brand.Alpha(brandAccent, 0.92f));

        var textW = Math.Max(220, w - 198 - 372);
        Paragraph(g, "Fidelity 30: the engine's Best picture (8 GB class) profile tuned on RTX 5060 8 GB, Core Ultra 5 225F and 16 GB RAM: medium shadows, trees, imposters and fur, LOD scale 0.75, 30 fps cap; frame gen 2x via the FRAME GEN chip or Graphics.",
            c.X + 200, c.Y + 130, textW, 11.5f, Brand.Text2, 2, 3f);

        var nativeMode = LauncherSettings.NormalizeEngineMode(_app.Settings.EngineMode) == "native";
        var frameGenOn = _app.Settings.FrameGenEnabled;
        var chipX = c.X + 200;
        var chipY = c.Y + 176;
        foreach (var (text, col) in new[] { ("30 FPS CAP", seasonal ? brandAccent : Brand.Cyan), (frameGenOn ? "FRAME GEN ON" : "FRAME GEN OFF", frameGenOn ? Brand.Amber : Brand.Green), ("DLSS QUALITY", Brand.Text2), ("GREY-HAIR FIX", seasonal ? brandAccent2 : Brand.Lavender) })
        {
            var pillW = Ui.PillWidth(g, text, 9.2f, 9f);
            Ui.Pill(g, chipX, chipY, text, col, Brand.Alpha(col, 0.11f), 9.2f, 9f, 22f);
            // The FRAME GEN chip is the one-click launcher toggle: Native settings.ini + Classic 2x on next Play.
            if (text.StartsWith("FRAME GEN", StringComparison.Ordinal) && !_app.Busy && !_app.IsRunning && !_app.PreparingShaders)
                Hit("home:frame-gen-toggle", new RectangleF(chipX, chipY, pillW, 22f), () => _app.ToggleFrameGen());
            chipX += pillW + 8f;
        }

        DrawPlayOptions(g, c, nativeMode);

        var running = _app.IsRunning;
        var playRect = new RectangleF(c.X + 200, c.Y + 214, 248, 54);
        if (running)
        {
            Button(g, "home:stop", playRect, "STOP GAME", "danger", "stop", !_app.Busy && !_app.PreparingShaders, () => _ = _app.StopAsync(), 14f);
        }
        else
        {
            Button(g, "home:play", playRect, _app.Busy ? "STARTING..." : "PLAY", "primary", "play", !_app.Busy && !_app.PreparingShaders, () => _ = _app.LaunchAsync(), 15f);
        }
        Button(g, "home:bench", new RectangleF(playRect.Right + 12, c.Y + 222, 150, 38), "Benchmark", "outline", "performance", !_app.Busy && !running && !nativeMode && !_app.PreparingShaders, () => SetPage(Pages.Performance), 11.5f);

        var stateLine = running
            ? (_app.NativeSession || nativeMode
                ? $"Native · pid {_app.RunningPid?.ToString() ?? "--"} · Fidelity 30 · frame gen {(frameGenOn ? "on · 2x" : "off")}"
                : _app.BenchmarkActive
                    ? $"Benchmark capture running · uncapped · frame gen {_app.Val("graphics", "fg_backend")}"
                    : $"Engine pid {_app.RunningPid} · cap {FormatCap(_app.ValInt("display", "frame_rate", 30))} · frame gen {_app.Val("graphics", "fg_backend")} · hair tables {( _app.ValBool("graphics", "hair_tile_shadows", true) ? "on" : "off")}")
            : _app.Busy
                ? _app.StatusText
                : nativeMode
                    ? $"Ready · Native (suspect-native.exe) · Fidelity 30 · frame gen {(frameGenOn ? "on · 2x" : "off")}"
                    : $"Ready · {Path.GetFileName(_app.Engine.ResolveEngineExe())} · profile {(_app.CustomActive ? "custom.toml" : _app.CurrentPreset.Id + ".toml")}";
        Typo.Draw(g, Fit(g, stateLine, 11f, textW + 160), c.X + 202, c.Y + 282, Typo.Font(11f), running ? Brand.Green : Brand.Text3);

        // ---- right: live session panel ----
        var panel = new RectangleF(c.Right - 346, c.Y + 26, 320, 270);
        Ui.FillRound(g, panel, 14, Brand.Alpha(Brand.Void, 0.72f));
        Ui.StrokeRound(g, panel, 14, Brand.Line, 1f);
        var px = panel.X + 22;
        var py = panel.Y + 18;
        var det = _app.Detailed;
        var nativeLive = running && (nativeMode || _app.NativeSession);
        var showLive = running && det?.AvgFps is not null;
        var showLast = !running && _app.Settings.LastAvgFps is not null;
        var big = showLive ? det!.AvgFps!.Value : showLast ? _app.Settings.LastAvgFps!.Value : (double?)null;
        Typo.Tracked(g, running ? (nativeLive ? "NATIVE SESSION" : showLive ? "REAL FPS · LIVE" : "WAITING FOR FRAMES") : "LAST SESSION AVG", px, py, 9.2f, Brand.Text3, 1.2f);
        var bigText = big is { } b ? b.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "--";
        Typo.Draw(g, bigText, px, py + 14, Typo.Font(58f, FontStyle.Bold, Typo.Display), big is null ? Brand.Muted : Brand.Text);
        var bw = Typo.Width(g, bigText, 58f, FontStyle.Bold, Typo.Display);
        Typo.Draw(g, "fps", px + bw + 8, py + 52, Typo.Font(13f), Brand.Text3);
        var liveLabel = running ? (nativeLive ? "NATIVE" : _app.BenchmarkActive ? "BENCHMARK" : "LIVE") : "IDLE";
        var liveColor = running ? (_app.BenchmarkActive && !nativeLive ? Brand.Amber : Brand.Green) : Brand.Text3;
        var lw = Ui.PillWidth(g, liveLabel, 9.2f, 9f, dot: true);
        Ui.Pill(g, panel.Right - 18 - lw, py + 2, liveLabel, liveColor, Brand.Alpha(liveColor, 0.12f), 9.2f, 9f, 22f, dot: true);

        var spark = new RectangleF(px, py + 104, panel.Width - 44, 76);
        DrawSpark(g, spark, det?.BlockFps, _app.ValInt("display", "frame_rate", 30), running, null);

        var cap = _app.ValInt("display", "frame_rate", 30);
        var colW = (panel.Width - 44) / 3f;
        var sy = py + 196;
        var frameMs = showLive && det?.AvgFps is { } af && af > 0 ? (1000.0 / af).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms" : showLast && _app.Settings.LastAvgFps is { } lf && lf > 0 ? (1000.0 / lf).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms" : "--";
        var low = showLive ? det?.Low1PctFps : _app.Settings.LastLow1PctFps;
        Stat(g, new RectangleF(px, sy, colW - 6, 42), "FRAME", frameMs, Brand.Text, 15f);
        Stat(g, new RectangleF(px + colW, sy, colW - 6, 42), "1% LOW", low is { } l ? l.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "--", Brand.Cyan, 15f);
        Stat(g, new RectangleF(px + colW * 2, sy, colW - 6, 42), running ? "SESSION" : "CAP", running ? Ui.FormatDuration(_app.Elapsed) : FormatCap(cap), Brand.Text, 15f);

        // ---- row 2: three cards ----
        var y0 = c.Y + 340;
        var ch = c.Bottom - y0;
        var cw = (w - 36) / 3f;
        DrawHomeProfile(g, new RectangleF(c.X, y0, cw, ch));
        DrawHomeHardware(g, new RectangleF(c.X + cw + 18, y0, cw, ch));
        DrawHomeLog(g, new RectangleF(c.X + 2 * (cw + 18), y0, cw, ch));
    }

    /// <summary>Home banner for the in-app updater. Visible states are gated by UpdateBannerVisible.</summary>
    private void DrawUpdateBanner(Graphics g, RectangleF br)
    {
        var st = _app.UpdateState;
        var latest = _app.UpdateLatestVersion;
        var accent = st switch
        {
            UpdateState.Ready => Brand.Green,
            UpdateState.Failed => Brand.Rose,
            _ => Brand.Cyan,
        };
        string text;
        switch (st)
        {
            case UpdateState.Available:
                text = FormattableString.Invariant($"Update {latest} is available — download {(_app.UpdateBytesTotal > 0 ? _app.UpdateBytesTotal / 1073741824.0 : 0d):0.0} GB");
                break;
            case UpdateState.Downloading:
                if (_app.UpdateBytesTotal > 0 && _app.UpdateProgress >= 0d)
                {
                    var speed = _app.UpdateBytesPerSecond > 0d
                        ? FormattableString.Invariant($", {_app.UpdateBytesPerSecond / 1048576.0:0.0} MB/s")
                        : string.Empty;
                    text = FormattableString.Invariant($"Downloading update {latest} — {(int)Math.Round(_app.UpdateProgress * 100d)}% ({_app.UpdateBytesReceived / 1048576.0:0} / {_app.UpdateBytesTotal / 1048576.0:0} MB{speed})");
                }
                else
                {
                    text = $"Downloading update {latest}…";
                }
                break;
            case UpdateState.Verifying:
                text = $"Verifying update {latest}…";
                break;
            case UpdateState.Ready:
                text = $"Update {latest} is ready — restart to install";
                break;
            case UpdateState.Failed:
                text = $"Update failed — {_app.UpdateMessage}";
                break;
            default:
                return;
        }
        if (text.Length == 0)
            return;

        Ui.FillRound(g, br, 10, Brand.Alpha(Brand.Raised, 0.94f));
        Ui.StrokeRound(g, br, 10, Brand.Alpha(accent, 0.45f), 1f);
        Ui.FillRound(g, new RectangleF(br.X + 10, br.Y + 8, 3, 28), 1.5f, Brand.Alpha(accent, 0.9f));
        Typo.Draw(g, Fit(g, text, 11.5f, br.Width - 204, FontStyle.Bold), br.X + 16, br.Y + 14, Typo.Font(11.5f, FontStyle.Bold), Brand.Text);

        string? actionLabel = null;
        Action? action = null;
        var primary = false;
        switch (st)
        {
            case UpdateState.Available:
                actionLabel = "Download";
                action = () => _app.StartUpdateDownload();
                break;
            case UpdateState.Downloading:
                actionLabel = "Cancel";
                action = () => _app.CancelUpdateDownload();
                break;
            case UpdateState.Ready:
                actionLabel = "Restart & update";
                primary = true;
                action = () => _app.InstallUpdateAndRestart();
                break;
            case UpdateState.Failed:
                actionLabel = "Retry";
                action = () => _ = _app.CheckForUpdatesAsync(true);
                break;
        }
        if (actionLabel is not null)
        {
            var act = new RectangleF(br.Right - 12 - 124, br.Y + 8, 124, 28);
            Button(g, "home:update-action", act, actionLabel, primary ? "primary" : "outline", null, true, action, 10.5f);
            if (st is UpdateState.Available or UpdateState.Ready or UpdateState.Failed)
            {
                var xRect = new RectangleF(act.X - 8 - 28, br.Y + 8, 28, 28);
                Button(g, "home:update-dismiss", xRect, "×", "ghost", null, true, () => _app.DismissUpdateBanner(), 12f);
            }
        }

        if (st is UpdateState.Downloading or UpdateState.Verifying)
        {
            if (st == UpdateState.Verifying)
                EnsureUpdateVerifyWatch();
            var saved = g.Save();
            using (var clip = Ui.Round(br, 10))
            {
                g.SetClip(clip, CombineMode.Intersect);
                var track = new RectangleF(br.X + 1, br.Bottom - 5, br.Width - 2, 3);
                Ui.FillRound(g, track, 1.5f, Brand.Alpha(Brand.LineSoft, 0.8f));
                var progress = st == UpdateState.Verifying ? -1d : _app.UpdateProgress;
                if (progress >= 0d)
                {
                    var fillW = (br.Width - 2) * (float)Math.Clamp(progress, 0d, 1d);
                    if (fillW > 0f)
                        Ui.FillRound(g, new RectangleF(track.X, track.Y, fillW, track.Height), 1.5f, Brand.Alpha(accent, 0.9f));
                }
                else
                {
                    var sweep = (float)((PaintClock.Elapsed.TotalSeconds * 0.55) % 1.0);
                    Ui.FillRound(g, new RectangleF(br.X + 1 + sweep * (br.Width - 58), track.Y, 56, track.Height), 1.5f, Brand.Alpha(accent, 0.9f));
                }
            }
            g.Restore(saved);
        }
    }

    // Drives the indeterminate verifying sweep: page bitmaps are cached, so the page must be re-rendered per frame.
    private void EnsureUpdateVerifyWatch()
    {
        _updateVerifyTimer ??= new System.Windows.Forms.Timer { Interval = 33 };
        if (!_updateVerifyWired)
        {
            _updateVerifyWired = true;
            _updateVerifyTimer.Tick += (_, _) =>
            {
                if (IsDisposed || !IsHandleCreated || _app.UpdateState != UpdateState.Verifying)
                {
                    _updateVerifyTimer!.Stop();
                    return;
                }
                Refresh();
            };
        }
        if (!_updateVerifyTimer.Enabled)
            _updateVerifyTimer.Start();
    }

    private static string FormatCap(int cap) => cap <= 0 ? "uncapped" : $"{cap} fps";

    /// <summary>
    /// Home / Play left gutter: engine switch (Native | Classic) and the selected engine's hardware hint.
    /// Placement is width-independent below the brand mark; the switch locks while the launcher is busy or a
    /// game runs. Frame generation lives on the Graphics page only.
    /// </summary>
    private void DrawPlayOptions(Graphics g, RectangleF c, bool nativeMode)
    {
        var enabled = !_app.Busy && !_app.IsRunning && !_app.PreparingShaders;
        Typo.Tracked(g, "PLAY OPTIONS", c.X + 22, c.Y + 190, 8.2f, Brand.Text3, 1.3f);

        var outer = new RectangleF(c.X + 22, c.Y + 204, 168, 32);
        Ui.FillRound(g, outer, 9, Brand.Void);
        Ui.StrokeRound(g, outer, 9, Brand.LineSoft, 1f);
        var selAccent = _app.Settings.SeasonalFx ? Brand.SeasonAccent(_season) : Brand.Cyan;
        var options = new[] { ("native", "Native", "home:engine:native"), ("classic", "Classic", "home:engine:classic") };
        for (var i = 0; i < options.Length; i++)
        {
            var (key, label, id) = options[i];
            var sr = new RectangleF(c.X + 25 + i * 81, c.Y + 207, 81, 26);
            var selected = nativeMode == (key == "native");
            var glow = enabled ? Glow(id) : 0f;
            if (selected)
            {
                Ui.FillRound(g, sr, 7, Brand.Mix(Brand.Overlay, Brand.Hover, glow * 0.5f));
                Ui.StrokeRound(g, sr, 7, Brand.Alpha(selAccent, 0.55f), 1f);
            }
            else if (glow > 0.01f)
            {
                Ui.FillRound(g, sr, 7, Brand.Alpha(Brand.Hover, glow * 0.6f));
            }
            var fs = 11.5f;
            while (fs > 9f && Typo.Width(g, label, fs, selected ? FontStyle.Bold : FontStyle.Regular) > sr.Width - 8)
                fs -= 0.5f;
            var font = Typo.Font(fs, selected ? FontStyle.Bold : FontStyle.Regular);
            Typo.Draw(g, label, sr.X, sr.Y + (sr.Height - font.GetHeight(g)) / 2f - 0.5f, font,
                selected ? selAccent : enabled ? Brand.Mix(Brand.Text2, Brand.Text, glow) : Brand.Muted, StringAlignment.Center, sr.Width);
            if (enabled)
            {
                var picked = key;
                Hit(id, sr, () =>
                {
                    _app.Settings.EngineMode = picked;
                    _app.SaveSettings();
                    Refresh();
                });
            }
        }

        var hint = Fit(g, nativeMode ? "Native: NVIDIA / AMD / Intel" : "Classic: NVIDIA only", 10.5f, 168, FontStyle.Bold);
        Typo.Draw(g, hint, c.X + 22, c.Y + 244, Typo.Font(10.5f, FontStyle.Bold),
            nativeMode ? Brand.Alpha(selAccent, 0.92f) : Brand.Text2);

        // Classic-only shader cache warm-up: progress bar lives inside the button, result caption underneath.
        var prepRect = new RectangleF(c.X + 22, c.Y + 262, 168, 28);
        if (_app.PreparingShaders)
            DrawPrepareShadersProgress(g, prepRect, selAccent);
        else
            Button(g, "home:prepare-shaders", prepRect, "Prepare Shaders", "outline", null,
                !_app.Busy && !_app.IsRunning && !_app.PreparingShaders,
                () => _ = _app.PrepareShadersAsync(), 10.5f);
        var (caption, captionColor) = PrepareShadersCaption(nativeMode);
        Paragraph(g, caption, c.X + 22, c.Y + 294, 168, 8.6f, captionColor, 2, 1.5f);
    }

    private void EnsurePrepareCancelWatch()
    {
        _prepareCancelTimer ??= new System.Windows.Forms.Timer { Interval = 25 };
        if (!_prepareCancelWired)
        {
            _prepareCancelWired = true;
            _prepareCancelTimer.Tick += (_, _) =>
            {
                if (IsDisposed || !IsHandleCreated || !_app.PreparingShaders)
                {
                    _prepareCancelTimer!.Stop();
                    _prepareCancelHot = false;
                    return;
                }
                var hot = _hot == "home:prepare-shaders-cancel";
                if (hot == _prepareCancelHot)
                    return;
                _prepareCancelHot = hot;
                Refresh();
            };
        }
        if (!_prepareCancelTimer.Enabled)
            _prepareCancelTimer.Start();
    }

    private void DrawPrepareShadersProgress(Graphics g, RectangleF r, Color accent)
    {
        EnsurePrepareCancelWatch();
        var cancel = _prepareCancelHot || Glow("home:prepare-shaders-cancel") > 0.01f;
        Ui.FillRoundGradient(g, r, 10, Brand.Mix(Brand.Raised, Brand.Hover, 0.35f), Brand.Mix(Brand.Base, Brand.Raised, 0.35f), 90f);
        Ui.StrokeRound(g, r, 10, Brand.Alpha(accent, cancel ? 0.9f : 0.62f), 1f);

        var progress = _app.PrepareShaderProgress;
        using (var clip = Ui.Round(r, 10))
        {
            var saved = g.Save();
            g.SetClip(clip, CombineMode.Intersect);
            var track = new RectangleF(r.X + 1, r.Bottom - 5, r.Width - 2, 3);
            Ui.FillRound(g, track, 1.5f, Brand.Alpha(Brand.LineSoft, 0.8f));
            if (progress >= 0)
            {
                var fillW = (r.Width - 2) * (float)Math.Clamp(progress, 0d, 1d);
                if (fillW > 0f)
                    Ui.FillRound(g, new RectangleF(track.X, track.Y, fillW, track.Height), 1.5f, Brand.Alpha(accent, 0.9f));
            }
            else
            {
                var sweep = ((float)PaintClock.Elapsed.TotalSeconds * 0.55f) % 1f;
                var x = r.X + 1 + sweep * (r.Width - 58);
                Ui.FillRound(g, new RectangleF(x, track.Y, 56, track.Height), 1.5f, Brand.Alpha(accent, 0.9f));
            }
            g.Restore(saved);
        }

        var label = cancel
            ? "Cancel"
            : progress >= 0
                ? FormattableString.Invariant($"Preparing Shaders {(int)Math.Round(Math.Clamp(progress, 0d, 1d) * 100d)}%")
                : "Preparing Shaders…";
        var fitted = Fit(g, label, 10.5f, 156, FontStyle.Bold);
        Typo.DrawCentered(g, fitted, r.X + r.Width / 2f, r.Y + r.Height / 2f, Typo.Font(10.5f, FontStyle.Bold), Brand.Text);
        Hit("home:prepare-shaders-cancel", r, () => _app.CancelPrepareShaders());
    }

    private (string Text, Color Color) PrepareShadersCaption(bool nativeMode)
    {
        if (_app.PreparingShaders)
        {
            var progress = _app.PrepareShaderStage switch
            {
                ShaderPrepareStage.Seeding => "Seeding shader cache… — click to cancel",
                ShaderPrepareStage.Translating => "Translating shaders… — click to cancel",
                ShaderPrepareStage.Compiling => FormattableString.Invariant($"Compiling pipelines {_app.PrepareShaderDone}/{_app.PrepareShaderTotal} — click to cancel"),
                _ => nativeMode ? "Warms Native shaders before Play." : "Warms the shader pipeline cache.",
            };
            return (progress, Brand.Text2);
        }
        switch (_app.PrepareShaderStage)
        {
            case ShaderPrepareStage.Done:
                if (_app.PrepareShaderCompiled > 0)
                    return (FormattableString.Invariant($"Prepared {_app.PrepareShaderCompiled} pipelines in {_app.PrepareShaderWallSeconds:0.0}s."), Brand.Green);
                if (_app.PrepareShaderWarm > 0)
                    return ($"Shaders already prepared ({_app.PrepareShaderWarm} warm).", Brand.Green);
                return ("No pipelines pending.", Brand.Green);
            case ShaderPrepareStage.Skipped:
                return ("No pipeline catalog yet — run the game once.", Brand.Amber);
            case ShaderPrepareStage.Cancelled:
                return ("Cancelled — run again to resume.", Brand.Text2);
            case ShaderPrepareStage.Failed:
                return ("Prepare Shaders failed — see status bar.", Brand.Rose);
            default:
                return nativeMode
                    ? ("Warms Native shaders before Play.", Brand.Text3)
                    : ("Warms the shader pipeline cache.", Brand.Text3);
        }
    }

    private void DrawSpark(Graphics g, RectangleF r, IReadOnlyList<double>? data, int cap, bool running, string? emptyText = null)
    {
        Ui.FillRound(g, r, 8, Brand.Alpha(Brand.Void, 0.55f));
        using var grid = new Pen(Brand.Alpha(Brand.Line, 0.7f), 1f);
        for (var i = 0; i <= 2; i++)
        {
            var gy = r.Y + 6 + (r.Height - 12) * i / 2f;
            g.DrawLine(grid, r.X + 6, gy, r.Right - 6, gy);
        }
        var points = data is null ? [] : data.TakeLast(90).ToList();
        if (points.Count < 2)
        {
            Typo.Draw(g, emptyText ?? (running ? "Collecting frame timeline..." : "Frame timeline appears while the game runs."), r.X + 10, r.Y + r.Height / 2f - 8, Typo.Font(10.5f), Brand.Text3);
            return;
        }
        var max = Math.Max(35.0, points.Max() * 1.08);
        float X(int i) => r.X + 6 + (r.Width - 12) * i / (points.Count - 1f);
        float Y(double fps) => (float)(r.Bottom - 8 - (r.Height - 16) * Math.Clamp(fps / max, 0, 1));

        if (cap > 0 && cap < max)
        {
            using var capPen = new Pen(Brand.Alpha(Brand.Amber, 0.55f), 1f) { DashStyle = DashStyle.Dash };
            var cy = Y(cap);
            g.DrawLine(capPen, r.X + 6, cy, r.Right - 6, cy);
            Typo.Draw(g, FormattableString.Invariant($"{cap}"), r.Right - 26, cy - 13, Typo.Font(9f, FontStyle.Bold), Brand.Alpha(Brand.Amber, 0.9f));
        }

        var line = new PointF[points.Count];
        for (var i = 0; i < points.Count; i++)
            line[i] = new PointF(X(i), Y(points[i]));
        var area = new PointF[points.Count + 2];
        area[0] = new PointF(line[0].X, r.Bottom - 8);
        Array.Copy(line, 0, area, 1, line.Length);
        area[^1] = new PointF(line[^1].X, r.Bottom - 8);
        using (var fill = new LinearGradientBrush(new RectangleF(r.X, r.Y, r.Width, r.Height), Brand.Alpha(Brand.Cyan, 0.30f), Brand.Alpha(Brand.Cyan, 0.02f), 90f))
            g.FillPolygon(fill, area);
        using var pen = new Pen(Brand.Cyan, 2f) { LineJoin = LineJoin.Round };
        g.DrawLines(pen, line);
        using var dot = new SolidBrush(Brand.Text);
        g.FillEllipse(dot, line[^1].X - 3, line[^1].Y - 3, 6, 6);
    }

    private void DrawHomeProfile(Graphics g, RectangleF r)
    {
        Ui.Card(g, r, 14);
        var inner = RectangleF.Inflate(r, -22, -20);
        var custom = _app.CustomActive;
        CardHeader(g, inner, "Active profile", custom ? "CUSTOM" : "PRESET", custom ? Brand.Amber : Brand.Cyan);
        var name = _app.CurrentPreset.Name.Split(" - ")[0];
        Typo.Draw(g, name, inner.X, inner.Y + 30, Typo.Font(20f, FontStyle.Bold), Brand.Text);
        var cap = _app.ValInt("display", "frame_rate", 30);
        var fg = _app.Val("graphics", "fg_backend");
        var up = _app.Val("graphics", "upscaler");
        var mode = _app.Val("graphics", "upscaler_mode");
        var rr = _app.ValBool("graphics", "ray_reconstruction");
        var hair = _app.ValBool("graphics", "hair_tile_shadows", true);
        Typo.Draw(g, $"{FormatCap(cap)} · frame generation {(string.Equals(fg, "off", StringComparison.OrdinalIgnoreCase) ? "off" : "on")}", inner.X, inner.Y + 58, Typo.Font(11.5f), Brand.Text3);

        var rows = new (string, string, Color?)[]
        {
            ("Frame cap", FormatCap(cap), null),
            ("Frame generation", string.Equals(fg, "off", StringComparison.OrdinalIgnoreCase) ? "Off (" + _app.Val("graphics", "fg_multiplier") + ")" : fg, string.Equals(fg, "off", StringComparison.OrdinalIgnoreCase) ? Brand.Green : Brand.Amber),
            ("Upscaler", $"{up.ToUpperInvariant()} · {Pretty(mode)}", null),
            ("Ray reconstruction", rr ? "On" : "Off", rr ? Brand.Cyan : null),
            ("Ray tracing", "RT " + Pretty(_app.Val("graphics", "rt_ultra")), _app.Val("graphics", "rt_ultra") == "off" ? (Color?)null : Brand.Cyan),
            ("Hair colour tables", hair ? "On · grey-hair fix" : "Off", hair ? Brand.Green : Brand.Rose),
        };
        var y = inner.Y + 88;
        foreach (var (label, value, col) in rows)
        {
            Typo.Draw(g, label, inner.X, y, Typo.Font(11.5f), Brand.Text3);
            var vf = Typo.Font(11.5f, FontStyle.Bold);
            Typo.Draw(g, Fit(g, value, 11.5f, inner.Width * 0.55f, FontStyle.Bold), inner.Right, y, vf, col ?? Brand.Text, StringAlignment.Far, inner.Width * 0.58f);
            y += 25;
        }

        var btnY = inner.Bottom - 36;
        var preflight = _app.Preflight;
        var preflightText = Preflight.FormatLine(preflight);
        var preflightColor = preflight is { Blockers: > 0 } ? Brand.Rose : preflight is { Warnings: > 0 } ? Brand.Amber : Brand.Green;
        Typo.Draw(g, Fit(g, SessionLog.FormatHomeLine(_app.SessionStats), 10.8f, inner.Width), inner.X, btnY - 48, Typo.Font(10.8f), Brand.Text2);
        Typo.Draw(g, Fit(g, preflightText, 10.8f, inner.Width), inner.X, btnY - 26, Typo.Font(10.8f), preflightColor);
        var bw = Math.Min(190f, (inner.Width - 10) * 0.55f);
        Button(g, "home:gfx", new RectangleF(inner.X, btnY, bw, 36), "Configure graphics", "outline", "graphics", true, () => SetPage(Pages.Graphics), 11.5f);
        if (custom)
            Button(g, "home:reset", new RectangleF(inner.X + bw + 10, btnY, inner.Width - bw - 10, 36), "Reset to preset", "ghost", "refresh", true, () => _app.ResetCustom(), 11.5f);
        else
            Button(g, "home:toml", new RectangleF(inner.X + bw + 10, btnY, inner.Width - bw - 10, 36), "TOML editor", "ghost", "edit", true, () => { SetPage(Pages.Settings); OpenEditor(); }, 11.5f);
    }

    private void DrawHomeHardware(Graphics g, RectangleF r)
    {
        Ui.Card(g, r, 14);
        var inner = RectangleF.Inflate(r, -22, -20);
        var hw = _app.Hardware;
        var right = _app.HardwareBusy ? "PROBING" : hw is null ? "NO DATA" : "REFERENCE BUILD";
        CardHeader(g, inner, "Hardware", right, hw is null ? Brand.Text3 : Brand.Cyan);

        var y = inner.Y + 32;
        if (hw is null)
        {
            Typo.Draw(g, _app.HardwareBusy ? "Probing GPU, CPU and memory..." : "No hardware report yet.", inner.X, y, Typo.Font(12f), Brand.Text3);
        }
        else
        {
            Typo.Draw(g, Fit(g, hw.GpuName, 14f, inner.Width, FontStyle.Bold), inner.X, y, Typo.Font(14f, FontStyle.Bold), Brand.Text);
            y += 22;
            Typo.Draw(g, Fit(g, $"{hw.VramMb} MB VRAM · driver {hw.GpuDriver}", 11f, inner.Width), inner.X, y, Typo.Font(11f), Brand.Text3);
            y += 24;
            Typo.Draw(g, Fit(g, hw.Cpu, 11.5f, inner.Width), inner.X, y, Typo.Font(11.5f), Brand.Text2);
            y += 18;
            Typo.Draw(g, $"{hw.PhysicalCores} cores / {hw.LogicalProcessors} threads · {hw.RamMb} MB RAM", inner.X, y, Typo.Font(11f), Brand.Text3);
            y += 20;
            Typo.Draw(g, Fit(g, $"{hw.Os} ({hw.OsVersion})", 11f, inner.Width), inner.X, y, Typo.Font(11f), Brand.Text3);
            y += 20;
            if (hw.Displays.Count > 0)
                Typo.Draw(g, Fit(g, "Display: " + string.Join(", ", hw.Displays), 11f, inner.Width), inner.X, y, Typo.Font(11f), Brand.Text3);
            y += 22;
            Typo.Draw(g, "Main reference build", inner.X, y + 2, Typo.Font(10.3f, FontStyle.Bold), Brand.Cyan);
            Paragraph(g, hw.ProfileNote, inner.X, y + 18, inner.Width, 10.2f, Brand.Text3, 4, 2.2f);
        }

        var btnY = inner.Bottom - 36;
        Button(g, "home:hw-refresh", new RectangleF(inner.X, btnY, 160, 36), _app.HardwareBusy ? "Probing..." : "Refresh hardware", "outline", "refresh", !_app.HardwareBusy, () => _app.RefreshHardware(), 11.5f);
    }

    private void DrawHomeLog(Graphics g, RectangleF r)
    {
        Ui.Card(g, r, 14);
        var inner = RectangleF.Inflate(r, -22, -20);
        var running = _app.IsRunning;
        CardHeader(g, inner, "Engine log", running ? "LIVE" : "TAIL", running ? Brand.Green : Brand.Text3);
        var lines = _app.LogTail;
        var btnY = inner.Bottom - 36;
        var y = inner.Y + 32;
        var lh = 16.5f;
        var maxLines = Math.Max(3, (int)((btnY - 10 - y) / lh));
        if (lines.Count == 0)
        {
            Typo.Draw(g, "No engine log captured in this session yet.", inner.X, y, Typo.Font(11.5f), Brand.Text3);
            Typo.Draw(g, "Start the game and the engine's own log streams here.", inner.X, y + 20, Typo.Font(11f), Brand.Muted);
        }
        else
        {
            var take = lines.TakeLast(maxLines).ToList();
            foreach (var line in take)
            {
                var color = line.Contains(" ERROR ", StringComparison.OrdinalIgnoreCase) ? Brand.Rose
                    : line.Contains(" WARN ", StringComparison.OrdinalIgnoreCase) ? Brand.Amber
                    : Brand.Text2;
                Typo.Draw(g, Fit(g, line.Trim(), 9.6f, inner.Width, FontStyle.Regular, Typo.Mono), inner.X, y, Typo.Font(9.6f, FontStyle.Regular, Typo.Mono), color);
                y += lh;
            }
        }
        var bw = Math.Min(150f, (inner.Width - 8) * 0.55f);
        Button(g, "home:diag", new RectangleF(inner.X, btnY, bw, 36), "Open diagnostics", "outline", "diagnostics", true, () => SetPage(Pages.Diagnostics), 11.5f);
        Button(g, "home:logs", new RectangleF(inner.X + bw + 8, btnY, inner.Width - bw - 8, 36), "Logs folder", "ghost", "folder", true, () => _app.OpenFolder(_app.Paths.LogsDir), 11.5f);
    }

    // =====================================================================================
    // GRAPHICS
    // =====================================================================================
    private void DrawGraphics(Graphics g, RectangleF c)
    {
        var gap = 18f;
        var leftW = (c.Width - gap) * 0.53f;
        var rightW = c.Width - gap - leftW;
        var lx = c.X;
        var rx = c.X + leftW + gap;

        // ---------- upscaling & ray tracing ----------
        var upCard = new RectangleF(lx, c.Y, leftW, 344);
        Ui.Card(g, upCard, 14);
        var ui = RectangleF.Inflate(upCard, -22, -18);
        CardHeader(g, ui, "Upscaling & ray tracing", _app.CustomActive ? "EDITED" : "FIDELITY 30", _app.CustomActive ? Brand.Amber : Brand.Cyan);
        var y = ui.Y + 30;
        const float rowH = 44f;

        RowSegmented(g, new RectangleF(ui.X, y, ui.Width, rowH), "Upscaler", "DLSS reconstructs detail from a 1280×720 render", ["off", "dlss", "fsr", "xess"], _app.Val("graphics", "upscaler"), "seg:upscaler",
            v => _app.EditSetting("graphics", "upscaler", CustomToml.Str(v)));
        y += rowH;
        RowSegmented(g, new RectangleF(ui.X, y, ui.Width, rowH), "Upscaling quality", "Quality is the Fidelity 30 sweet spot", ["quality", "balanced", "perf", "native"], _app.Val("graphics", "upscaler_mode"), "seg:upscaler_mode",
            v => _app.EditSetting("graphics", "upscaler_mode", CustomToml.Str(v)));
        y += rowH;
        RowSegmented(g, new RectangleF(ui.X, y, ui.Width, rowH), "DLSS model preset", "Default tracks NVIDIA's recommended model", ["default", "j", "k", "l", "m"], _app.Val("graphics", "dlss_preset"), "seg:dlss_preset",
            v => _app.EditSetting("graphics", "dlss_preset", CustomToml.Str(v)));
        y += rowH;

        var rr = _app.ValBool("graphics", "ray_reconstruction");
        ToggleRow(g, new RectangleF(ui.X, y, ui.Width, rowH), "Ray Reconstruction", "Neural denoiser for ray-traced lighting and reflections", "tg:graphics.ray_reconstruction", rr,
            () => _app.EditSetting("graphics", "ray_reconstruction", CustomToml.Bool(!rr)));
        y += rowH;
        RowSegmented(g, new RectangleF(ui.X, y, ui.Width, rowH), "Latency mode", "Reflex Boost keeps input latency low under the cap", ["off", "reflex", "reflex_boost", "frame_warp"], _app.Val("graphics", "latency_mode"), "seg:latency_mode",
            v => _app.EditSetting("graphics", "latency_mode", CustomToml.Str(v)));
        y += rowH;
        RowSegmented(g, new RectangleF(ui.X, y, ui.Width, rowH), "Ray tracing quality", "Crisp is the tuned RT profile for 8 GB", ["off", "auto", "crisp", "max"], _app.Val("graphics", "rt_ultra"), "seg:rt_ultra",
            v => _app.EditSetting("graphics", "rt_ultra", CustomToml.Str(v)));

        // ---------- shadows & filtering ----------
        var shY = upCard.Bottom + gap;
        var shCard = new RectangleF(lx, shY, leftW, Math.Max(160, c.Bottom - shY));
        Ui.Card(g, shCard, 14);
        var si = RectangleF.Inflate(shCard, -22, -18);
        CardHeader(g, si, "Shadows & filtering", "RESTART TO APPLY", Brand.Text3);
        y = si.Y + 30;
        RowSegmented(g, new RectangleF(si.X, y, si.Width, rowH), "Sun shadow quality", "Ray-traced directional shadows stay light", ["default", "low", "medium", "high", "ultra"], _app.Val("graphics", "directional_shadow_quality"), "seg:directional_shadow_quality",
            v => _app.EditSetting("graphics", "directional_shadow_quality", CustomToml.Str(v)));
        y += rowH;
        RowSegmented(g, new RectangleF(si.X, y, si.Width, rowH), "Local shadow quality", "Character and vehicle contact shadows", ["default", "low", "medium", "high", "ultra"], _app.Val("graphics", "local_shadow_quality"), "seg:local_shadow_quality",
            v => _app.EditSetting("graphics", "local_shadow_quality", CustomToml.Str(v)));
        y += rowH;
        RowSegmented(g, new RectangleF(si.X, y, si.Width, rowH), "Reflections", "Screen-space and RT reflection detail", ["default", "low", "medium", "high", "ultra"], _app.Val("graphics", "reflection_quality"), "seg:reflection_quality",
            v => _app.EditSetting("graphics", "reflection_quality", CustomToml.Str(v)));
        y += rowH;
        var aniso = _app.ValBool("graphics", "aniso_16", true);
        ToggleRow(g, new RectangleF(si.X, y, si.Width, rowH), "16× anisotropic filtering", "Keeps road and ground textures sharp at distance", "tg:graphics.aniso_16", aniso,
            () => _app.EditSetting("graphics", "aniso_16", CustomToml.Bool(!aniso)));
        y += rowH;
        var tree = _app.ValBool("graphics", "tree_tessellation");
        ToggleRow(g, new RectangleF(si.X, y, si.Width, rowH), "Tree tessellation", "Extra foliage geometry - costs GPU time", "tg:graphics.tree_tessellation", tree,
            () => _app.EditSetting("graphics", "tree_tessellation", CustomToml.Bool(!tree)));
        y += rowH;
        var gi = _app.ValBool("graphics", "rt_gi_ultra");
        ToggleRow(g, new RectangleF(si.X, y, si.Width, rowH), "Ultra ray-traced GI", "Leaves GPU headroom unused at 30 fps - off by default", "tg:graphics.rt_gi_ultra", gi,
            () => _app.EditSetting("graphics", "rt_gi_ultra", CustomToml.Bool(!gi)));

        // ---------- right column ----------
        var matCard = new RectangleF(rx, c.Y, rightW, 268);
        Ui.Card(g, matCard, 14);
        var mi = RectangleF.Inflate(matCard, -22, -18);
        CardHeader(g, mi, "Stability & screen", "RECOMMENDED ON", Brand.Green);
        y = mi.Y + 28;
        const float tH = 42f;
        var hair = _app.ValBool("graphics", "hair_tile_shadows", true);
        ToggleRow(g, new RectangleF(mi.X, y, mi.Width, tH), "Hair tile shadows", "Reads hair colour tables where the title stores them", "tg:graphics.hair_tile_shadows", hair,
            () => _app.EditSetting("graphics", "hair_tile_shadows", CustomToml.Bool(!hair)), true, "grey-hair fix");
        y += tH;
        var weather = _app.ValBool("graphics", "weather_fix", true);
        ToggleRow(g, new RectangleF(mi.X, y, mi.Width, tH), "Weather fix", "Smooths weather state transitions", "tg:graphics.weather_fix", weather,
            () => _app.EditSetting("graphics", "weather_fix", CustomToml.Bool(!weather)));
        y += tH;
        var rain = _app.ValBool("graphics", "rain_fix", true);
        ToggleRow(g, new RectangleF(mi.X, y, mi.Width, tH), "Rain fix", "Corrects wet-surface response in rain", "tg:graphics.rain_fix", rain,
            () => _app.EditSetting("graphics", "rain_fix", CustomToml.Bool(!rain)));
        y += tH;
        var vig = _app.ValBool("graphics", "vignette", false);
        ToggleRow(g, new RectangleF(mi.X, y, mi.Width, tH), "Screen vignette", "Off keeps the corners clean at 1080p", "tg:graphics.vignette", vig,
            () => _app.EditSetting("graphics", "vignette", CustomToml.Bool(!vig)));
        y += tH;
        var avig = _app.ValBool("graphics", "aim_vignette", false);
        ToggleRow(g, new RectangleF(mi.X, y, mi.Width, tH), "Aim vignette", "Off keeps aim view undistorted", "tg:graphics.aim_vignette", avig,
            () => _app.EditSetting("graphics", "aim_vignette", CustomToml.Bool(!avig)));

        var notesCard = new RectangleF(rx, matCard.Bottom + gap, rightW, 206);
        Ui.Card(g, notesCard, 14);
        var ni = RectangleF.Inflate(notesCard, -22, -18);
        CardHeader(g, ni, "Why these settings");
        var ny = ni.Y + 30;
        (string Title, string Body, Color Accent)[] notes =
        [
            ("No grey hair", "Hair colour tables are read where the title records their copy; hair keeps its colour and stops flashing grey at 30 fps.", Brand.Lavender),
            ("Clean 30", "Frame generation is off and DLSS Quality reconstructs 1920×1080 from 1280×720 - crisp edges, no ghost frames.", Brand.Cyan),
            ("Fits 8 GB", "Streaming budget 0 keeps textures resident; sun RT shadows stay low while local shadows keep characters grounded.", Brand.Green),
        ];
        foreach (var (nt, nb, na) in notes)
        {
            using (var dot = new SolidBrush(na))
                g.FillEllipse(dot, ni.X + 2, ny + 5, 7, 7);
            Typo.Draw(g, nt, ni.X + 18, ny, Typo.Font(11.5f, FontStyle.Bold), Brand.Text);
            Paragraph(g, nb, ni.X + 18, ny + 17, ni.Width - 18, 10.3f, Brand.Text3, 2, 2f);
            ny += 54;
        }

        var profCard = new RectangleF(rx, notesCard.Bottom + gap, rightW, Math.Max(120, c.Bottom - notesCard.Bottom - gap));
        Ui.Card(g, profCard, 14);
        var pi = RectangleF.Inflate(profCard, -22, -18);
        CardHeader(g, pi, "Profile state", _app.CustomActive ? "CUSTOM ACTIVE" : "PRISTINE", _app.CustomActive ? Brand.Amber : Brand.Green);
        var py = pi.Y + 32;
        Typo.Draw(g, _app.CustomActive ? "Editing config\\custom.toml on top of " + _app.CurrentPreset.Id : _app.CurrentPreset.Id + " preset (unmodified)", pi.X, py, Typo.Font(12f), Brand.Text);
        py += 20;
        var flags = $"cap {FormatCap(_app.ValInt("display", "frame_rate", 30))} · fg {_app.Val("graphics", "fg_backend")} · {_app.Val("graphics", "upscaler").ToUpperInvariant()} {Pretty(_app.Val("graphics", "upscaler_mode"))} · RR {(rr ? "on" : "off")}";
        Typo.Draw(g, Fit(g, flags, 11f, pi.Width), pi.X, py, Typo.Font(11f), Brand.Text3);
        var bY = pi.Bottom - 38;
        var bw = (pi.Width - 10) / 2f;
        Button(g, "gfx:reset", new RectangleF(pi.X, bY, bw, 38), "Reset to preset", "outline", "refresh", _app.CustomActive || _app.CustomTomlText is not null, () => _app.ResetCustom(), 11.5f);
        Button(g, "gfx:toml", new RectangleF(pi.X + bw + 10, bY, bw, 38), "Open TOML editor", "outline", "edit", true, () => { SetPage(Pages.Settings); OpenEditor(); }, 11.5f);
    }

    // =====================================================================================
    // PERFORMANCE
    // =====================================================================================
    private void DrawPerformance(Graphics g, RectangleF c)
    {
        var gap = 18f;
        var leftW = (c.Width - gap) * 0.54f;
        var rightW = c.Width - gap - leftW;
        var rx = c.X + leftW + gap;

        // ---------- left: frame pacing ----------
        var paceCard = new RectangleF(c.X, c.Y, leftW, 300);
        Ui.Card(g, paceCard, 14);
        var pi = RectangleF.Inflate(paceCard, -22, -18);
        CardHeader(g, pi, "Frame pacing", _app.CustomActive ? "CUSTOM" : "FIDELITY 30", _app.CustomActive ? Brand.Amber : Brand.Cyan);
        var y = pi.Y + 30;
        const float rowH = 46f;
        var cap = _app.ValInt("display", "frame_rate", 30);
        var capStr = cap is 30 or 60 or 144 or 0 ? cap.ToString() : "30";
        RowSegmented(g, new RectangleF(pi.X, y, pi.Width, rowH), "Frame rate cap", "30 fps holds a stable 16.6 ms frame time", ["30", "60", "144", "0"], capStr, "seg:frame_rate",
            v => _app.EditSetting("display", "frame_rate", CustomToml.Int(int.Parse(v, System.Globalization.CultureInfo.InvariantCulture))));
        y += rowH;
        var tearing = _app.ValBool("display", "no_tearing", true);
        ToggleRow(g, new RectangleF(pi.X, y, pi.Width, rowH), "Disable tearing", "Borderless flip model without tearing at the cap", "tg:display.no_tearing", tearing,
            () => _app.EditSetting("display", "no_tearing", CustomToml.Bool(!tearing)));
        y += rowH;
        var blur = _app.ValBool("graphics", "motion_blur", false);
        ToggleRow(g, new RectangleF(pi.X, y, pi.Width, rowH), "Motion blur", "Off keeps every frame readable and saves a pass", "tg:graphics.motion_blur", blur,
            () => _app.EditSetting("graphics", "motion_blur", CustomToml.Bool(!blur)));
        y += rowH;
        RowSegmented(g, new RectangleF(pi.X, y, pi.Width, rowH), "Memory mode", "Auto keeps large pages off on 16 GB", ["auto", "on", "off"], _app.Val("graphics", "low_memory"), "seg:low_memory",
            v => _app.EditSetting("graphics", "low_memory", CustomToml.Str(v)));
        y += rowH;
        var vram = _app.Val("graphics", "vram_limit");
        var vramStr = vram is "off" or "70" or "80" or "90" ? vram : "off";
        RowSegmented(g, new RectangleF(pi.X, y, pi.Width, rowH), "VRAM cap", "Off lets the engine manage the 8 GB", ["off", "70", "80", "90"], vramStr, "seg:vram_limit",
            v => _app.EditSetting("graphics", "vram_limit", CustomToml.Str(v)));

        // ---------- left: frame generation card ----------
        var fgY = paceCard.Bottom + gap;
        var fgCard = new RectangleF(c.X, fgY, leftW, Math.Max(150, c.Bottom - fgY));
        Ui.Card(g, fgCard, 14);
        var fi = RectangleF.Inflate(fgCard, -22, -18);
        CardHeader(g, fi, "Frame generation", "OFF BY DESIGN", Brand.Green);
        var fy = fi.Y + 32;
        var backend = _app.Val("graphics", "fg_backend");
        var mult = _app.Val("graphics", "fg_multiplier");
        Typo.Draw(g, "Backend", fi.X, fy, Typo.Font(11.5f), Brand.Text3);
        Typo.Draw(g, backend, fi.Right, fy, Typo.Font(11.5f, FontStyle.Bold), string.Equals(backend, "off", StringComparison.OrdinalIgnoreCase) ? Brand.Green : Brand.Amber, StringAlignment.Far, 180);
        fy += 22;
        Typo.Draw(g, "Multiplier", fi.X, fy, Typo.Font(11.5f), Brand.Text3);
        Typo.Draw(g, mult, fi.Right, fy, Typo.Font(11.5f, FontStyle.Bold), string.Equals(mult, "off", StringComparison.OrdinalIgnoreCase) ? Brand.Green : Brand.Amber, StringAlignment.Far, 180);
        fy += 28;
        Paragraph(g, "Fidelity 30 runs on real frames only: every one of the 30 frames per second is rendered, so there are no interpolated frames, no warping and no latency spikes. To experiment, edit graphics.fg_backend in the TOML editor - the engine's backends are dlss_streamline, dlss_ngx, fsr and xess.",
            fi.X, fy, fi.Width, 10.8f, Brand.Text3, 5, 3f);

        // ---------- right: live session ----------
        var liveCard = new RectangleF(rx, c.Y, rightW, 336);
        Ui.Card(g, liveCard, 14);
        var li = RectangleF.Inflate(liveCard, -22, -18);
        var running = _app.IsRunning;
        var det = _app.Detailed;
        CardHeader(g, li, "Live session", running ? (_app.BenchmarkActive ? "BENCHMARK" : "RUNNING") : "IDLE", running ? Brand.Green : Brand.Text3);
        var ly = li.Y + 30;
        if (running || det is not null)
        {
            var avg = det?.AvgFps;
            Typo.Draw(g, avg is { } a ? a.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "--", li.X, ly, Typo.Font(46f, FontStyle.Bold), Brand.Text);
            var aw = Typo.Width(g, avg is { } a2 ? a2.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "--", 46f, FontStyle.Bold);
            Typo.Draw(g, "fps real average", li.X + aw + 10, ly + 26, Typo.Font(12f), Brand.Text3);
            var elapsed = running ? _app.Elapsed : TimeSpan.FromSeconds(_app.Settings.LastRunSeconds ?? 0);
            Typo.Draw(g, Ui.FormatDuration(elapsed), li.Right, ly + 12, Typo.Font(14f, FontStyle.Bold), Brand.Cyan, StringAlignment.Far, 120);
            Typo.Draw(g, running ? "elapsed" : "last run", li.Right - 60, ly + 32, Typo.Font(10f), Brand.Text3);
            ly += 72;
            DrawSpark(g, new RectangleF(li.X, ly, li.Width, 82), det?.BlockFps, _app.ValInt("display", "frame_rate", 30), running);
            ly += 96;
            var cols = 4;
            var cw = li.Width / cols;
            var items = new (string, string)[]
            {
                ("1% LOW", det?.Low1PctFps is { } l1 ? l1.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "--"),
                ("0.1% LOW", det?.Low01PctFps is { } l01 ? l01.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "--"),
                ("WORST FRAME", det?.WorstMs is { } w ? w.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms" : "--"),
                ("FRAME GEN", det?.FrameGeneration ?? _app.Val("graphics", "fg_backend")),
            };
            for (var i = 0; i < cols; i++)
                Stat(g, new RectangleF(li.X + i * cw, ly, cw - 8, 42), items[i].Item1, items[i].Item2, i == 0 ? Brand.Cyan : Brand.Text, 15f);
            ly += 52;
            var summary = det is null ? "Waiting for the engine to write its frame-time blocks..."
                : $"{det.PlayFrames:N0} play frames in {det.PlayBlocks} blocks · {det.StartupFrames:N0} startup frames · {det.PlaySeconds:0.0} s of play";
            Typo.Draw(g, Fit(g, summary, 10.5f, li.Width), li.X, ly, Typo.Font(10.5f), Brand.Text3);
        }
        else
        {
            Typo.Draw(g, "No session yet.", li.X, ly + 6, Typo.Font(16f, FontStyle.Bold), Brand.Text2);
            Paragraph(g, "Start the game from Home and this panel fills with real frame times: average fps, 1% and 0.1% lows, the worst frame and a block-by-block timeline.",
                li.X, ly + 34, li.Width, 11.5f, Brand.Text3, 3, 3f);
        }

        // ---------- right: benchmark ----------
        var benchCard = new RectangleF(rx, liveCard.Bottom + gap, rightW, Math.Max(180, c.Bottom - liveCard.Bottom - gap));
        Ui.Card(g, benchCard, 14);
        var bi = RectangleF.Inflate(benchCard, -22, -18);
        CardHeader(g, bi, "Benchmark capture", _app.BenchmarkActive ? "CAPTURING" : "READY", _app.BenchmarkActive ? Brand.Amber : Brand.Text3);
        var by = bi.Y + 32;
        Paragraph(g, "Runs the active picture uncapped for a fixed window, closes the game by itself and records the real average, 1% low, 0.1% low and worst frame from the engine's own frame-time file.",
            bi.X, by, bi.Width, 10.8f, Brand.Text3, 3, 2.5f);
        by += 56;
        Typo.Draw(g, "Duration", bi.X, by + 8, Typo.Font(12f), Brand.Text);
        var segW = Math.Min(220f, bi.Width * 0.5f);
        var curDur = _app.Settings.BenchmarkSeconds + "s";
        Segmented(g, new RectangleF(bi.Right - segW, by, segW, 30), "seg:bench-dur", ["30s", "60s", "120s"], curDur,
            v => _app.SetBenchmarkSeconds(int.Parse(v.TrimEnd('s'), System.Globalization.CultureInfo.InvariantCulture)), !running && !_app.Busy, 11f);
        by += 44;
        var bw = Math.Min(240f, bi.Width * 0.6f);
        if (_app.BenchmarkActive)
            Button(g, "perf:bench-stop", new RectangleF(bi.X, by, bw, 44), "Stop benchmark", "danger", "stop", !_app.Busy, () => _ = _app.StopAsync(), 12.5f);
        else
            Button(g, "perf:bench-run", new RectangleF(bi.X, by, bw, 44), _app.IsRunning ? "Game is running" : "Run benchmark", "primary", "performance", !_app.IsRunning && !_app.Busy, () => _ = _app.StartBenchmarkAsync(), 12.5f);
        by += 58;
        var lastLine = _app.Settings.LastBenchmarkUtc is { } stamp
            ? $"Last capture: {DateTime.Parse(stamp, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind).ToLocalTime():yyyy-MM-dd HH:mm}"
            : "No benchmark capture recorded yet.";
        Typo.Draw(g, lastLine, bi.X, by, Typo.Font(10.5f), Brand.Text3);
        by += 20;
        var benchText = _app.BenchmarkSummary ?? (_app.Settings.LastBenchmarkUtc is not null && _app.Settings.LastAvgFps is { } la
            ? $"avg {la:0.0} fps · 1% low {_app.Settings.LastLow1PctFps:0.0} fps"
            : string.Empty);
        if (benchText.Length > 0)
            Paragraph(g, benchText, bi.X, by, bi.Width, 11.5f, Brand.Cyan, 3, 3f);
    }
}

