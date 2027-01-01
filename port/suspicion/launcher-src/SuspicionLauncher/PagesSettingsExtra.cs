using System.Globalization;

namespace Suspicion.Launcher;

// Controls, Overlay, Options and Presets pages.
internal sealed partial class ShellView
{
    private static string ExtraKeyLabel(string key)
    {
        var text = key.Replace('_', ' ');
        return text.Length > 0 ? char.ToUpperInvariant(text[0]) + text[1..] : text;
    }

    // =====================================================================================
    // CONTROLS
    // =====================================================================================
    private void DrawControls(Graphics g, RectangleF c)
    {
        var gap = 18f;
        var leftW = (c.Width - gap) * 0.46f;
        var rightW = c.Width - gap - leftW;
        var rx = c.X + leftW + gap;
        const float rowH = 44f;

        // ---------- left: input & prompts ----------
        var inCard = new RectangleF(c.X, c.Y, leftW, 374);
        Ui.Card(g, inCard, 14);
        var ii = RectangleF.Inflate(inCard, -22, -18);
        CardHeader(g, ii, "Input & prompts", _app.CustomActive ? "CUSTOM" : "PRESET", _app.CustomActive ? Brand.Amber : Brand.Cyan);
        var y = ii.Y + 30;
        var preset = new[] { "default", "classic", "vodka" };
        RowSegmented(g, new RectangleF(ii.X, y, ii.Width, rowH), "Keyboard & mouse preset", "Vodka matches Fidelity 30", preset,
            ExtraPick("controls", "preset", preset, "vodka"), "seg:controls.preset",
            v => _app.EditSetting("controls", "preset", CustomToml.Str(v)));
        y += rowH;
        var prompts = new[] { "auto", "xbox", "playstation", "steam", "keys" };
        RowSegmented(g, new RectangleF(ii.X, y, ii.Width, rowH), "Button prompts", "Keys draws keyboard glyphs", prompts,
            ExtraPick("controls", "prompts", prompts, "keys"), "seg:controls.prompts",
            v => _app.EditSetting("controls", "prompts", CustomToml.Str(v)));
        y += rowH;
        var sens = new[] { "0.5", "0.75", "1.0", "1.25", "1.5" };
        RowSegmented(g, new RectangleF(ii.X, y, ii.Width, rowH), "Camera sensitivity", "Mouse and right-stick multiplier", sens,
            ExtraPick("controls", "sensitivity", sens, "1.0"), "seg:controls.sensitivity",
            v => _app.EditSetting("controls", "sensitivity", v));
        y += rowH;
        var inv = _app.ValBool("controls", "invert_y");
        ToggleRow(g, new RectangleF(ii.X, y, ii.Width, rowH), "Invert Y axis", "Flips vertical camera look", "tg:controls.invert_y", inv,
            () => _app.EditSetting("controls", "invert_y", CustomToml.Bool(!inv)));
        y += rowH;
        var kbd = _app.ValBool("controls", "keyboard_driving", true);
        ToggleRow(g, new RectangleF(ii.X, y, ii.Width, rowH), "Keyboard driving", "Steer vehicles with the keyboard", "tg:controls.keyboard_driving", kbd,
            () => _app.EditSetting("controls", "keyboard_driving", CustomToml.Bool(!kbd)));
        y += rowH;
        var winv = _app.ValBool("controls", "wheel_invert");
        ToggleRow(g, new RectangleF(ii.X, y, ii.Width, rowH), "Wheel invert", "Invert steering wheel input on supported wheels", "tg:controls.wheel_invert", winv,
            () => _app.EditSetting("controls", "wheel_invert", CustomToml.Bool(!winv)));
        y += rowH;
        var vac = _app.ValBool("controls", "vehicle_auto_center", true);
        ToggleRow(g, new RectangleF(ii.X, y, ii.Width, rowH), "Vehicle auto-center", "Camera re-centres behind vehicles automatically", "tg:controls.vehicle_auto_center", vac,
            () => _app.EditSetting("controls", "vehicle_auto_center", CustomToml.Bool(!vac)));

        // ---------- left: more input ----------
        var moreY = inCard.Bottom + gap;
        var moreCard = new RectangleF(c.X, moreY, leftW, 286);
        Ui.Card(g, moreCard, 14);
        var mi = RectangleF.Inflate(moreCard, -22, -18);
        CardHeader(g, mi, "Devices & accessibility", "RESTART TO APPLY", Brand.Text3);
        y = mi.Y + 30;
        var kbm = _app.ValBool("controls", "kbm_enabled", true);
        ToggleRow(g, new RectangleF(mi.X, y, mi.Width, rowH), "Keyboard and mouse", "Master switch for KBM input", "tg:controls.kbm_enabled", kbm,
            () => _app.EditSetting("controls", "kbm_enabled", CustomToml.Bool(!kbm)));
        y += rowH;
        var mixed = _app.ValBool("controls", "mixed_input", true);
        ToggleRow(g, new RectangleF(mi.X, y, mi.Width, rowH), "Mixed input", "Accept pad and KBM input at the same time", "tg:controls.mixed_input", mixed,
            () => _app.EditSetting("controls", "mixed_input", CustomToml.Bool(!mixed)));
        y += rowH;
        var fp = _app.ValBool("controls", "first_person");
        ToggleRow(g, new RectangleF(mi.X, y, mi.Width, rowH), "First person", "First-person camera by default", "tg:controls.first_person", fp,
            () => _app.EditSetting("controls", "first_person", CustomToml.Bool(!fp)));
        y += rowH;
        var hapt = _app.ValBool("controls", "ds_haptics", true);
        ToggleRow(g, new RectangleF(mi.X, y, mi.Width, rowH), "DualSense haptics", "Haptic feedback on DualSense controllers", "tg:controls.ds_haptics", hapt,
            () => _app.EditSetting("controls", "ds_haptics", CustomToml.Bool(!hapt)));
        y += rowH;
        var trig = _app.ValBool("controls", "ds_triggers", true);
        ToggleRow(g, new RectangleF(mi.X, y, mi.Width, rowH), "Adaptive triggers", "DualSense adaptive trigger resistance", "tg:controls.ds_triggers", trig,
            () => _app.EditSetting("controls", "ds_triggers", CustomToml.Bool(!trig)));

        // ---------- right: bindings grid ----------
        var bindCard = new RectangleF(rx, c.Y, rightW, c.Height);
        Ui.Card(g, bindCard, 14);
        var bi = RectangleF.Inflate(bindCard, -22, -18);
        var bindings = CustomToml.ReadSection(_app.EffectiveToml, "controls.bindings").ToList();
        CardHeader(g, bi, "Key bindings", bindings.Count == 0 ? "NONE" : $"{bindings.Count} ACTIONS", bindings.Count == 0 ? Brand.Text3 : Brand.Cyan);
        Typo.Draw(g, "[controls.bindings] in the active profile - edit in the TOML editor", bi.X, bi.Y + 28, Typo.Font(10f), Brand.Text3);
        var gy = bi.Y + 50;
        if (bindings.Count == 0)
        {
            Typo.Draw(g, "No key bindings section in this profile.", bi.X, gy + 4, Typo.Font(12.5f, FontStyle.Bold), Brand.Text2);
        }
        else
        {
            const int cols = 2;
            var colW = bi.Width / cols;
            var perCol = (bindings.Count + cols - 1) / cols;
            const float rh = 25f;
            var maxRows = Math.Max(1, (int)((bi.Bottom - 46 - gy) / rh));
            perCol = Math.Min(perCol, maxRows);
            for (var i = 0; i < bindings.Count && i < perCol * cols; i++)
            {
                var col = i / perCol;
                var row = i % perCol;
                var (key, value) = bindings[i];
                var x = bi.X + col * colW;
                var ry = gy + row * rh;
                if (row % 2 == 1)
                    Ui.FillRound(g, new RectangleF(x, ry, colW - 10, rh - 2), 5, Brand.Alpha(Brand.Overlay, 0.35f));
                Typo.Draw(g, Fit(g, ExtraKeyLabel(key), 10.8f, colW * 0.44f), x + 6, ry + 4, Typo.Font(10.8f), Brand.Text2);
                Typo.Draw(g, Fit(g, value.Replace(", ", " · "), 10.5f, colW * 0.5f, FontStyle.Bold, Typo.Mono), x + colW - 14, ry + 4, Typo.Font(10.5f, FontStyle.Bold, Typo.Mono), Brand.Cyan, StringAlignment.Far, colW * 0.5f);
            }
            if (bindings.Count > perCol * cols)
                Typo.Draw(g, $"{bindings.Count - perCol * cols} more bindings in the file", bi.X + 4, bi.Bottom - 60, Typo.Font(10f), Brand.Text3);
        }
        var bw = (bi.Width - 10) / 2f;
        Button(g, "controls:toml", new RectangleF(bi.X, bi.Bottom - 38, bw, 38), "Open TOML editor", "outline", "edit", true, OpenEditor, 11.5f);
        Button(g, "controls:reset", new RectangleF(bi.X + bw + 10, bi.Bottom - 38, bw, 38), "Reset to preset", "ghost", "refresh", _app.CustomActive || _app.CustomTomlText is not null, () => _app.ResetCustom(), 11.5f);
    }

