using System.Drawing.Drawing2D;

namespace Suspicion.Launcher;

/// <summary>Low-level drawing primitives shared by every page: glass surfaces, clamped gradients, chips, bars.</summary>
internal static class Ui
{
    // Seasonal ambient tint: ShellView sets this around cached surface paints so every card and glass panel
    // follows the active season; defaults off so non-seasonal callers stay neutral midnight glass.
    internal static bool SeasonalTint;
    private static Color SeasonalTop, SeasonalBottom, SeasonalRimA, SeasonalRimB;

    internal static void SetSeasonalTint(Season season, bool on)
    {
        SeasonalTint = on;
        if (!on)
            return;
        SeasonalTop = Brand.SeasonShadeTop(season);
        SeasonalBottom = Brand.SeasonShadeBottom(season);
        SeasonalRimA = Brand.SeasonAccent(season);
        SeasonalRimB = Brand.SeasonAccent2(season);
    }

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var path = new GraphicsPath();
        var d = Math.Min(rad * 2f, Math.Min(r.Width, r.Height));
        if (d <= 0.5f)
        {
            path.AddRectangle(r);
            return path;
        }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>Builds a gradient brush whose colour stops span exactly `r` and clamp outside it — no GDI+ tiling bands.</summary>
    public static LinearGradientBrush ClampedBrush(RectangleF r, Color[] colors, float[]? positions, float angle)
    {
        var n = colors.Length;
        var w = Math.Max(1f, r.Width);
        var h = Math.Max(1f, r.Height);
        var box = new RectangleF(r.X + (r.Width - w) / 2f, r.Y + (r.Height - h) / 2f, w, h);
        var rad = angle * Math.PI / 180.0;
        var ca = Math.Abs(Math.Cos(rad));
        var sa = Math.Abs(Math.Sin(rad));
        var p = (float)(w / 2.0 * ca + h / 2.0 * sa);
        if (p <= 0.001f)
            p = 0.5f;
        var exp = RectangleF.Inflate(box, p, p);
        var p2 = (float)(exp.Width / 2.0 * ca + exp.Height / 2.0 * sa);
        var s0 = (p2 - p) / (2f * p2);
        var s1 = (p2 + p) / (2f * p2);
        var blend = new ColorBlend(n + 2);
        blend.Colors[0] = colors[0];
        blend.Positions[0] = 0f;
        for (var i = 0; i < n; i++)
        {
            var t = positions is null ? (n == 1 ? 0.5f : i / (float)(n - 1)) : Math.Clamp(positions[Math.Min(i, positions.Length - 1)], 0f, 1f);
            blend.Colors[i + 1] = colors[i];
            blend.Positions[i + 1] = s0 + (s1 - s0) * t;
        }
        blend.Colors[n + 1] = colors[^1];
        blend.Positions[n + 1] = 1f;
        var brush = new LinearGradientBrush(exp, colors[0], colors[^1], angle);
        brush.InterpolationColors = blend;
        return brush;
    }

    public static void FillRound(Graphics g, RectangleF r, float rad, Color c)
    {
        if (r.Width <= 0 || r.Height <= 0 || c.A == 0)
            return;
        using var b = new SolidBrush(c);
        using var p = Round(r, rad);
        g.FillPath(b, p);
    }

    public static void StrokeRound(Graphics g, RectangleF r, float rad, Color c, float width = 1f)
    {
        if (r.Width <= 0 || r.Height <= 0 || c.A == 0)
            return;
        using var pen = new Pen(c, width);
        using var p = Round(r, rad);
        g.DrawPath(pen, p);
    }

    /// <summary>Aurora rim: two-colour gradient outline around a rounded rect.</summary>
    public static void RimStroke(Graphics g, RectangleF r, float rad, Color a, Color b, float width = 1f, float angle = 45f)
    {
        if (r.Width <= 0 || r.Height <= 0)
            return;
        using var brush = ClampedBrush(r, [a, b], null, angle);
        using var pen = new Pen(brush, width);
        using var p = Round(r, rad);
        g.DrawPath(pen, p);
    }

    public static void FillRoundGradient(Graphics g, RectangleF r, float rad, Color a, Color b, float angle = 0f)
    {
        if (r.Width <= 0 || r.Height <= 0)
            return;
        using var brush = ClampedBrush(r, [a, b], null, angle);
        using var p = Round(r, rad);
        g.FillPath(brush, p);
    }

