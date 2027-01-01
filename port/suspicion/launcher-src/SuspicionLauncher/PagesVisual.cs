using System.Globalization;

namespace Suspicion.Launcher;

// Display, NVIDIA, Boost and Benchmark pages. Every editable value maps to an engine-registry key.
internal sealed partial class ShellView
{
    private static void ExtraKV(Graphics g, RectangleF r, string label, string value, Color? valueColor = null, bool bold = true)
    {
        var style = bold ? FontStyle.Bold : FontStyle.Regular;
        var maxW = r.Width * 0.62f;
        Typo.Draw(g, label, r.X, r.Y + (r.Height - 16f) / 2f, Typo.Font(11.5f), Brand.Text3);
        Typo.Draw(g, Fit(g, value, 11.5f, maxW, style), r.Right, r.Y + (r.Height - 16f) / 2f, Typo.Font(11.5f, style),
            valueColor ?? Brand.Text, StringAlignment.Far, maxW);
    }

    private string ExtraPick(string section, string key, string[] options, string fallback)
    {
        var v = _app.Val(section, key);
        return Array.IndexOf(options, v) >= 0 ? v : fallback;
    }

    // =====================================================================================
    // DISPLAY
    // =====================================================================================
    private void DrawDisplay(Graphics g, RectangleF c)
    {
        var gap = 18f;
        var leftW = (c.Width - gap) * 0.52f;
        var rightW = c.Width - gap - leftW;
        var lx = c.X;
        var rx = c.X + leftW + gap;
        const float rowH = 44f;

        // ---------- left: resolution & presentation ----------
        var presCard = new RectangleF(lx, c.Y, leftW, 374);
        Ui.Card(g, presCard, 14);
        var pi = RectangleF.Inflate(presCard, -22, -18);
        CardHeader(g, pi, "Resolution & presentation", _app.CustomActive ? "CUSTOM" : "PRESET", _app.CustomActive ? Brand.Amber : Brand.Cyan);
        var y = pi.Y + 30;
        var res = new[] { "match_monitor", "1920x1080", "2560x1440", "3840x2160" };
        RowSegmented(g, new RectangleF(pi.X, y, pi.Width, rowH), "Resolution", "Match monitor follows the display; fixed sizes are exact output", res,
            ExtraPick("display", "resolution", res, "match_monitor"), "seg:display.resolution",
            v => _app.EditSetting("display", "resolution", CustomToml.Str(v)));
        y += rowH;
        var wm = new[] { "borderless", "fullscreen", "windowed" };
        RowSegmented(g, new RectangleF(pi.X, y, pi.Width, rowH), "Window mode", "Borderless keeps the low-latency flip path", wm,
            ExtraPick("display", "window_mode", wm, "borderless"), "seg:display.window_mode",
            v => _app.EditSetting("display", "window_mode", CustomToml.Str(v)));
        y += rowH;
        var pacing = new[] { "manual", "auto_vrr" };
        RowSegmented(g, new RectangleF(pi.X, y, pi.Width, rowH), "Frame pacing", "Manual honors the exact cap; Auto VRR follows the display", pacing,
            ExtraPick("display", "frame_pacing", pacing, "manual"), "seg:display.frame_pacing",
            v => _app.EditSetting("display", "frame_pacing", CustomToml.Str(v)));
        y += rowH;
        var vsync = _app.ValBool("display", "vsync");
        ToggleRow(g, new RectangleF(pi.X, y, pi.Width, rowH), "VSync", "Keep off at the 30 fps cap - the cap paces frames itself", "tg:display.vsync", vsync,
            () => _app.EditSetting("display", "vsync", CustomToml.Bool(!vsync)));
        y += rowH;
        var hdr = _app.ValBool("display", "hdr");
        ToggleRow(g, new RectangleF(pi.X, y, pi.Width, rowH), "HDR output", "Only enable on an HDR display; SDR keeps its calibrated curve", "tg:display.hdr", hdr,
            () => _app.EditSetting("display", "hdr", CustomToml.Bool(!hdr)));
        y += rowH;
        var tone = new[] { "vanilla", "renodrt", "renodx", "aces" };
        RowSegmented(g, new RectangleF(pi.X, y, pi.Width, rowH), "HDR tone mapping", "Vanilla leaves the title curve untouched", tone,
            ExtraPick("display", "hdr_tonemap", tone, "vanilla"), "seg:display.hdr_tonemap",
            v => _app.EditSetting("display", "hdr_tonemap", CustomToml.Str(v)));
        y += rowH;
        // Canonical engine tokens carry explicit signs (+0.5, +1.0); a stored value outside this short list takes the last slot so it stays visible.
        var ev = new[] { "default", "-1.0", "-0.5", "0.0", "+0.5", "+1.0" };
        var evNow = _app.Val("display", "exposure");
        if (evNow.Length > 0 && !ev.Contains(evNow, StringComparer.OrdinalIgnoreCase))
            ev[^1] = evNow;
        RowSegmented(g, new RectangleF(pi.X, y, pi.Width, rowH), "Exposure (EV)", "Default uses the title's own exposure", ev,
            ExtraPick("display", "exposure", ev, "default"), "seg:display.exposure",
            v => _app.EditSetting("display", "exposure", CustomToml.Str(v)));

        // ---------- left: startup movies & screen ----------
        var hudY = presCard.Bottom + gap;
        var hudCard = new RectangleF(lx, hudY, leftW, Math.Max(150, c.Bottom - hudY));
        Ui.Card(g, hudCard, 14);
        var hi = RectangleF.Inflate(hudCard, -22, -18);
        CardHeader(g, hi, "Startup movies & screen", "HUD RESOLUTION", Brand.Cyan);
        y = hi.Y + 30;
        var movies = new[] { "all", "intro", "off" };
        RowSegmented(g, new RectangleF(hi.X, y, hi.Width, rowH), "Startup movies", "All plays every attract clip; Off jumps straight to the build", movies,
            ExtraPick("graphics", "movies", movies, "all"), "seg:graphics.movies",
            v => _app.EditSetting("graphics", "movies", CustomToml.Str(v)));
        y += rowH;
        var half = new[] { "default", "off" };
        RowSegmented(g, new RectangleF(hi.X, y, hi.Width, rowH), "HUD & UI resolution", "Off draws menus, HUD and shader toasts at full output resolution", half,
            ExtraPick("graphics", "ui_half", half, "default"), "seg:graphics.ui_half",
            v => _app.EditSetting("graphics", "ui_half", CustomToml.Str(v)));
        y += rowH;
        var dof = _app.ValBool("graphics", "depth_of_field", true);
        ToggleRow(g, new RectangleF(hi.X, y, hi.Width, rowH), "Depth of field", "Cinematic focus blur - off gives the sharpest edges", "tg:graphics.depth_of_field", dof,
            () => _app.EditSetting("graphics", "depth_of_field", CustomToml.Bool(!dof)));
        y += rowH;
        var vig = _app.ValBool("graphics", "vignette");
        ToggleRow(g, new RectangleF(hi.X, y, hi.Width, rowH), "Screen vignette", "Off keeps the corners clean at 1080p", "tg:graphics.vignette", vig,
            () => _app.EditSetting("graphics", "vignette", CustomToml.Bool(!vig)));
        y += rowH;
        var avig = _app.ValBool("graphics", "aim_vignette");
        ToggleRow(g, new RectangleF(hi.X, y, hi.Width, rowH), "Aim vignette", "Off keeps the aim view undistorted", "tg:graphics.aim_vignette", avig,
            () => _app.EditSetting("graphics", "aim_vignette", CustomToml.Bool(!avig)));
        y += rowH;
        if (hi.Bottom - y > 16)
            Typo.Draw(g, Fit(g, "Edits are written to config\\custom.toml on top of " + _app.CurrentPreset.Id + ".toml", 10f, hi.Width), hi.X, Math.Min(y + 2, hi.Bottom - 14), Typo.Font(10f), Brand.Text3);

        // ---------- right: frame pacing & clarity ----------
        var capCard = new RectangleF(rx, c.Y, rightW, 286);
        Ui.Card(g, capCard, 14);
        var ci2 = RectangleF.Inflate(capCard, -22, -18);
        var cap = _app.ValInt("display", "frame_rate", 30);
        CardHeader(g, ci2, "Frame pacing & clarity", FormatCap(cap), Brand.Cyan);
        y = ci2.Y + 30;
        var capStr = cap is 30 or 60 or 144 or 0 ? cap.ToString(CultureInfo.InvariantCulture) : "30";
        RowSegmented(g, new RectangleF(ci2.X, y, ci2.Width, rowH), "Frame rate cap", "30 fps holds a steady 16.6 ms frame time", ["30", "60", "144", "0"], capStr, "seg:display.frame_rate",
            v => _app.EditSetting("display", "frame_rate", CustomToml.Int(int.Parse(v, CultureInfo.InvariantCulture))));
        y += rowH;
        var tearing = _app.ValBool("display", "no_tearing", true);
        ToggleRow(g, new RectangleF(ci2.X, y, ci2.Width, rowH), "Disable tearing", "Borderless flip model without tearing at the cap", "tg:display.no_tearing", tearing,
            () => _app.EditSetting("display", "no_tearing", CustomToml.Bool(!tearing)));
        y += rowH;
        var scale = new[] { "default", "1/1", "9/10", "3/4" };
        RowSegmented(g, new RectangleF(ci2.X, y, ci2.Width, rowH), "Title render scale", "Default follows the engine profile; lower renders fewer internal pixels", scale,
            ExtraPick("graphics", "scaling_mode", scale, "default"), "seg:graphics.scaling_mode",
            v => _app.EditSetting("graphics", "scaling_mode", CustomToml.Str(v)));
        y += rowH;
        var detail = new[] { "full", "1 level down", "2 levels down" };
        RowSegmented(g, new RectangleF(ci2.X, y, ci2.Width, rowH), "Texture detail", "Full keeps every texture; lower frees VRAM on 8 GB", detail,
            ExtraPick("graphics", "texture_detail", detail, "full"), "seg:graphics.texture_detail",
            v => _app.EditSetting("graphics", "texture_detail", CustomToml.Str(v)));
        y += rowH;
        var bias = new[] { "auto", "crisp", "0", "0.5", "1" };
        RowSegmented(g, new RectangleF(ci2.X, y, ci2.Width, rowH), "Texture LOD bias", "Auto follows the engine's Nyquist bias", bias,
            ExtraPick("graphics", "texture_bias", bias, "auto"), "seg:graphics.texture_bias",
            v => _app.EditSetting("graphics", "texture_bias", CustomToml.Str(v)));

        // ---------- right: display summary ----------
        var sumCard = new RectangleF(rx, capCard.Bottom + gap, rightW, 176);
        Ui.Card(g, sumCard, 14);
        var si = RectangleF.Inflate(sumCard, -22, -18);
        CardHeader(g, si, "Active output", _app.Hardware?.Displays.Count > 0 ? "DISPLAY DETECTED" : "NO DISPLAY DATA", Brand.Text3);
        var resNow = _app.Val("display", "resolution");
        var hw = _app.Hardware;
        var outText = resNow.Length > 0 && resNow != "match_monitor" ? resNow : hw is { Displays.Count: > 0 } ? hw.Displays[0] : "Match monitor";
        var mode = _app.Val("graphics", "upscaler_mode");
        var up = _app.Val("graphics", "upscaler");
        var sy = si.Y + 30;
        ExtraKV(g, new RectangleF(si.X, sy, si.Width, 22), "Resolution", outText);
        sy += 22;
        ExtraKV(g, new RectangleF(si.X, sy, si.Width, 22), "Frame cap", FormatCap(cap), Brand.Cyan);
        sy += 22;
        ExtraKV(g, new RectangleF(si.X, sy, si.Width, 22), "HDR output", hdr ? "on · " + _app.Val("display", "hdr_tonemap") : "off");
        sy += 22;
        ExtraKV(g, new RectangleF(si.X, sy, si.Width, 22), "Upscaler", $"{(up.Length > 0 ? up.ToUpperInvariant() : "OFF")} {Pretty(mode)}");
        sy += 22;
        ExtraKV(g, new RectangleF(si.X, sy, si.Width, 22), "Ray tracing", Pretty(_app.Val("graphics", "rt_ultra")) + " · RR " + (_app.ValBool("graphics", "ray_reconstruction") ? "on" : "off"));

        // ---------- right: sharpening & filters ----------
        var sharpY = sumCard.Bottom + gap;
        var sharpCard = new RectangleF(rx, sharpY, rightW, Math.Max(140, c.Bottom - sharpY));
        Ui.Card(g, sharpCard, 14);
        var shi = RectangleF.Inflate(sharpCard, -22, -18);
        CardHeader(g, shi, "Sharpening & clarity", "LIVE", Brand.Green);
        y = shi.Y + 30;
        var sharp = new[] { "0", "0.2", "0.4", "0.6", "0.8" };
        RowSegmented(g, new RectangleF(shi.X, y, shi.Width, rowH), "Sharpening", "CAS sharpen after upscaling; 0 is off", sharp,
            ExtraPick("graphics", "sharpening", sharp, "0"), "seg:graphics.sharpening",
            v => _app.EditSetting("graphics", "sharpening", v));
        y += rowH;
        var smode = new[] { "nis", "cas", "rcas" };
        RowSegmented(g, new RectangleF(shi.X, y, shi.Width, rowH), "Sharpen filter", "CAS and RCAS keep edges crisp without ringing", smode,
            ExtraPick("graphics", "sharpen_mode", smode, "cas"), "seg:graphics.sharpen_mode",
            v => _app.EditSetting("graphics", "sharpen_mode", CustomToml.Str(v)));
        y += rowH + 2;
        Paragraph(g, "Soft in-game menus almost always come from half-resolution UI: set HUD & UI resolution to Off on the left and menus, the HUD and the performance overlay draw at the full output size. The in-game F10 menu and F9 monitor follow the same UI scale.",
            shi.X, y, shi.Width, 10.3f, Brand.Text3, 4, 2.5f);
    }