    // =====================================================================================
    // OVERLAY
    // =====================================================================================
    private void DrawOverlay(Graphics g, RectangleF c)
    {
        var gap = 18f;
        var leftW = (c.Width - gap) * 0.56f;
        var rightW = c.Width - gap - leftW;
        var rx = c.X + leftW + gap;
        const float rowH = 44f;

        // ---------- left: overlay & HUD ----------
        var ovCard = new RectangleF(c.X, c.Y, leftW, 418);
        Ui.Card(g, ovCard, 14);
        var oi = RectangleF.Inflate(ovCard, -22, -18);
        CardHeader(g, oi, "In-game overlay & HUD", _app.CustomActive ? "CUSTOM" : "PRESET", _app.CustomActive ? Brand.Amber : Brand.Cyan);
        var y = oi.Y + 30;
        var perf = new[] { "off", "mini", "medium" };
        RowSegmented(g, new RectangleF(oi.X, y, oi.Width, rowH), "Performance HUD (F9)", "Mini is the compact FPS monitor; Medium adds rows", perf,
            ExtraPick("ui", "perf_overlay", perf, "mini"), "seg:ui.perf_overlay",
            v => _app.EditSetting("ui", "perf_overlay", CustomToml.Str(v)));
        y += rowH;
        var style = new[] { "modern", "classic" };
        RowSegmented(g, new RectangleF(oi.X, y, oi.Width, rowH), "Monitor style", "Modern draws the ion-accent panel; Classic is the compact strip", style,
            ExtraPick("ui", "perf_overlay_style", style, "modern"), "seg:ui.perf_overlay_style",
            v => _app.EditSetting("ui", "perf_overlay_style", CustomToml.Str(v)));
        y += rowH;
        var corner = new[] { "top-left", "top-center", "top-right", "bottom-left", "bottom-right" };
        RowSegmented(g, new RectangleF(oi.X, y, oi.Width, rowH), "HUD corner", "Where the performance panel anchors on screen", corner,
            ExtraPick("ui", "panel_corner", corner, "top-right"), "seg:ui.panel_corner",
            v => _app.EditSetting("ui", "panel_corner", CustomToml.Str(v)));
        y += rowH;
        var specs = _app.ValBool("ui", "hud_specs");
        ToggleRow(g, new RectangleF(oi.X, y, oi.Width, rowH), "HUD hardware specs", "Shows GPU, CPU and RAM beside the HUD stats", "tg:ui.hud_specs", specs,
            () => _app.EditSetting("ui", "hud_specs", CustomToml.Bool(!specs)));
        y += rowH;
        var toast = _app.ValBool("ui", "shader_toast", true);
        ToggleRow(g, new RectangleF(oi.X, y, oi.Width, rowH), "Shader notifications", "Toast when shaders compile or pipelines are created", "tg:ui.shader_toast", toast,
            () => _app.EditSetting("ui", "shader_toast", CustomToml.Bool(!toast)));
        y += rowH;
        var motion = _app.ValBool("ui", "reduce_motion");
        ToggleRow(g, new RectangleF(oi.X, y, oi.Width, rowH), "Reduce motion", "Cuts menu and overlay transitions", "tg:ui.reduce_motion", motion,
            () => _app.EditSetting("ui", "reduce_motion", CustomToml.Bool(!motion)));
        y += rowH;
        var boot = _app.ValBool("ui", "boot_hint", true);
        ToggleRow(g, new RectangleF(oi.X, y, oi.Width, rowH), "Startup shortcut hint", "Shows the overlay shortcut once at launch", "tg:ui.boot_hint", boot,
            () => _app.EditSetting("ui", "boot_hint", CustomToml.Bool(!boot)));
        y += rowH;
        var chord = _app.ValBool("ui", "pad_chord", true);
        ToggleRow(g, new RectangleF(oi.X, y, oi.Width, rowH), "Controller overlay shortcut", "Hold the pad chord to toggle the performance HUD", "tg:ui.pad_chord", chord,
            () => _app.EditSetting("ui", "pad_chord", CustomToml.Bool(!chord)));

        // ---------- left: achievements & language ----------
        var langY = ovCard.Bottom + gap;
        var langCard = new RectangleF(c.X, langY, leftW, Math.Max(150, c.Bottom - langY));
        Ui.Card(g, langCard, 14);
        var li = RectangleF.Inflate(langCard, -22, -18);
        CardHeader(g, li, "Progress & language");
        y = li.Y + 30;
        var ach = _app.ValBool("achievements", "enabled", true);
        ToggleRow(g, new RectangleF(li.X, y, li.Width, rowH), "Achievements enabled", "Records progress into achievements.json in the title data folder", "tg:achievements.enabled", ach,
            () => _app.EditSetting("achievements", "enabled", CustomToml.Bool(!ach)));
        y += rowH;
        var langNow = _app.Val("ui", "language");
        if (langNow.Length == 0)
            langNow = "default";
        var langA = new[] { "default", "en", "de", "fr", "pl", "tr" };
        var langB = new[] { "zh-CN", "zh-TW", "es", "pt-BR", "ru" };
        var langCurrent = langA.Contains(langNow) ? langNow : langB.Contains(langNow) ? langNow : "default";
        // A second-half value is shown only on the second row; the first row stays unselected rather than faking "default".
        var firstRow = langA.Contains(langCurrent) ? langCurrent : string.Empty;
        RowSegmented(g, new RectangleF(li.X, y, li.Width, rowH), "Language", "Default follows the system locale", langA, firstRow, "seg:ui.language.a",
            v => _app.EditSetting("ui", "language", CustomToml.Str(v)));
        y += rowH;
        RowSegmented(g, new RectangleF(li.X, y, li.Width, rowH), "", "The Suspicion VI fork carries the rebrand in ten locales", langB, langB.Contains(langCurrent) ? langCurrent : string.Empty, "seg:ui.language.b",
            v => _app.EditSetting("ui", "language", CustomToml.Str(v)));
        y += rowH + 2;
        if (li.Bottom - y > 16)
            Paragraph(g, "Language applies to in-game strings after the title reloads its text tables. The Suspicion VI rebrand covers all ten locales listed in the registry.",
                li.X, y, li.Width, 10.2f, Brand.Text3, 2, 2.3f);

        // ---------- right: layout preview ----------
        var prevCard = new RectangleF(rx, c.Y, rightW, 330);
        Ui.Card(g, prevCard, 14);
        var pi = RectangleF.Inflate(prevCard, -22, -18);
        CardHeader(g, pi, "Layout preview", perf[Math.Max(0, Array.IndexOf(perf, ExtraPick("ui", "perf_overlay", perf, "mini")))].ToUpperInvariant(), Brand.Cyan);
        var screenW = Math.Min(pi.Width - 8, 330f);
        var screenH = screenW * 9f / 16f;
        var sx = pi.X + (pi.Width - screenW) / 2f;
        var sy = pi.Y + 36;
        var screen = new RectangleF(sx, sy, screenW, screenH);
        Ui.FillRound(g, screen, 10, Brand.Void);
        Ui.StrokeRound(g, screen, 10, Brand.Line, 1.4f);
        // faint horizon lines so the screen reads as a frame, not a box
        using (var pen = new Pen(Brand.Alpha(Brand.Line, 0.6f), 1f))
        {
            g.DrawLine(pen, screen.X + 14, screen.Y + screen.Height * 0.62f, screen.Right - 14, screen.Y + screen.Height * 0.62f);
            g.DrawLine(pen, screen.X + screen.Width * 0.34f, screen.Y + 12, screen.X + screen.Width * 0.34f, screen.Y + screen.Height * 0.62f);
            g.DrawLine(pen, screen.X + screen.Width * 0.66f, screen.Y + 12, screen.X + screen.Width * 0.66f, screen.Y + screen.Height * 0.62f);
        }
        var perfNow = ExtraPick("ui", "perf_overlay", perf, "mini");
        if (perfNow != "off")
        {
            var hudW = perfNow == "medium" ? 118f : 92f;
            var hudH = perfNow == "medium" ? 62f : 34f;
            var cornerNow = ExtraPick("ui", "panel_corner", corner, "top-right");
            var hx = cornerNow.EndsWith("left", StringComparison.Ordinal) ? screen.X + 12 : cornerNow.StartsWith("top-center", StringComparison.Ordinal) ? screen.X + (screen.Width - hudW) / 2f : screen.Right - hudW - 12;
            var hy = cornerNow.StartsWith("bottom", StringComparison.Ordinal) ? screen.Bottom - hudH - 12 : screen.Y + 12;
            var hud = new RectangleF(hx, hy, hudW, hudH);
            Ui.FillRound(g, hud, 6, Brand.Alpha(Brand.Raised, 0.92f));
            Ui.StrokeRound(g, hud, 6, Brand.Alpha(Brand.Cyan, 0.6f), 1f);
            Typo.Draw(g, "30 FPS", hx + 8, hy + 5, Typo.Font(10.5f, FontStyle.Bold), Brand.Cyan);
            Typo.Draw(g, "16.6 ms", hx + 8, hy + 19, Typo.Font(8.4f), Brand.Text2);
            if (perfNow == "medium")
            {
                Typo.Draw(g, "GPU 62%  4.9 GB", hx + 8, hy + 33, Typo.Font(8.2f), Brand.Text3);
                Typo.Draw(g, "CPU 41%", hx + 8, hy + 45, Typo.Font(8.2f), Brand.Text3);
            }
            if (specs)
                Typo.Draw(g, "RTX 5060 · Ultra 5 225F", hx + 8, hy + hudH - 13, Typo.Font(7.4f), Brand.Lavender);
        }
        else
        {
            Typo.Draw(g, "HUD hidden", screen.X, screen.Y + screen.Height / 2f - 8, Typo.Font(12f, FontStyle.Bold), Brand.Muted, StringAlignment.Center, screen.Width);
        }
        var capY = screen.Bottom + 12;
        Typo.Draw(g, Fit(g, $"Corner: {corner[Array.IndexOf(corner, ExtraPick("ui", "panel_corner", corner, "top-right"))]} · style {ExtraPick("ui", "perf_overlay_style", style, "modern")}", 10.5f, pi.Width), pi.X + 2, capY, Typo.Font(10.5f), Brand.Text3);
        Typo.Draw(g, "Schematic only - the real HUD is drawn by the engine overlay", pi.X + 2, capY + 17, Typo.Font(9.8f), Brand.Muted);

        // ---------- right: crisp overlay notes ----------
        var noteY = prevCard.Bottom + gap;
        var noteCard = new RectangleF(rx, noteY, rightW, Math.Max(150, c.Bottom - noteY));
        Ui.Card(g, noteCard, 14);
        var ni = RectangleF.Inflate(noteCard, -22, -18);
        CardHeader(g, ni, "Keeping the overlay crisp", "PIXELATION FIX", Brand.Lavender);
        var ny = ni.Y + 32;
        var notes = new (string Title, string Body, Color Accent)[]
        {
            ("Full-resolution UI", "Set HUD & UI resolution to Off on Display. Half-resolution UI is what makes the F10 menu, F9 monitor and shader toasts look blocky.", Brand.Cyan),
            ("Native render, not stretched", "The overlay draws in output pixels after upscaling, so DLSS Quality scales the 3D image without softening menu text.", Brand.Green),
            ("Motion & toasts", "Reduce motion keeps panels still; shader notifications can be switched off here if the toast stack gets noisy during first-time compilation.", Brand.Lavender),
        };
        foreach (var (title, body, accent) in notes)
        {
            using (var dot = new SolidBrush(accent))
                g.FillEllipse(dot, ni.X + 2, ny + 5, 7, 7);
            Typo.Draw(g, title, ni.X + 18, ny, Typo.Font(11.5f, FontStyle.Bold), Brand.Text);
            Paragraph(g, body, ni.X + 18, ny + 17, ni.Width - 18, 10.3f, Brand.Text3, 3, 2.3f);
            ny += 64;
        }
        var bw = (ni.Width - 10) / 2f;
        Button(g, "ov:display", new RectangleF(ni.X, ni.Bottom - 38, bw, 38), "Open Display settings", "outline", "graphics", true, () => SetPage(Pages.Display), 11f);
        Button(g, "ov:toml", new RectangleF(ni.X + bw + 10, ni.Bottom - 38, bw, 38), "Open TOML editor", "ghost", "edit", true, OpenEditor, 11f);
    }