    public static void FillRoundGradient(Graphics g, RectangleF r, float rad, Color[] colors, float[]? positions, float angle)
    {
        if (r.Width <= 0 || r.Height <= 0)
            return;
        using var brush = ClampedBrush(r, colors, positions, angle);
        using var p = Round(r, rad);
        g.FillPath(brush, p);
    }

    /// <summary>Glass card: soft shadow, vertical midnight gradient, top sheen and a hairline or aurora rim.</summary>
    public static void Card(Graphics g, RectangleF r, float rad = 14f, bool accent = false)
    {
        if (r.Width <= 2 || r.Height <= 2)
            return;
        FillRound(g, new RectangleF(r.X, r.Y + 3, r.Width, r.Height), rad, Color.FromArgb(84, 0, 0, 0));
        var top = accent ? Color.FromArgb(0x16, 0x21, 0x37) : Color.FromArgb(0x11, 0x19, 0x2A);
        var bottom = accent ? Color.FromArgb(0x0A, 0x10, 0x1C) : Color.FromArgb(0x0A, 0x0F, 0x1A);
        if (SeasonalTint)
        {
            top = Brand.Mix(top, SeasonalTop, accent ? 0.38f : 0.30f);
            bottom = Brand.Mix(bottom, SeasonalBottom, accent ? 0.40f : 0.32f);
        }
        using (var body = ClampedBrush(r, [top, bottom], [0f, 1f], 90f))
        using (var p = Round(r, rad))
            g.FillPath(body, p);

        // top sheen strip
        var sheenH = Math.Min(r.Height, Math.Max(18f, rad * 3.2f));
        var sheen = new RectangleF(r.X, r.Y, r.Width, sheenH);
        var sheenColor = SeasonalTint ? Brand.Mix(Color.FromArgb(0xD8, 0xEC, 0xFF), SeasonalRimA, 0.60f) : Color.FromArgb(0xD8, 0xEC, 0xFF);
        using (var sb = ClampedBrush(sheen, [Brand.Alpha(sheenColor, accent ? 0.16f : 0.09f), Brand.Alpha(sheenColor, 0f)], [0f, 1f], 90f))
        using (var sp = Round(sheen, rad))
        using (var clip = Round(r, rad))
        {
            var saved = g.Save();
            g.SetClip(clip);
            g.FillPath(sb, sp);
            g.Restore(saved);
        }

        if (accent)
        {
            var rimA = SeasonalTint ? SeasonalRimA : Brand.Cyan;
            var rimB = SeasonalTint ? SeasonalRimB : Brand.Lavender;
            RimStroke(g, r, rad, Brand.Alpha(rimA, 0.72f), Brand.Alpha(rimB, 0.46f), 1.2f, 35f);
            using var inner = new Pen(Brand.Alpha(Color.White, 0.07f), 1f);
            using var ip = Round(RectangleF.Inflate(r, -1.2f, -1.2f), Math.Max(1f, rad - 1.2f));
            g.DrawPath(inner, ip);
        }
        else
        {
            StrokeRound(g, r, rad, SeasonalTint ? Brand.Mix(Brand.Line, SeasonalRimA, 0.30f) : Brand.Line, 1f);
            using var hi = new Pen(Brand.Alpha(Color.White, 0.055f), 1f);
            g.DrawLine(hi, r.X + rad, r.Y + 0.6f, r.Right - rad, r.Y + 0.6f);
        }
    }

    /// <summary>Dark glass panel with a coloured rim — used for hero side panels and popovers.</summary>
    public static void Glass(Graphics g, RectangleF r, float rad, Color top, Color bottom, Color? rim = null, float rimAlpha = 0.5f, float alpha = 1f)
    {
        if (r.Width <= 0 || r.Height <= 0)
            return;
        if (SeasonalTint)
        {
            top = Brand.Mix(top, SeasonalTop, 0.30f);
            bottom = Brand.Mix(bottom, SeasonalBottom, 0.30f);
        }
        FillRound(g, new RectangleF(r.X, r.Y + 3, r.Width, r.Height), rad, Color.FromArgb((int)(70 * alpha), 0, 0, 0));
        using (var body = ClampedBrush(r, [Brand.Alpha(top, alpha), Brand.Alpha(bottom, alpha)], [0f, 1f], 90f))
        using (var p = Round(r, rad))
            g.FillPath(body, p);
        var rc = rim ?? Brand.Line;
        RimStroke(g, r, rad, Brand.Alpha(rc, rimAlpha), Brand.Alpha(Brand.Lavender, rimAlpha * 0.55f), 1f, 40f);
    }