    // =====================================================================================
    // NVIDIA
    // =====================================================================================
    private void DrawNvidia(Graphics g, RectangleF c)
    {
        var gap = 18f;
        var leftW = (c.Width - gap) * 0.52f;
        var rightW = c.Width - gap - leftW;
        var lx = c.X;
        var rx = c.X + leftW + gap;
        const float rowH = 44f;

        // ---------- left: DLSS & reconstruction ----------
        var dlssCard = new RectangleF(lx, c.Y, leftW, 330);
        Ui.Card(g, dlssCard, 14);
        var di = RectangleF.Inflate(dlssCard, -22, -18);
        CardHeader(g, di, "DLSS & reconstruction", _app.CustomActive ? "CUSTOM" : "FIDELITY 30", _app.CustomActive ? Brand.Amber : Brand.Cyan);
        var y = di.Y + 30;
        var ups = new[] { "off", "dlss", "fsr", "xess" };
        RowSegmented(g, new RectangleF(di.X, y, di.Width, rowH), "Upscaler", "DLSS is the reconstruction path tuned for RTX 5060", ups,
            ExtraPick("graphics", "upscaler", ups, "dlss"), "seg:graphics.upscaler",
            v => _app.EditSetting("graphics", "upscaler", CustomToml.Str(v)));
        y += rowH;
        var umode = new[] { "quality", "balanced", "perf", "native" };
        RowSegmented(g, new RectangleF(di.X, y, di.Width, rowH), "Upscaling quality", "Quality reconstructs 1920x1080 from 1280x720", umode,
            ExtraPick("graphics", "upscaler_mode", umode, "quality"), "seg:graphics.upscaler_mode",
            v => _app.EditSetting("graphics", "upscaler_mode", CustomToml.Str(v)));
        y += rowH;
        var preset = new[] { "default", "j", "k", "l", "m" };
        RowSegmented(g, new RectangleF(di.X, y, di.Width, rowH), "DLSS model preset", "Default tracks NVIDIA's recommended model", preset,
            ExtraPick("graphics", "dlss_preset", preset, "default"), "seg:graphics.dlss_preset",
            v => _app.EditSetting("graphics", "dlss_preset", CustomToml.Str(v)));
        y += rowH;
        var rr = _app.ValBool("graphics", "ray_reconstruction");
        ToggleRow(g, new RectangleF(di.X, y, di.Width, rowH), "Ray Reconstruction", "Neural denoiser for ray-traced lighting and reflections", "tg:nv.ray_reconstruction", rr,
            () => _app.EditSetting("graphics", "ray_reconstruction", CustomToml.Bool(!rr)));
        y += rowH;
        var rrm = new[] { "default", "quality", "balanced", "perf" };
        RowSegmented(g, new RectangleF(di.X, y, di.Width, rowH), "Ray Reconstruction quality", "Default lets DLSS pick the denoiser resolution", rrm,
            ExtraPick("graphics", "rr_mode", rrm, "default"), "seg:graphics.rr_mode",
            v => _app.EditSetting("graphics", "rr_mode", CustomToml.Str(v)));
        y += rowH;
        var rt = new[] { "off", "auto", "crisp", "max" };
        RowSegmented(g, new RectangleF(di.X, y, di.Width, rowH), "Ray tracing quality", "Crisp is the tuned RT profile for 8 GB", rt,
            ExtraPick("graphics", "rt_ultra", rt, "crisp"), "seg:graphics.rt_ultra",
            v => _app.EditSetting("graphics", "rt_ultra", CustomToml.Str(v)));

        // ---------- left: frame generation ----------
        var fgY = dlssCard.Bottom + gap;
        var fgCard = new RectangleF(lx, fgY, leftW, Math.Max(160, c.Bottom - fgY));
        Ui.Card(g, fgCard, 14);
        var fi = RectangleF.Inflate(fgCard, -22, -18);
        var fgOff = string.Equals(_app.Val("graphics", "fg_backend"), "off", StringComparison.OrdinalIgnoreCase);
        var fgOn = _app.Settings.FrameGenEnabled;
        CardHeader(g, fi, "Frame generation",
            fgOn ? "LAUNCHER 2x ON" : fgOff ? "OFF BY DESIGN" : "ENABLED - CAP IS NOT REAL",
            fgOn ? Brand.Amber : fgOff ? Brand.Green : Brand.Amber);
        y = fi.Y + 30;
        // Master toggle for BOTH engines: Native writes settings.ini + env at Play, Classic applies 2x in memory.
        // Without this a user had no GUI way to persist FrameGenEnabled (the rows below only edit Classic's TOML).
        ToggleRow(g, new RectangleF(fi.X, y, fi.Width, rowH), "Frame generation 2x", "Next Play: Native gets frame_generation=2x, Classic gets 2x - off keeps a real 30 fps", "tg:graphics.frame_generation", fgOn,
            () => _app.ToggleFrameGen(), !_app.Busy && !_app.IsRunning && !_app.PreparingShaders);
        y += rowH;
        var fgb = new[] { "off", "dlss_streamline", "dlss_ngx", "fsr" };
        RowSegmented(g, new RectangleF(fi.X, y, fi.Width, rowH), "Classic FG backend", "Classic profile only - Native uses the toggle above", fgb,
            ExtraPick("graphics", "fg_backend", fgb, "off"), "seg:graphics.fg_backend",
            v => _app.EditSetting("graphics", "fg_backend", CustomToml.Str(v)));
        y += rowH;
        var fgm = new[] { "off", "2x", "3x", "4x" };
        RowSegmented(g, new RectangleF(fi.X, y, fi.Width, rowH), "Classic FG multiplier", "Only used when a Classic frame generation backend is on", fgm,
            ExtraPick("graphics", "fg_multiplier", fgm, "off"), "seg:graphics.fg_multiplier",
            v => _app.EditSetting("graphics", "fg_multiplier", CustomToml.Str(v)));
        y += rowH;
        var fw = _app.ValBool("graphics", "frame_warp_with_fg");
        ToggleRow(g, new RectangleF(fi.X, y, fi.Width, rowH), "Frame Warp with frame generation", "Allows camera warp alongside interpolated frames", "tg:nv.frame_warp_with_fg", fw,
            () => _app.EditSetting("graphics", "frame_warp_with_fg", CustomToml.Bool(!fw)));
        y += rowH;
        var cam = new[] { "projection", "synced", "real" };
        RowSegmented(g, new RectangleF(fi.X, y, fi.Width, rowH), "FG camera mode", "Camera handling for interpolated frames", cam,
            ExtraPick("graphics", "fg_camera", cam, "projection"), "seg:graphics.fg_camera",
            v => _app.EditSetting("graphics", "fg_camera", CustomToml.Str(v)));
        y += rowH + 4;
        Paragraph(g, "Fidelity 30 defaults to frame generation off so the 30 fps measurement is real frames. With the toggle on, displayed frames double (generated frames sit beside the 30 real ones) and the frame-time file reports both rates.",
            fi.X, y, fi.Width, 10.3f, Brand.Text3, 4, 2.5f);

        // ---------- right: VRAM & 8 GB budget ----------
        var vramCard = new RectangleF(rx, c.Y, rightW, 286);
        Ui.Card(g, vramCard, 14);
        var vi = RectangleF.Inflate(vramCard, -22, -18);
        CardHeader(g, vi, "VRAM & 8 GB budget", "RTX 5060 CLASS", Brand.Cyan);
        y = vi.Y + 30;
        var vlimit = new[] { "off", "70", "80", "90" };
        RowSegmented(g, new RectangleF(vi.X, y, vi.Width, rowH), "VRAM cap", "Off lets the engine manage the full 8 GB", vlimit,
            ExtraPick("graphics", "vram_limit", vlimit, "off"), "seg:graphics.vram_limit",
            v => _app.EditSetting("graphics", "vram_limit", CustomToml.Str(v)));
        y += rowH;
        var mem = new[] { "auto", "on", "off" };
        RowSegmented(g, new RectangleF(vi.X, y, vi.Width, rowH), "Memory mode", "Auto keeps large pages off on 16 GB", mem,
            ExtraPick("graphics", "low_memory", mem, "auto"), "seg:graphics.low_memory",
            v => _app.EditSetting("graphics", "low_memory", CustomToml.Str(v)));
        y += rowH;
        var budget = new[] { "0", "2048", "3072", "4096" };
        RowSegmented(g, new RectangleF(vi.X, y, vi.Width, rowH), "Streaming budget", "MB of texture streaming budget; 0 lets the engine decide", budget,
            ExtraPick("graphics", "stream_budget", budget, "0"), "seg:graphics.stream_budget",
            v => _app.EditSetting("graphics", "stream_budget", CustomToml.Int(int.Parse(v, CultureInfo.InvariantCulture))));
        y += rowH;
        var nr = _app.ValBool("graphics", "dlss_nr");
        ToggleRow(g, new RectangleF(vi.X, y, vi.Width, rowH), "DLSS 5 Neural Rendering", "Experimental neural path; extra GPU cost on 8 GB", "tg:nv.dlss_nr", nr,
            () => _app.EditSetting("graphics", "dlss_nr", CustomToml.Bool(!nr)));
        y += rowH;
        var raw = _app.ValBool("graphics", "rr_raw");
        ToggleRow(g, new RectangleF(vi.X, y, vi.Width, rowH), "Raw reflections (Beer RR)", "Raw reflection buffer - experimental", "tg:nv.rr_raw", raw,
            () => _app.EditSetting("graphics", "rr_raw", CustomToml.Bool(!raw)));

        // ---------- right: driver & device ----------
        var drvCard = new RectangleF(rx, vramCard.Bottom + gap, rightW, 196);
        Ui.Card(g, drvCard, 14);
        var dri = RectangleF.Inflate(drvCard, -22, -18);
        var hw = _app.Hardware;
        CardHeader(g, dri, "Driver & device", hw is null ? "NO DATA" : "DETECTED",
            hw is null ? Brand.Text3 : Brand.Cyan);
        y = dri.Y + 30;
        ExtraKV(g, new RectangleF(dri.X, y, dri.Width, 22), "GPU", hw?.GpuName ?? "probing...");
        y += 22;
        ExtraKV(g, new RectangleF(dri.X, y, dri.Width, 22), "VRAM", hw is null ? "--" : $"{hw.VramMb} MB");
        y += 22;
        ExtraKV(g, new RectangleF(dri.X, y, dri.Width, 22), "Driver", hw is null || hw.GpuDriver.Length == 0 ? "unknown" : hw.GpuDriver);
        y += 22;
        ExtraKV(g, new RectangleF(dri.X, y, dri.Width, 22), "D3D12", hw?.D3D12 ?? "--");
        y += 22;
        var heapColor = _app.HeapState == ShaderHeap.State.Set ? Brand.Green : _app.HeapState == ShaderHeap.State.NotSet ? Brand.Amber : Brand.Text3;
        ExtraKV(g, new RectangleF(dri.X, y, dri.Width, 22), "Shader heap profile",
            _app.HeapState switch { ShaderHeap.State.Set => "set · 2048 MiB", ShaderHeap.State.NotSet => "not set", _ => "unknown" }, heapColor);

        // ---------- right: recommended path ----------
        var tipCard = new RectangleF(rx, drvCard.Bottom + gap, rightW, Math.Max(120, c.Bottom - drvCard.Bottom - gap));
        Ui.Card(g, tipCard, 14);
        var ti = RectangleF.Inflate(tipCard, -22, -18);
        CardHeader(g, ti, "The 8 GB path");
        var tips = new (string Title, string Body, Color Accent)[]
        {
            ("DLSS Quality + RR", "Reconstruct 1080p from 720p with Ray Reconstruction on; crisp edges at a steady 30 fps.", Brand.Cyan),
            ("Keep textures resident", "VRAM cap Off and streaming budget 0 leave the engine to fit its own working set.", Brand.Green),
            ("Latency under the cap", "Reflex Boost pairs with the 30 fps cap; VSync stays off so pacing is exact.", Brand.Lavender),
        };
        var ty = ti.Y + 30;
        foreach (var (title, body, accent) in tips)
        {
            using (var dot = new SolidBrush(accent))
                g.FillEllipse(dot, ti.X + 2, ty + 5, 7, 7);
            Typo.Draw(g, title, ti.X + 18, ty, Typo.Font(11.5f, FontStyle.Bold), Brand.Text);
            Paragraph(g, body, ti.X + 18, ty + 17, ti.Width - 18, 10.2f, Brand.Text3, 2, 2f);
            ty += 46;
        }
    }