    // =====================================================================================
    // OPTIONS
    // =====================================================================================
    private void DrawOptions(Graphics g, RectangleF c)
    {
        var gap = 18f;
        var leftW = (c.Width - gap) * 0.52f;
        var rightW = c.Width - gap - leftW;
        var rx = c.X + leftW + gap;
        const float rowH = 44f;

        // ---------- left: add-ons & world fixes ----------
        var addCard = new RectangleF(c.X, c.Y, leftW, 286);
        Ui.Card(g, addCard, 14);
        var ai = RectangleF.Inflate(addCard, -22, -18);
        CardHeader(g, ai, "Add-ons & world fixes", _app.CustomActive ? "CUSTOM" : "PRESET", _app.CustomActive ? Brand.Amber : Brand.Cyan);
        var y = ai.Y + 30;
        var ue = _app.ValBool("addons", "ultimate_edition", true);
        ToggleRow(g, new RectangleF(ai.X, y, ai.Width, rowH), "Ultimate Edition", "Unlocks Ultimate Edition content flags", "tg:addons.ultimate_edition", ue,
            () => _app.EditSetting("addons", "ultimate_edition", CustomToml.Bool(!ue)));
        y += rowH;
        var vc = _app.ValBool("addons", "vice_city_pack", true);
        ToggleRow(g, new RectangleF(ai.X, y, ai.Width, rowH), "Vice City Pack", "Enables the Vice City Pack add-on flags", "tg:addons.vice_city_pack", vc,
            () => _app.EditSetting("addons", "vice_city_pack", CustomToml.Bool(!vc)));
        y += rowH;
        var wf = _app.ValBool("graphics", "weather_fix", true);
        ToggleRow(g, new RectangleF(ai.X, y, ai.Width, rowH), "Weather fix", "Smooths weather state transitions", "tg:options.weather_fix", wf,
            () => _app.EditSetting("graphics", "weather_fix", CustomToml.Bool(!wf)));
        y += rowH;
        var rf = _app.ValBool("graphics", "rain_fix", true);
        ToggleRow(g, new RectangleF(ai.X, y, ai.Width, rowH), "Rain fix", "Corrects wet-surface response in rain", "tg:options.rain_fix", rf,
            () => _app.EditSetting("graphics", "rain_fix", CustomToml.Bool(!rf)));
        y += rowH;
        var wd = _app.ValBool("graphics", "water_disturber_order", true);
        ToggleRow(g, new RectangleF(ai.X, y, ai.Width, rowH), "Water disturber order", "Keeps ripple and wake disturbers in order", "tg:options.water_disturber_order", wd,
            () => _app.EditSetting("graphics", "water_disturber_order", CustomToml.Bool(!wd)));

        // ---------- left: shadows & draw quality ----------
        var rawY = addCard.Bottom + gap;
        var rawCard = new RectangleF(c.X, rawY, leftW, Math.Max(200, c.Bottom - rawY));
        Ui.Card(g, rawCard, 14);
        var ri = RectangleF.Inflate(rawCard, -22, -18);
        CardHeader(g, ri, "Shadows & shading switches", "RASTER PATH", Brand.Lavender);
        y = ri.Y + 30;
        var switche = new (string Section, string Key, string Label, string Hint, bool Fallback)[]
        {
            ("raw_block", "rt_lod_light_shadows", "Ray-traced light shadows on LODs", "Keeps distant lights casting ray-traced shadows", true),
            ("raw_block", "rt_dynamic_shadows", "Ray-traced dynamic shadows", "Vehicles and characters cast ray-traced shadows", true),
            ("raw_block", "shadow_alpha_tinted_shadows", "Tinted alpha shadows", "Coloured see-through shadows from glass and foliage", true),
            ("raw_block", "vrs_enabled", "Variable-rate shading", "Off keeps text and edge pixels at full rate", false),
            ("raw_block", "volumetrics_raymarch_resolution_unclamped", "Full-resolution volumetrics", "Unclamped march - heavy in fog and at night on 8 GB", false),
        };
        foreach (var (section, key, label, hint, fallback) in switche)
        {
            if (y + rowH > ri.Bottom)
                break;
            var on = _app.ValBool(section, key, fallback);
            var k = key;
            var s = section;
            ToggleRow(g, new RectangleF(ri.X, y, ri.Width, rowH), label, hint, "tg:raw." + key, on,
                () => _app.EditSetting(s, k, CustomToml.Bool(!on)));
            y += rowH;
        }

        // ---------- right: raw block (rest) & console ----------
        var r2Card = new RectangleF(rx, c.Y, rightW, 286);
        Ui.Card(g, r2Card, 14);
        var r2 = RectangleF.Inflate(r2Card, -22, -18);
        CardHeader(g, r2, "More raw-block switches", "RESTART TO APPLY", Brand.Text3);
        y = r2.Y + 30;
        var more = new (string Key, string Label, string Hint, bool Fallback)[]
        {
            ("damage_models_enabled", "Damage models", "Deformation and damage meshes stay enabled", true),
            ("shadow_particle_shadows", "Particle shadows", "Smoke and particles cast shadows", true),
            ("shadow_grass_shadows", "Grass shadows", "Foliage and grass cast shadows", true),
        };
        foreach (var (key, label, hint, fallback) in more)
        {
            var on = _app.ValBool("raw_block", key, fallback);
            var k = key;
            ToggleRow(g, new RectangleF(r2.X, y, r2.Width, rowH), label, hint, "tg:raw." + key, on,
                () => _app.EditSetting("raw_block", k, CustomToml.Bool(!on)));
            y += rowH;
        }
        var console = new[] { "series-x", "series-s" };
        RowSegmented(g, new RectangleF(r2.X, y, r2.Width, rowH), "Console base profile", "Console target the profile emulates; restart required", console,
            ExtraPick("meta", "console", new[] { "series-x", "series-s", "ps5-pro" }, "series-x") is var c0 && console.Contains(c0) ? c0 : "series-x", "seg:meta.console",
            v => _app.EditSetting("meta", "console", CustomToml.Str(v)));

        // ---------- right: notes ----------
        var noteY = r2Card.Bottom + gap;
        var noteCard = new RectangleF(rx, noteY, rightW, Math.Max(150, c.Bottom - noteY));
        Ui.Card(g, noteCard, 14);
        var ni = RectangleF.Inflate(noteCard, -22, -18);
        CardHeader(g, ni, "About these switches", "HONEST NOTES", Brand.Amber);
        var ny = ni.Y + 32;
        var notes = new (string Title, string Body, Color Accent)[]
        {
            ("Raw block keys", "Switches marked RAW live under [raw_block]. Fidelity 30 already carries the tuned values; flipping one here appends the key to custom.toml and leaves the preset untouched.", Brand.Cyan),
            ("Restart required", "Console profile, ray-traced shadow switches and water disturber order are read when the engine starts. Restart the game to apply them.", Brand.Lavender),
            ("Reset any time", "Reset to preset drops custom.toml and returns to the untouched " + _app.CurrentPreset.Id + " profile.", Brand.Green),
        };
        foreach (var (title, body, accent) in notes)
        {
            using (var dot = new SolidBrush(accent))
                g.FillEllipse(dot, ni.X + 2, ny + 5, 7, 7);
            Typo.Draw(g, title, ni.X + 18, ny, Typo.Font(11.5f, FontStyle.Bold), Brand.Text);
            Paragraph(g, body, ni.X + 18, ny + 17, ni.Width - 18, 10.3f, Brand.Text3, 3, 2.3f);
            ny += 66;
        }
        var bw = (ni.Width - 10) / 2f;
        Button(g, "opt:toml", new RectangleF(ni.X, ni.Bottom - 38, bw, 38), "Open TOML editor", "outline", "edit", true, OpenEditor, 11.5f);
        Button(g, "opt:reset", new RectangleF(ni.X + bw + 10, ni.Bottom - 38, bw, 38), "Reset to preset", "ghost", "refresh", _app.CustomActive || _app.CustomTomlText is not null, () => _app.ResetCustom(), 11.5f);
    }