    public static void Divider(Graphics g, float x, float y, float w, Color? c = null)
    {
        if (w <= 0)
            return;
        if (c is { } flat)
        {
            using var pen = new Pen(flat, 1f);
            g.DrawLine(pen, x, y + 0.5f, x + w, y + 0.5f);
            return;
        }
        var r = new RectangleF(x, y, w, 1f);
        using var brush = ClampedBrush(r, [Brand.Alpha(Brand.Line, 0f), Brand.Line, Brand.Alpha(Brand.Line, 0f)], [0f, 0.5f, 1f], 0f);
        g.FillRectangle(brush, r);
    }

    public static void GradientFill(Graphics g, RectangleF r, Color[] colors, float[]? positions, float angle)
    {
        if (r.Width <= 0 || r.Height <= 0)
            return;
        using var brush = ClampedBrush(r, colors, positions, angle);
        g.FillRectangle(brush, r);
    }

    public static void Pill(Graphics g, float x, float y, string text, Color fg, Color bg, float px = 10f, float padX = 9f, float height = 22f, bool dot = false)
    {
        var font = Typo.Font(px, FontStyle.Bold);
        var tw = Typo.Width(g, text, px, FontStyle.Bold);
        var w = tw + padX * 2 + (dot ? 12 : 0);
        var r = new RectangleF(x, y, w, height);
        using (var b = ClampedBrush(r, [Brand.Alpha(Color.White, 0.055f), Brand.Alpha(Color.Black, 0.10f)], null, 90f))
        using (var p = Round(r, height / 2f))
            g.FillPath(b, p);
        FillRound(g, r, height / 2f, bg);
        using (var b2 = ClampedBrush(r, [Brand.Alpha(fg, 0.18f), Brand.Alpha(fg, 0.05f)], null, 90f))
        using (var p2 = Round(r, height / 2f))
            g.FillPath(b2, p2);
        RimStroke(g, r, height / 2f, Brand.Alpha(fg, 0.55f), Brand.Alpha(fg, 0.18f), 1f, 20f);
        var tx = x + padX;
        if (dot)
        {
            GlowDot(g, tx + 3f, y + height / 2f, 3f, fg, 0.55f);
            tx += 12f;
        }
        Typo.Draw(g, text, tx, y + (height - font.GetHeight(g)) / 2f + 1.5f, font, fg);
        _ = w;
    }

    /// <summary>Coloured status dot with a soft halo.</summary>
    public static void GlowDot(Graphics g, float cx, float cy, float radius, Color c, float halo = 0.35f)
    {
        using (var path = new GraphicsPath())
        {
            path.AddEllipse(cx - radius * 3.2f, cy - radius * 3.2f, radius * 6.4f, radius * 6.4f);
            using var hb = new PathGradientBrush(path)
            {
                CenterColor = Brand.Alpha(c, halo),
                SurroundColors = [Brand.Alpha(c, 0f)],
                CenterPoint = new PointF(cx, cy),
            };
            g.FillPath(hb, path);
        }
        using var b = new SolidBrush(c);
        g.FillEllipse(b, cx - radius, cy - radius, radius * 2f, radius * 2f);
    }

    public static float PillWidth(Graphics g, string text, float px = 10f, float padX = 9f, bool dot = false) =>
        Typo.Width(g, text, px, FontStyle.Bold) + padX * 2 + (dot ? 12 : 0);

    /// <summary>Horizontal progress / meter bar.</summary>
    public static void Meter(Graphics g, RectangleF r, float t, Color fill)
    {
        FillRound(g, r, r.Height / 2f, Color.FromArgb(0x1A, 0x25, 0x38));
        t = Math.Clamp(t, 0f, 1f);
        if (t <= 0)
            return;
        var w = Math.Max(r.Height, r.Width * t);
        var bar = new RectangleF(r.X, r.Y, w, r.Height);
        FillRoundGradient(g, bar, r.Height / 2f, [Brand.Alpha(fill, 0.55f), fill], null, 0f);
        var hi = new RectangleF(r.X + r.Height / 2f, r.Y + 1.5f, Math.Max(0, w - r.Height), Math.Max(1f, r.Height * 0.28f));
        FillRound(g, hi, hi.Height / 2f, Brand.Alpha(Color.White, 0.22f));
    }

    public static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double v = bytes;
        var i = 0;
        while (v >= 1024 && i < units.Length - 1)
        {
            v /= 1024;
            i++;
        }
        return i == 0 ? $"{v:0} B" : $"{v:0.0} {units[i]}";
    }

    public static string FormatDuration(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}";
}