    // =====================================================================================
    // BOOST
    // =====================================================================================
    private void DrawBoost(Graphics g, RectangleF c)
    {
        var gap = 18f;
        var leftW = (c.Width - gap) * 0.52f;
        var rightW = c.Width - gap - leftW;
        var lx = c.X;
        var rx = c.X + leftW + gap;
        const float rowH = 44f;

        // ---------- left: latency & quality switches ----------
        var latCard = new RectangleF(lx, c.Y, leftW, 286);
        Ui.Card(g, latCard, 14);
        var li = RectangleF.Inflate(latCard, -22, -18);
        CardHeader(g, li, "Latency & quality switches", _app.CustomActive ? "CUSTOM" : "FIDELITY 30", _app.CustomActive ? Brand.Amber : Brand.Cyan);
        var y = li.Y + 30;
        var lat = new[] { "off", "reflex", "reflex_boost", "frame_warp" };
        RowSegmented(g, new RectangleF(li.X, y, li.Width, rowH), "Latency mode", "Reflex Boost keeps input latency low under the cap", lat,
            ExtraPick("graphics", "latency_mode", lat, "reflex_boost"), "seg:boost.latency_mode",
            v => _app.EditSetting("graphics", "latency_mode", CustomToml.Str(v)));
        y += rowH;
        var rr = _app.ValBool("graphics", "ray_reconstruction");
        ToggleRow(g, new RectangleF(li.X, y, li.Width, rowH), "Ray Reconstruction", "Neural denoiser - keep on for clean RT at 30 fps", "tg:boost.ray_reconstruction", rr,
            () => _app.EditSetting("graphics", "ray_reconstruction", CustomToml.Bool(!rr)));
        y += rowH;
        var gi = _app.ValBool("graphics", "rt_gi_ultra");
        ToggleRow(g, new RectangleF(li.X, y, li.Width, rowH), "Ultra ray-traced GI", "Extra GI pass - heavy on 8 GB, off by default", "tg:boost.rt_gi_ultra", gi,
            () => _app.EditSetting("graphics", "rt_gi_ultra", CustomToml.Bool(!gi)));
        y += rowH;
        var tree = _app.ValBool("graphics", "tree_tessellation");
        ToggleRow(g, new RectangleF(li.X, y, li.Width, rowH), "Tree tessellation", "Extra foliage geometry - costs GPU time", "tg:boost.tree_tessellation", tree,
            () => _app.EditSetting("graphics", "tree_tessellation", CustomToml.Bool(!tree)));
        y += rowH;
        var blur = _app.ValBool("graphics", "motion_blur");
        ToggleRow(g, new RectangleF(li.X, y, li.Width, rowH), "Motion blur", "Off keeps every frame readable and saves a pass", "tg:boost.motion_blur", blur,
            () => _app.EditSetting("graphics", "motion_blur", CustomToml.Bool(!blur)));

        // ---------- left: memory & streaming ----------
        var memY = latCard.Bottom + gap;
        var memCard = new RectangleF(lx, memY, leftW, 286);
        Ui.Card(g, memCard, 14);
        var mi = RectangleF.Inflate(memCard, -22, -18);
        CardHeader(g, mi, "Memory & streaming", "8 GB CLASS", Brand.Green);
        y = mi.Y + 30;
        var mem = new[] { "auto", "on", "off" };
        RowSegmented(g, new RectangleF(mi.X, y, mi.Width, rowH), "Memory mode", "Auto keeps large pages off on 16 GB", mem,
            ExtraPick("graphics", "low_memory", mem, "auto"), "seg:boost.low_memory",
            v => _app.EditSetting("graphics", "low_memory", CustomToml.Str(v)));
        y += rowH;
        var vlimit = new[] { "off", "70", "80", "90" };
        RowSegmented(g, new RectangleF(mi.X, y, mi.Width, rowH), "VRAM cap", "Off lets the engine manage the full 8 GB", vlimit,
            ExtraPick("graphics", "vram_limit", vlimit, "off"), "seg:boost.vram_limit",
            v => _app.EditSetting("graphics", "vram_limit", CustomToml.Str(v)));
        y += rowH;
        var budget = new[] { "0", "2048", "3072", "4096" };
        RowSegmented(g, new RectangleF(mi.X, y, mi.Width, rowH), "Streaming budget", "MB of texture streaming budget; 0 lets the engine decide", budget,
            ExtraPick("graphics", "stream_budget", budget, "0"), "seg:boost.stream_budget",
            v => _app.EditSetting("graphics", "stream_budget", CustomToml.Int(int.Parse(v, CultureInfo.InvariantCulture))));
        y += rowH;
        var aniso = _app.ValBool("graphics", "aniso_16", true);
        ToggleRow(g, new RectangleF(mi.X, y, mi.Width, rowH), "16x anisotropic filtering", "Keeps road and ground textures sharp at distance", "tg:boost.aniso_16", aniso,
            () => _app.EditSetting("graphics", "aniso_16", CustomToml.Bool(!aniso)));
        y += rowH;
        var hair = _app.ValBool("graphics", "hair_tile_shadows", true);
        ToggleRow(g, new RectangleF(mi.X, y, mi.Width, rowH), "Hair tile shadows", "Reads hair colour tables where the title stores them", "tg:boost.hair_tile_shadows", hair,
            () => _app.EditSetting("graphics", "hair_tile_shadows", CustomToml.Bool(!hair)), true, "fix");

        // ---------- left: quick actions ----------
        var actY = memCard.Bottom + gap;
        var actCard = new RectangleF(lx, actY, leftW, Math.Max(90, c.Bottom - actY));
        Ui.Card(g, actCard, 14);
        var ai = RectangleF.Inflate(actCard, -22, -18);
        CardHeader(g, ai, "Quick actions");
        var abw = (ai.Width - 10) / 2f;
        Button(g, "boost:lowlat", new RectangleF(ai.X, ai.Bottom - 36, abw, 36), "Low-latency tuning", "outline", "performance", true, () =>
        {
            _app.EditSetting("graphics", "latency_mode", CustomToml.Str("reflex_boost"));
            _app.EditSetting("graphics", "low_memory", CustomToml.Str("auto"));
            _app.EditSetting("graphics", "vram_limit", CustomToml.Str("off"));
            _app.Notify("Latency boost applied: Reflex Boost, memory auto, VRAM cap off.");
        }, 10.8f);
        Button(g, "boost:reset", new RectangleF(ai.X + abw + 10, ai.Bottom - 36, abw, 36), "Reset to preset", "ghost", "refresh", _app.CustomActive || _app.CustomTomlText is not null, () => _app.ResetCustom(), 10.8f);

        // ---------- right: frame-time pulse ----------
        var pulseCard = new RectangleF(rx, c.Y, rightW, 300);
        Ui.Card(g, pulseCard, 14);
        var pi = RectangleF.Inflate(pulseCard, -22, -18);
        var running = _app.IsRunning;
        var det = _app.Detailed;
        CardHeader(g, pi, "Frame-time pulse", running ? _app.BenchmarkActive ? "BENCHMARK" : "RUNNING" : det is not null ? "LAST RUN" : "IDLE", running ? Brand.Green : Brand.Text3);
        var py = pi.Y + 30;
        if (running || det is not null)
        {
            var avg = det?.AvgFps;
            var avgText = avg is { } a0 ? a0.ToString("0.0", CultureInfo.InvariantCulture) : "--";
            Typo.Draw(g, avgText, pi.X, py, Typo.Font(40f, FontStyle.Bold), Brand.Text);
            var aw = Typo.Width(g, avgText, 40f, FontStyle.Bold);
            Typo.Draw(g, "fps real average", pi.X + aw + 10, py + 22, Typo.Font(11.5f), Brand.Text3);
            var elapsed = running ? _app.Elapsed : TimeSpan.FromSeconds(_app.Settings.LastRunSeconds ?? 0);
            Typo.Draw(g, Ui.FormatDuration(elapsed), pi.Right, py + 10, Typo.Font(13.5f, FontStyle.Bold), Brand.Cyan, StringAlignment.Far, 120);
            Typo.Draw(g, running ? "elapsed" : "last run", pi.Right - 56, py + 28, Typo.Font(10f), Brand.Text3);
            py += 62;
            DrawSpark(g, new RectangleF(pi.X, py, pi.Width, 78), det?.BlockFps, _app.ValInt("display", "frame_rate", 30), running);
            py += 92;
            var cols = 3;
            var cw = pi.Width / cols;
            var items = new (string Label, string Value)[]
            {
                ("1% LOW", det?.Low1PctFps is { } l1 ? l1.ToString("0.0", CultureInfo.InvariantCulture) : "--"),
                ("0.1% LOW", det?.Low01PctFps is { } l01 ? l01.ToString("0.0", CultureInfo.InvariantCulture) : "--"),
                ("WORST FRAME", det?.WorstMs is { } w ? w.ToString("0.0", CultureInfo.InvariantCulture) + " ms" : "--"),
            };
            for (var i = 0; i < cols; i++)
                Stat(g, new RectangleF(pi.X + i * cw, py, cw - 8, 42), items[i].Label, items[i].Value, i == 0 ? Brand.Cyan : Brand.Text, 15f);
        }
        else
        {
            Typo.Draw(g, "No session yet.", pi.X, py + 6, Typo.Font(15f, FontStyle.Bold), Brand.Text2);
            Paragraph(g, "Start the game from Play and this panel fills with the engine's real frame times. Boost switches above take effect on the next launch; the latency mode and sharpening apply live.",
                pi.X, py + 32, pi.Width, 11f, Brand.Text3, 3, 2.5f);
        }

        // ---------- right: 30 fps checklist ----------
        var chkY = pulseCard.Bottom + gap;
        var chkCard = new RectangleF(rx, chkY, rightW, Math.Max(200, c.Bottom - chkY));
        Ui.Card(g, chkCard, 14);
        var ci = RectangleF.Inflate(chkCard, -22, -18);
        var capNow = _app.ValInt("display", "frame_rate", 30);
        var fgBack = _app.Val("graphics", "fg_backend");
        var fgMul = _app.Val("graphics", "fg_multiplier");
        var upNow = _app.Val("graphics", "upscaler");
        var modeNow = _app.Val("graphics", "upscaler_mode");
        var vramNow = _app.Val("graphics", "vram_limit");
        var memNow = _app.Val("graphics", "low_memory");
        var checks = new (string Label, bool Ok, string State)[]
        {
            ("Frame cap at 30 fps", capNow == 30, capNow == 30 ? "set" : FormatCap(capNow)),
            ("Frame generation off", fgBack == "off" && fgMul == "off", fgBack == "off" ? "off" : fgBack),
            ("DLSS Quality upscaling", upNow == "dlss" && modeNow == "quality", $"{upNow.ToUpperInvariant()} {Pretty(modeNow)}"),
            ("Ray Reconstruction on", _app.ValBool("graphics", "ray_reconstruction"), _app.ValBool("graphics", "ray_reconstruction") ? "on" : "off"),
            ("Hair colour tables on", _app.ValBool("graphics", "hair_tile_shadows", true), _app.ValBool("graphics", "hair_tile_shadows", true) ? "on" : "off"),
            ("VRAM auto, cap off", (vramNow.Length == 0 || vramNow == "off") && (memNow.Length == 0 || memNow == "auto"), (vramNow.Length == 0 ? "off" : vramNow) + " · " + (memNow.Length == 0 ? "auto" : memNow)),
        };
        var passed = checks.Count(x => x.Ok);
        CardHeader(g, ci, "30 fps checklist", $"{passed}/{checks.Length} OK", passed == checks.Length ? Brand.Green : Brand.Amber);
        var cy = ci.Y + 32;
        const float ch = 38f;
        foreach (var (label, ok, state) in checks)
        {
            if (ok)
                Brand.DrawGlyph(g, "check", new RectangleF(ci.X + 4, cy + 7, 15, 15), Brand.Green, 1.8f);
            else
            {
                using var dot = new SolidBrush(Brand.Amber);
                g.FillEllipse(dot, ci.X + 8, cy + 11, 7, 7);
            }
            Typo.Draw(g, label, ci.X + 28, cy + 5, Typo.Font(12f), ok ? Brand.Text : Brand.Text2);
            Typo.Draw(g, Fit(g, state, 10.5f, ci.Width * 0.4f, FontStyle.Bold), ci.Right, cy + 6, Typo.Font(10.5f, FontStyle.Bold), ok ? Brand.Green : Brand.Amber, StringAlignment.Far, ci.Width * 0.4f);
            cy += ch;
        }
        if (ci.Bottom - cy > 34)
            Typo.Draw(g, Fit(g, "Only real frames count toward these checks; a generated frame is never scored as delivered frame rate.", 10f, ci.Width), ci.X, Math.Min(cy + 2, ci.Bottom - 16), Typo.Font(10f), Brand.Text3);
    }