    // =====================================================================================
    // PRESETS
    // =====================================================================================
    private void DrawPresets(Graphics g, RectangleF c)
    {
        var gap = 18f;
        var leftW = (c.Width - gap) * 0.55f;
        var rightW = c.Width - gap - leftW;
        var rx = c.X + leftW + gap;

        // ---------- left: built-in profiles ----------
        var presets = PresetCatalog.All;
        const float cardH = 118f;
        var listH = 30 + presets.Count * (cardH + 10) + 14;
        var listCard = new RectangleF(c.X, c.Y, leftW, listH);
        Ui.Card(g, listCard, 14);
        var li = RectangleF.Inflate(listCard, -22, -18);
        CardHeader(g, li, "Built-in profiles", _app.CustomActive ? "CUSTOM ACTIVE" : _app.CurrentPreset.Id.ToUpperInvariant(), _app.CustomActive ? Brand.Amber : Brand.Cyan);
        var y = li.Y + 30;
        foreach (var preset in presets)
        {
            var selected = string.Equals(_app.Settings.Preset, preset.Id, StringComparison.OrdinalIgnoreCase);
            var r = new RectangleF(li.X, y, li.Width, cardH);
            var id = "preset:" + preset.Id;
            var glow = Glow(id);
            Ui.FillRound(g, r, 12, selected ? Brand.Overlay : Brand.Mix(Brand.Base, Brand.Hover, glow * 0.7f));
            Ui.StrokeRound(g, r, 12, selected ? Brand.Alpha(Brand.Cyan, 0.6f) : Brand.Mix(Brand.Line, Brand.Alpha(Brand.Cyan, 0.4f), glow), 1f);
            Typo.Draw(g, preset.Name.Split(" - ")[0], r.X + 16, r.Y + 10, Typo.Font(14.5f, FontStyle.Bold), Brand.Text);
            var tag = preset.Id == PresetCatalog.UncappedId ? "DIAGNOSTIC" : "TARGET";
            var tagColor = preset.Id == PresetCatalog.UncappedId ? Brand.Amber : Brand.Cyan;
            var tw = Ui.PillWidth(g, tag, 8.6f, 7f);
            Ui.Pill(g, r.Right - 16 - tw, r.Y + 11, tag, tagColor, Brand.Alpha(tagColor, 0.12f), 8.6f, 7f, 18f);
            Paragraph(g, preset.Summary, r.X + 16, r.Y + 35, r.Width - 32, 10.4f, Brand.Text3, 3, 2.2f);
            if (selected)
            {
                Brand.DrawGlyph(g, "check", new RectangleF(r.X + 16, r.Bottom - 24, 13, 13), Brand.Cyan, 1.6f);
                Typo.Draw(g, _app.CustomActive ? "Base preset for the active custom profile" : "Active profile", r.X + 34, r.Bottom - 25, Typo.Font(10.2f, FontStyle.Bold), Brand.Cyan);
            }
            else
            {
                Typo.Draw(g, "Click to activate", r.X + 16, r.Bottom - 25, Typo.Font(10.2f), Brand.Text3);
            }
            Hit(id, r, () => _app.SetPreset(preset.Id));
            y += cardH + 10;
        }

        // ---------- left: active profile ----------
        var actY = listCard.Bottom + gap;
        var actCard = new RectangleF(c.X, actY, leftW, Math.Max(180, c.Bottom - actY));
        Ui.Card(g, actCard, 14, accent: true);
        var ai = RectangleF.Inflate(actCard, -22, -18);
        CardHeader(g, ai, "Active profile", _app.CustomActive ? "config\\custom.toml" : _app.CurrentPreset.Id + ".toml", _app.CustomActive ? Brand.Amber : Brand.Green);
        var ay = ai.Y + 32;
        var rows = new (string Label, string Value)[]
        {
            ("Base preset", _app.CurrentPreset.Id),
            ("Frame cap", FormatCap(_app.ValInt("display", "frame_rate", 30))),
            ("Frame generation", _app.Val("graphics", "fg_backend") + " / " + _app.Val("graphics", "fg_multiplier")),
            ("Upscaler", _app.Val("graphics", "upscaler").ToUpperInvariant() + " " + Pretty(_app.Val("graphics", "upscaler_mode"))),
            ("Ray tracing", Pretty(_app.Val("graphics", "rt_ultra")) + " · RR " + (_app.ValBool("graphics", "ray_reconstruction") ? "on" : "off")),
            ("Hair tile shadows", _app.ValBool("graphics", "hair_tile_shadows", true) ? "on" : "off"),
            ("HUD & UI resolution", _app.Val("graphics", "ui_half") is "off" ? "off (full resolution)" : "default"),
            ("Latency mode", Pretty(_app.Val("graphics", "latency_mode"))),
        };
        foreach (var (label, value) in rows)
        {
            if (ay + 22 > ai.Bottom - 46)
                break;
            ExtraKV(g, new RectangleF(ai.X, ay, ai.Width, 22), label, value);
            ay += 22;
        }
        var bw = (ai.Width - 10) / 2f;
        Button(g, "presets:toml", new RectangleF(ai.X, ai.Bottom - 38, bw, 38), "Open TOML editor", "outline", "edit", true, OpenEditor, 11.5f);
        Button(g, "presets:reset", new RectangleF(ai.X + bw + 10, ai.Bottom - 38, bw, 38), "Reset to preset", "ghost", "refresh", _app.CustomActive || _app.CustomTomlText is not null, () => _app.ResetCustom(), 11.5f);

        // ---------- right: what the profile sets ----------
        var valCard = new RectangleF(rx, c.Y, rightW, 430);
        Ui.Card(g, valCard, 14);
        var vi = RectangleF.Inflate(valCard, -22, -18);
        var ents = CustomToml.ReadSection(_app.EffectiveToml, "graphics").ToList();
        CardHeader(g, vi, "Effective graphics values", _app.CustomActive ? "CUSTOM" : "PRESET", _app.CustomActive ? Brand.Amber : Brand.Cyan);
        Typo.Draw(g, "[graphics] - read from the profile that will launch", vi.X, vi.Y + 28, Typo.Font(10f), Brand.Text3);
        var vy = vi.Y + 50;
        const float vh = 21f;
        var maxV = Math.Max(1, (int)((vi.Bottom - vy) / vh));
        for (var i = 0; i < ents.Count && i < maxV; i++)
        {
            var (key, value) = ents[i];
            if (i % 2 == 1)
                Ui.FillRound(g, new RectangleF(vi.X, vy - 1, vi.Width, vh - 2), 4, Brand.Alpha(Brand.Overlay, 0.30f));
            Typo.Draw(g, Fit(g, ExtraKeyLabel(key), 10.4f, vi.Width * 0.52f), vi.X + 6, vy + 1, Typo.Font(10.4f), Brand.Text2);
            Typo.Draw(g, Fit(g, value, 10.2f, vi.Width * 0.42f, FontStyle.Bold, Typo.Mono), vi.Right - 6, vy + 1, Typo.Font(10.2f, FontStyle.Bold, Typo.Mono), Brand.Cyan, StringAlignment.Far, vi.Width * 0.42f);
            vy += vh;
        }
        if (ents.Count > maxV)
            Typo.Draw(g, $"{ents.Count - maxV} more keys - open the TOML editor to see all", vi.X + 4, vi.Bottom - 14, Typo.Font(9.8f), Brand.Text3);

        // ---------- right: editor card ----------
        var edY = valCard.Bottom + gap;
        var edCard = new RectangleF(rx, edY, rightW, Math.Max(150, c.Bottom - edY));
        Ui.Card(g, edCard, 14);
        var ei = RectangleF.Inflate(edCard, -22, -18);
        CardHeader(g, ei, "TOML editor", _app.CustomActive ? "CUSTOM ACTIVE" : "PRISTINE", _app.CustomActive ? Brand.Amber : Brand.Green);
        var ey = ei.Y + 32;
        var state = _app.CustomActive
            ? "Editing config\\custom.toml on top of the " + _app.CurrentPreset.Id + " preset. Validate checks the keys the engine needs before saving."
            : "The editor opens the " + _app.CurrentPreset.Id + " preset text. Saving a changed copy writes config\\custom.toml and leaves the preset untouched.";
        Paragraph(g, state, ei.X, ey, ei.Width, 10.6f, Brand.Text3, 3, 2.5f);
        ey += 58;
        Typo.Draw(g, "Profile flags", ei.X, ey, Typo.Font(11.5f, FontStyle.Bold), Brand.Text2);
        ey += 20;
        var flags = $"cap {FormatCap(_app.ValInt("display", "frame_rate", 30))} · fg {_app.Val("graphics", "fg_backend")} · {_app.Val("graphics", "upscaler").ToUpperInvariant()} {Pretty(_app.Val("graphics", "upscaler_mode"))} · ui_half {( _app.Val("graphics", "ui_half") is "off" ? "off" : "default")}";
        Typo.Draw(g, Fit(g, flags, 10.6f, ei.Width), ei.X, ey, Typo.Font(10.6f), Brand.Cyan);
        var ew = (ei.Width - 10) / 2f;
        Button(g, "presets:open-editor", new RectangleF(ei.X, ei.Bottom - 38, ew, 38), "Open TOML editor", "primary", "edit", true, OpenEditor, 11.5f);
        Button(g, "presets:open-gfx", new RectangleF(ei.X + ew + 10, ei.Bottom - 38, ew, 38), "Open Graphics page", "ghost", "graphics", true, () => SetPage(Pages.Graphics), 11.5f);
    }
}