    // =====================================================================================
    // BENCHMARK
    // =====================================================================================
    private void DrawBench(Graphics g, RectangleF c)
    {
        var gap = 18f;
        var leftW = (c.Width - gap) * 0.52f;
        var rightW = c.Width - gap - leftW;
        var lx = c.X;
        var rx = c.X + leftW + gap;

        // ---------- left: run card ----------
        var runCard = new RectangleF(lx, c.Y, leftW, 332);
        Ui.Card(g, runCard, 14);
        var ri = RectangleF.Inflate(runCard, -22, -18);
        var running = _app.IsRunning;
        CardHeader(g, ri, "Benchmark capture", _app.BenchmarkActive ? "CAPTURING" : "READY", _app.BenchmarkActive ? Brand.Amber : Brand.Cyan);
        Paragraph(g, "Runs the active picture uncapped for a fixed window, closes the game by itself and records the real average, 1% low, 0.1% low and worst frame from the engine's own frame-time file. The cap is lifted only for the measurement.",
            ri.X, ri.Y + 30, ri.Width, 10.6f, Brand.Text3, 3, 2.4f);
        var y = ri.Y + 90;
        Typo.Draw(g, "Duration", ri.X, y + 7, Typo.Font(12f), Brand.Text);
        var segW = Math.Min(220f, ri.Width * 0.5f);
        var curDur = _app.Settings.BenchmarkSeconds + "s";
        Segmented(g, new RectangleF(ri.Right - segW, y, segW, 30), "seg:bench-dur", ["30s", "60s", "120s"], curDur,
            v => _app.SetBenchmarkSeconds(int.Parse(v.TrimEnd('s'), CultureInfo.InvariantCulture)), !running && !_app.Busy, 11f);
        y += 42;
        var bw = Math.Min(250f, ri.Width * 0.62f);
        if (_app.BenchmarkActive)
            Button(g, "bench:stop", new RectangleF(ri.X, y, bw, 44), "Stop benchmark", "danger", "stop", !_app.Busy, () => _ = _app.StopAsync(), 12.5f);
        else
            Button(g, "bench:run", new RectangleF(ri.X, y, bw, 44), running ? "Game is running" : "Run benchmark", "primary", "performance", !running && !_app.Busy, () => _ = _app.StartBenchmarkAsync(), 12.5f);
        y += 56;
        var lastLine = _app.Settings.LastBenchmarkUtc is { } stamp
            ? $"Last capture: {DateTime.Parse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToLocalTime():yyyy-MM-dd HH:mm}"
            : "No benchmark capture recorded yet.";
        Typo.Draw(g, lastLine, ri.X, y, Typo.Font(10.5f), Brand.Text3);
        y += 20;
        var benchText = _app.BenchmarkSummary ?? (_app.Settings.LastBenchmarkUtc is not null && _app.Settings.LastAvgFps is { } la
            ? $"avg {la.ToString("0.0", CultureInfo.InvariantCulture)} fps · 1% low {_app.Settings.LastLow1PctFps:0.0} fps"
            : string.Empty);
        if (benchText.Length > 0)
            Paragraph(g, benchText, ri.X, y, ri.Width, 11.2f, Brand.Cyan, 3, 2.5f);

        // ---------- left: reading the numbers ----------
        var readY = runCard.Bottom + gap;
        var readCard = new RectangleF(lx, readY, leftW, Math.Max(170, c.Bottom - readY));
        Ui.Card(g, readCard, 14);
        var di = RectangleF.Inflate(readCard, -22, -18);
        var det = _app.Detailed;
        CardHeader(g, di, "Reading the numbers", det is null ? "NO FRAME FILE" : det.FrameGeneration.ToUpperInvariant(), det is null ? Brand.Text3 : Brand.Cyan);
        var sy = di.Y + 32;
        var cols = 4;
        var cw = di.Width / cols;
        var avg = det?.AvgFps ?? _app.Settings.LastAvgFps;
        var low1 = det?.Low1PctFps ?? _app.Settings.LastLow1PctFps;
        Stat(g, new RectangleF(di.X, sy, cw - 6, 44), "REAL AVG FPS", avg is { } av ? av.ToString("0.0", CultureInfo.InvariantCulture) : "--", Brand.Cyan, 19f);
        Stat(g, new RectangleF(di.X + cw, sy, cw - 6, 44), "1% LOW", low1 is { } l1 ? l1.ToString("0.0", CultureInfo.InvariantCulture) : "--", Brand.Text, 19f);
        Stat(g, new RectangleF(di.X + cw * 2, sy, cw - 6, 44), "0.1% LOW", det?.Low01PctFps is { } l01 ? l01.ToString("0.0", CultureInfo.InvariantCulture) : "--", Brand.Text, 19f);
        Stat(g, new RectangleF(di.X + cw * 3, sy, cw - 6, 44), "WORST FRAME", det?.WorstMs is { } wm ? wm.ToString("0.0", CultureInfo.InvariantCulture) + " ms" : "--", Brand.Text, 19f);
        sy += 58;
        Ui.Divider(g, di.X, sy, di.Width, Brand.LineSoft);
        sy += 12;
        var targetT = avg is { } a2 ? (float)Math.Clamp(a2 / 30.0, 0, 1) : 0f;
        Typo.Draw(g, "Average against the 30 fps target", di.X, sy, Typo.Font(11f), Brand.Text2);
        Typo.Draw(g, avg is { } a3 ? $"{a3:0.0} / 30 fps" : "no run yet", di.Right, sy, Typo.Font(11f, FontStyle.Bold), targetT >= 0.98f ? Brand.Green : Brand.Amber, StringAlignment.Far, 160);
        sy += 20;
        Ui.Meter(g, new RectangleF(di.X, sy, di.Width, 8), targetT, targetT >= 0.98f ? Brand.Green : Brand.Amber);
        sy += 22;
        var summary = det is null
            ? "A capture writes its frame times to logs\\*.frames.txt. Run one and the real average, lows and worst frame appear here and in the saved list on the right."
            : $"{det.PlayFrames:N0} play frames in {det.PlayBlocks} blocks across {det.PlaySeconds:0.0} s · {det.StartupFrames:N0} startup frames in {det.StartupBlocks} blocks. Startup blocks are excluded from the low measurements.";
        Paragraph(g, summary, di.X, sy, di.Width, 10.5f, Brand.Text3, 4, 2.4f);
        if (det is not null && di.Bottom - (sy + 62) > 14)
            Typo.Draw(g, Fit(g, "Lows are the slowest 1% and 0.1% of frames; a low figure below 30 means a hitch, not a slow average.", 10f, di.Width), di.X, di.Bottom - 18, Typo.Font(10f), Brand.Text3);

        // ---------- right: saved captures ----------
        var listCard = new RectangleF(rx, c.Y, rightW, c.Height);
        Ui.Card(g, listCard, 14);
        var li = RectangleF.Inflate(listCard, -22, -18);
        var files = new List<(string Path, string Name, DateTime When, long Bytes)>();
        try
        {
            if (Directory.Exists(_app.Paths.LogsDir))
            {
                foreach (var f in new DirectoryInfo(_app.Paths.LogsDir).EnumerateFiles("*.frames.txt"))
                    files.Add((f.FullName, f.Name, f.LastWriteTimeUtc, f.Length));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        files.Sort((a, b) => b.When.CompareTo(a.When));
        CardHeader(g, li, "Saved captures", files.Count == 0 ? "EMPTY" : $"{files.Count} FILE{(files.Count == 1 ? "" : "S")}", files.Count == 0 ? Brand.Text3 : Brand.Cyan);
        var ly = li.Y + 32;
        const float rh = 48f;
        var maxRows = Math.Max(1, (int)((li.Bottom - 52 - ly) / rh));
        if (files.Count == 0)
        {
            Typo.Draw(g, "No frame-time captures yet.", li.X, ly + 4, Typo.Font(13f, FontStyle.Bold), Brand.Text2);
            Paragraph(g, "Each launch writes a frame-time file here; a benchmark capture records one without the 30 fps cap so the real headroom shows.",
                li.X, ly + 28, li.Width, 10.8f, Brand.Text3, 3, 2.5f);
        }
        else
        {
            var rows = Math.Min(files.Count, maxRows);
            for (var i = 0; i < rows; i++)
            {
                var (path, name, when, bytes) = files[i];
                var rr = new RectangleF(li.X, ly, li.Width, rh - 6);
                var id = "bench:file:" + i;
                var glow = Glow(id);
                if (i % 2 == 1 || glow > 0.01f)
                    Ui.FillRound(g, rr, 8, Brand.Alpha(glow > 0.01f ? Brand.Hover : Brand.Overlay, glow > 0.01f ? 0.4f + glow * 0.5f : 0.35f));
                Brand.DrawGlyph(g, "performance", new RectangleF(rr.X + 8, rr.Y + 10, 17, 17), Brand.Cyan, 1.5f);
                Typo.Draw(g, Fit(g, name, 11.5f, rr.Width - 190), rr.X + 34, rr.Y + 3, Typo.Font(11.5f), Brand.Text);
                var meta = $"{when.ToLocalTime():yyyy-MM-dd HH:mm} · {Ui.FormatBytes(bytes)}";
                if (i < 4)
                {
                    var d = FrameStats.TryReadDetailed(path);
                    meta += d?.AvgFps is { } f ? $" · avg {f.ToString("0.0", CultureInfo.InvariantCulture)} fps" : " · no play frames";
                }
                Typo.Draw(g, Fit(g, meta, 10f, rr.Width - 60), rr.X + 34, rr.Y + 20, Typo.Font(10f), Brand.Text3);
                Hit(id, rr, () => _app.OpenFolder(_app.Paths.LogsDir));
                ly += rh;
            }
            if (files.Count > rows)
                Typo.Draw(g, $"{files.Count - rows} older capture{(files.Count - rows == 1 ? "" : "s")} not shown", li.X + 4, li.Bottom - 68, Typo.Font(10f), Brand.Text3);
        }
        var fw = (li.Width - 10) / 2f;
        Button(g, "bench:logs", new RectangleF(li.X, li.Bottom - 38, fw, 38), "Open logs folder", "outline", "folder", true, () => _app.OpenFolder(_app.Paths.LogsDir), 11.5f);
        Button(g, "bench:refresh", new RectangleF(li.X + fw + 10, li.Bottom - 38, fw, 38), "Rescan captures", "ghost", "refresh", true, () => Refresh(), 11.5f);
    }
}
