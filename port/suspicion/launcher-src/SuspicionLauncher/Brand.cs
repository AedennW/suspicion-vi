using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace Suspicion.Launcher;

/// <summary>Suspicion VI identity: midnight glass, aurora accents, bundled pixel type, the S mark and the line-icon set.</summary>
internal static class Brand
{
    public const string Name = "SUSPICION";
    public const string Edition = "VI";
    public const string Slogan = "Built to run like it should.";
    public const string WindowTitle = "Suspicion VI";
    public const string Version = "3.0.0";

    public static readonly Color Void = Color.FromArgb(0x05, 0x06, 0x0B);
    public static readonly Color Base = Color.FromArgb(0x08, 0x0C, 0x15);
    public static readonly Color Raised = Color.FromArgb(0x0F, 0x16, 0x24);
    public static readonly Color Overlay = Color.FromArgb(0x16, 0x20, 0x33);
    public static readonly Color Hover = Color.FromArgb(0x1F, 0x2D, 0x47);
    public static readonly Color Line = Color.FromArgb(0x1D, 0x29, 0x40);
    public static readonly Color LineSoft = Color.FromArgb(0x14, 0x1C, 0x2B);
    public static readonly Color Text = Color.FromArgb(0xF7, 0xF9, 0xFF);
    public static readonly Color Text2 = Color.FromArgb(0xC6, 0xD0, 0xE4);
    public static readonly Color Text3 = Color.FromArgb(0x93, 0xA1, 0xBC);
    public static readonly Color Muted = Color.FromArgb(0x65, 0x73, 0x8E);
    public static readonly Color Cyan = Color.FromArgb(0x3F, 0xE7, 0xFF);
    public static readonly Color Azure = Color.FromArgb(0x6E, 0x8B, 0xFF);
    public static readonly Color Lavender = Color.FromArgb(0xB2, 0x8C, 0xFF);
    public static readonly Color Hot = Color.FromArgb(0xFF, 0x5F, 0xD2);
    public static readonly Color CyanDeep = Color.FromArgb(0x1F, 0xA9, 0xDC);
    public static readonly Color SilverTop = Color.FromArgb(0xBD, 0xF7, 0xFF);
    public static readonly Color SilverBot = Color.FromArgb(0x48, 0xB8, 0xFF);
    public static readonly Color Green = Color.FromArgb(0x4C, 0xF0, 0xAE);
    public static readonly Color Amber = Color.FromArgb(0xFF, 0xC9, 0x6E);
    public static readonly Color Rose = Color.FromArgb(0xFF, 0x6E, 0x90);
    public static readonly Color Ink = Color.FromArgb(0x05, 0x08, 0x11);

    public static Color Alpha(Color c, float alpha) =>
        Color.FromArgb((int)Math.Clamp(alpha * 255f, 0, 255), c.R, c.G, c.B);

    public static Color Mix(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t),
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }

    // ---------- S app mark ----------
    /// <summary>Paints the Suspicion S mark on a rounded midnight tile with an aurora rim — same face as the exe icon.</summary>
    public static void DrawAppMark(Graphics g, RectangleF box)
    {
        var side = Math.Min(box.Width, box.Height);
        var x = box.X + (box.Width - side) / 2f;
        var y = box.Y + (box.Height - side) / 2f;
        var tile = new RectangleF(x, y, side, side);
        var rad = side * 0.27f;
        if (side < 8f)
        {
            DrawMark(g, box);
            return;
        }
        using (var halo = new GraphicsPath())
        {
            halo.AddEllipse(x - side * 0.14f, y - side * 0.14f, side * 1.28f, side * 1.28f);
            using var hb = new PathGradientBrush(halo)
            {
                CenterColor = Alpha(Cyan, 0.22f),
                SurroundColors = [Alpha(Cyan, 0f)],
                CenterPoint = new PointF(x + side / 2f, y + side / 2f),
            };
            g.FillPath(hb, halo);
        }
        Ui.FillRoundGradient(g, tile, rad, Color.FromArgb(0x19, 0x23, 0x38), Color.FromArgb(0x06, 0x09, 0x12), 62f);
        using (var rim = new LinearGradientBrush(new RectangleF(x - 1, y - 1, side + 2, side + 2), Alpha(Cyan, 0.9f), Alpha(Lavender, 0.9f), 45f))
        using (var rimPen = new Pen(rim, Math.Max(1f, side * 0.040f)))
        using (var path = Ui.Round(tile, rad))
            g.DrawPath(rimPen, path);
        var inset = side * 0.205f;
        DrawMark(g, new RectangleF(x + inset, y + inset * 0.92f, side - inset * 2f, side - inset * 1.84f));
    }

    /// <summary>Soft aurora halo behind an S mark.</summary>
    public static void DrawMarkHalo(Graphics g, RectangleF box, float strength = 0.32f)
    {
        using var path = new GraphicsPath();
        path.AddEllipse(box.X - box.Width * 0.35f, box.Y - box.Height * 0.30f, box.Width * 1.7f, box.Height * 1.6f);
        using var brush = new PathGradientBrush(path)
        {
            CenterColor = Alpha(Cyan, strength),
            SurroundColors = [Alpha(Lavender, 0f)],
            CenterPoint = new PointF(box.X + box.Width * 0.48f, box.Y + box.Height * 0.52f),
        };
        g.FillPath(brush, path);
    }

    // ---------- S mark ----------
    // View box 42 x 46: a 9.6-unit band on two 9.0-radius arcs centred at (21, 14) and (21, 32), tangent at
    // (21, 23), upper terminal cut at -40 degrees and lower at 140 degrees; point-symmetric about (21, 23).
    private const float MarkW = 42f, MarkH = 46f;
    private static readonly PointF[] S = BuildS();

    private static PointF[] BuildS()
    {
        var pts = new List<PointF>();
        void Arc(float cx, float cy, float r, float a0, float a1)
        {
            var n = Math.Max(1, (int)Math.Round(Math.Abs(a1 - a0) / 7.5f));
            for (var i = 0; i <= n; i++)
            {
                var a = (a0 + (a1 - a0) * i / n) * Math.PI / 180.0;
                pts.Add(new PointF((float)(cx + r * Math.Cos(a)), (float)(cy + r * Math.Sin(a))));
            }
        }
        Arc(21f, 14f, 13.8f, -40f, -270f);
        Arc(21f, 32f, 4.2f, -90f, 140f);
        Arc(21f, 32f, 13.8f, 140f, -90f);
        Arc(21f, 14f, 4.2f, 90f, 320f);
        return pts.ToArray();
    }

    /// <summary>Paints the S mark fitted and centred inside `box`. Gradient = ion cyan to lavender S.</summary>
    public static void DrawMark(Graphics g, RectangleF box, bool gradient = true, Color? solid = null)
    {
        var scale = Math.Min(box.Width / MarkW, box.Height / MarkH);
        var ox = box.X + (box.Width - MarkW * scale) / 2f;
        var oy = box.Y + (box.Height - MarkH * scale) / 2f;
        PointF Map(PointF p) => new(ox + p.X * scale, oy + p.Y * scale);

        var mark = S.Select(Map).ToArray();
        var saved = g.Save();
        try
        {
            if (solid is { } c)
            {
                using var b = new SolidBrush(c);
                g.FillPolygon(b, mark, FillMode.Winding);
            }
            else if (gradient)
            {
                using var b = new LinearGradientBrush(new PointF(ox, oy), new PointF(ox + MarkW * scale, oy + MarkH * scale),
                    Cyan, Lavender);
                var blend = new ColorBlend(3);
                blend.Colors[0] = Cyan;
                blend.Colors[1] = Color.FromArgb(0xEC, 0xF8, 0xFF);
                blend.Colors[2] = Lavender;
                blend.Positions[0] = 0f;
                blend.Positions[1] = 0.5f;
                blend.Positions[2] = 1f;
                b.InterpolationColors = blend;
                g.FillPolygon(b, mark, FillMode.Winding);
            }
            else
            {
                using var b = new SolidBrush(Text);
                g.FillPolygon(b, mark, FillMode.Winding);
            }
        }
        finally
        {
            g.Restore(saved);
        }
    }

    // ---------- seasonal S app marks ----------
    private readonly record struct SeasonPalette(
        Color Top, Color Bottom, Color RimA, Color RimB,
        Color MarkA, Color MarkB, Color Spark, Color Accent, Color Glow);

    private static SeasonPalette PaletteFor(Season season) => season switch
    {
        Season.Winter => new SeasonPalette(
            Color.FromArgb(0x1D, 0x2F, 0x5C), Color.FromArgb(0x0A, 0x14, 0x26),
            Color.FromArgb(0xE8, 0xF7, 0xFF), Color.FromArgb(0x5C, 0xC8, 0xFF),
            Color.FromArgb(0xF4, 0xFB, 0xFF), Color.FromArgb(0x7F, 0xDB, 0xFF),
            Color.FromArgb(0xFF, 0xFF, 0xFF), SeasonAccent(Season.Winter), SeasonAccent2(Season.Winter)),
        Season.Spring => new SeasonPalette(
            Color.FromArgb(0x38, 0x21, 0x46), Color.FromArgb(0x14, 0x24, 0x20),
            Color.FromArgb(0xFF, 0xC2, 0xE2), Color.FromArgb(0x7B, 0xF0, 0xC0),
            Color.FromArgb(0xFF, 0xE3, 0xF2), Color.FromArgb(0x8C, 0xF7, 0xC9),
            Color.FromArgb(0xFF, 0xFF, 0xFF), SeasonAccent(Season.Spring), SeasonAccent2(Season.Spring)),
        Season.Summer => new SeasonPalette(
            Color.FromArgb(0x0B, 0x3B, 0x5A), Color.FromArgb(0x06, 0x20, 0x35),
            Color.FromArgb(0xFF, 0xE4, 0x8F), Color.FromArgb(0x3F, 0xE7, 0xFF),
            Color.FromArgb(0xFF, 0xF3, 0xB0), Color.FromArgb(0x43, 0xE8, 0xFF),
            Color.FromArgb(0xFF, 0xFF, 0xFF), SeasonAccent(Season.Summer), SeasonAccent2(Season.Summer)),
        _ => new SeasonPalette(
            Color.FromArgb(0x4A, 0x24, 0x1A), Color.FromArgb(0x1B, 0x10, 0x1A),
            Color.FromArgb(0xFF, 0xC0, 0x6E), Color.FromArgb(0xFF, 0x6E, 0x6E),
            Color.FromArgb(0xFF, 0xE0, 0xA3), Color.FromArgb(0xFF, 0x8A, 0x4C),
            Color.FromArgb(0xFF, 0xFF, 0xFF), SeasonAccent(Season.Autumn), SeasonAccent2(Season.Autumn)),
    };

    private static void DrawMarkSeason(Graphics g, RectangleF box, Color a, Color mid, Color b)
    {
        var scale = Math.Min(box.Width / MarkW, box.Height / MarkH);
        var ox = box.X + (box.Width - MarkW * scale) / 2f;
        var oy = box.Y + (box.Height - MarkH * scale) / 2f;
        PointF Map(PointF p) => new(ox + p.X * scale, oy + p.Y * scale);
        var mark = S.Select(Map).ToArray();
        using var rb = new LinearGradientBrush(new PointF(ox, oy), new PointF(ox + MarkW * scale, oy + MarkH * scale), a, b);
        var blend = new ColorBlend(3);
        blend.Colors[0] = a;
        blend.Colors[1] = mid;
        blend.Colors[2] = b;
        blend.Positions[0] = 0f;
        blend.Positions[1] = 0.5f;
        blend.Positions[2] = 1f;
        rb.InterpolationColors = blend;
        g.FillPolygon(rb, mark, FillMode.Winding);
    }

    private static void DrawPixelSnowflake(Graphics g, SolidBrush b, float cx, float cy, float arm, Color c, float alpha = 1f)
    {
        b.Color = Alpha(c, alpha);
        var px = Math.Max(1f, arm * 0.55f);
        g.FillRectangle(b, cx - arm, cy - px / 2f, arm * 2f, px);
        g.FillRectangle(b, cx - px / 2f, cy - arm, px, arm * 2f);
        if (arm >= 2.2f)
        {
            g.FillRectangle(b, cx - arm * 0.62f, cy - arm * 0.62f, px, px);
            g.FillRectangle(b, cx + arm * 0.62f - px, cy - arm * 0.62f, px, px);
            g.FillRectangle(b, cx - arm * 0.62f, cy + arm * 0.62f - px, px, px);
            g.FillRectangle(b, cx + arm * 0.62f - px, cy + arm * 0.62f - px, px, px);
        }
    }

    private static void DrawPixelFlower(Graphics g, SolidBrush b, float cx, float cy, float u, Color petal, Color core)
    {
        b.Color = petal;
        g.FillRectangle(b, cx - u * 0.5f, cy - u * 1.5f, u, u);
        g.FillRectangle(b, cx - u * 0.5f, cy + u * 0.5f, u, u);
        g.FillRectangle(b, cx - u * 1.5f, cy - u * 0.5f, u, u);
        g.FillRectangle(b, cx + u * 0.5f, cy - u * 0.5f, u, u);
        b.Color = core;
        g.FillRectangle(b, cx - u * 0.5f, cy - u * 0.5f, u, u);
    }

    private static void DrawPixelLeaf(Graphics g, SolidBrush b, float cx, float cy, float u, Color c, Color vein)
    {
        b.Color = c;
        g.FillPolygon(b,
        [
            new PointF(cx, cy - u), new PointF(cx + u * 0.72f, cy - u * 0.15f),
            new PointF(cx + u * 0.42f, cy + u * 0.72f), new PointF(cx, cy + u * 0.45f),
            new PointF(cx - u * 0.42f, cy + u * 0.72f), new PointF(cx - u * 0.72f, cy - u * 0.15f),
        ], FillMode.Winding);
        b.Color = vein;
        g.FillRectangle(b, cx - Math.Max(0.6f, u * 0.12f), cy - u * 0.35f, Math.Max(1.2f, u * 0.24f), u * 0.95f);
    }

    /// <summary>Season-specific S tile: winter snow + Santa hat, spring blossom, summer sun + waves, autumn leaves.</summary>
    public static void DrawSeasonalAppMark(Graphics g, RectangleF box, Season season)
    {
        var side = Math.Min(box.Width, box.Height);
        var x = box.X + (box.Width - side) / 2f;
        var y = box.Y + (box.Height - side) / 2f;
        var tile = new RectangleF(x, y, side, side);
        var rad = side * 0.27f;
        var pal = PaletteFor(season);

        using (var halo = new GraphicsPath())
        {
            halo.AddEllipse(x - side * 0.15f, y - side * 0.15f, side * 1.30f, side * 1.30f);
            using var hb = new PathGradientBrush(halo)
            {
                CenterColor = Alpha(pal.Glow, 0.32f),
                SurroundColors = [Alpha(pal.Glow, 0f)],
                CenterPoint = new PointF(x + side / 2f, y + side / 2f),
            };
            g.FillPath(hb, halo);
        }

        Ui.FillRoundGradient(g, tile, rad, pal.Top, pal.Bottom, 62f);

        var saved = g.Save();
        try
        {
            using (var clip = Ui.Round(tile, rad))
                g.SetClip(clip, CombineMode.Intersect);
            using var motif = new SolidBrush(Color.White);
            switch (season)
            {
                case Season.Winter:
                    // Snow drift at the foot of the tile and pixel snowflakes in the corners.
                    motif.Color = Color.FromArgb(95, 0xDB, 0xF2, 0xFF);
                    g.FillEllipse(motif, x - side * 0.10f, y + side * 0.80f, side * 0.70f, side * 0.36f);
                    motif.Color = Color.FromArgb(120, 0xF2, 0xFB, 0xFF);
                    g.FillEllipse(motif, x + side * 0.42f, y + side * 0.85f, side * 0.72f, side * 0.30f);
                    DrawPixelSnowflake(g, motif, x + side * 0.17f, y + side * 0.25f, side * 0.075f, Color.FromArgb(0xEC, 0xF8, 0xFF), 0.92f);
                    DrawPixelSnowflake(g, motif, x + side * 0.29f, y + side * 0.42f, side * 0.052f, Color.FromArgb(0xBF, 0xE9, 0xFF), 0.85f);
                    DrawPixelSnowflake(g, motif, x + side * 0.17f, y + side * 0.66f, side * 0.060f, Color.FromArgb(0xEC, 0xF8, 0xFF), 0.9f);
                    DrawPixelSnowflake(g, motif, x + side * 0.83f, y + side * 0.66f, side * 0.072f, Color.FromArgb(0xEC, 0xF8, 0xFF), 0.9f);
                    DrawPixelSnowflake(g, motif, x + side * 0.87f, y + side * 0.42f, side * 0.050f, Color.FromArgb(0xBF, 0xE9, 0xFF), 0.82f);
                    // Tiny gold star in the upper-left.
                    motif.Color = Color.FromArgb(0xFF, 0xD1, 0x66);
                    var sx = x + side * 0.15f;
                    var sy = y + side * 0.42f;
                    var su = side * 0.045f;
                    g.FillRectangle(motif, sx - su, sy - su * 0.35f, su * 2f, su * 0.7f);
                    g.FillRectangle(motif, sx - su * 0.35f, sy - su, su * 0.7f, su * 2f);
                    break;
                case Season.Spring:
                    motif.Color = Color.FromArgb(55, 0xFF, 0xA8, 0xD0);
                    g.FillEllipse(motif, x - side * 0.10f, y - side * 0.08f, side * 0.65f, side * 0.65f);
                    motif.Color = Color.FromArgb(42, 0x7B, 0xF0, 0xC0);
                    g.FillEllipse(motif, x + side * 0.55f, y + side * 0.52f, side * 0.60f, side * 0.55f);
                    // A pixel sprig with leaves in the lower-left.
                    motif.Color = Color.FromArgb(0x6F, 0xD9, 0x9B);
                    g.FillRectangle(motif, x + side * 0.10f, y + side * 0.83f, side * 0.26f, side * 0.050f);
                    g.FillRectangle(motif, x + side * 0.32f, y + side * 0.76f, side * 0.050f, side * 0.12f);
                    g.FillRectangle(motif, x + side * 0.16f, y + side * 0.74f, side * 0.085f, side * 0.055f);
                    motif.Color = Color.FromArgb(0x9A, 0xF7, 0xCB);
                    g.FillRectangle(motif, x + side * 0.22f, y + side * 0.78f, side * 0.085f, side * 0.050f);
                    break;
                case Season.Summer:
                    // Pixel sun in the upper-right with chunky rays.
                    var sunX = x + side * 0.80f;
                    var sunY = y + side * 0.19f;
                    var sunR = side * 0.090f;
                    motif.Color = Color.FromArgb(255, 0xFF, 0xD8, 0x7A);
                    g.FillRectangle(motif, sunX - sunR, sunY - sunR * 0.55f, sunR * 2f, sunR * 1.1f);
                    g.FillRectangle(motif, sunX - sunR * 0.55f, sunY - sunR, sunR * 1.1f, sunR * 2f);
                    motif.Color = Color.FromArgb(255, 0xFF, 0xF3, 0xB0);
                    g.FillRectangle(motif, sunX - sunR * 0.45f, sunY - sunR * 0.45f, sunR * 0.9f, sunR * 0.9f);
                    var rayLen = side * 0.045f;
                    var rayW = side * 0.036f;
                    motif.Color = Color.FromArgb(220, 0xFF, 0xD8, 0x7A);
                    g.FillRectangle(motif, sunX - sunR - rayLen, sunY - rayW / 2f, rayLen * 0.75f, rayW);
                    g.FillRectangle(motif, sunX + sunR + rayLen * 0.25f, sunY - rayW / 2f, rayLen * 0.75f, rayW);
                    g.FillRectangle(motif, sunX - rayW / 2f, sunY - sunR - rayLen, rayW, rayLen * 0.75f);
                    g.FillRectangle(motif, sunX - rayW / 2f, sunY + sunR + rayLen * 0.25f, rayW, rayLen * 0.75f);
                    // Aqua pixel waves along the bottom.
                    motif.Color = Color.FromArgb(130, 0x3F, 0xE7, 0xFF);
                    for (var i = 0; i < 3; i++)
                    {
                        var wx = x + side * (0.08f + i * 0.24f);
                        var wy = y + side * (0.84f - (i % 2) * 0.045f);
                        g.FillRectangle(motif, wx, wy, side * 0.24f, side * 0.042f);
                        g.FillRectangle(motif, wx + side * 0.06f, wy - side * 0.045f, side * 0.12f, side * 0.045f);
                    }
                    break;
                default:
                    // Autumn leaf bed along the bottom.
                    motif.Color = Color.FromArgb(85, 0xFF, 0x8A, 0x4C);
                    g.FillEllipse(motif, x - side * 0.08f, y + side * 0.82f, side * 0.75f, side * 0.30f);
                    g.FillEllipse(motif, x + side * 0.42f, y + side * 0.86f, side * 0.74f, side * 0.26f);
                    DrawPixelLeaf(g, motif, x + side * 0.18f, y + side * 0.27f, side * 0.095f,
                        Color.FromArgb(0xFF, 0xB0, 0x5A), Color.FromArgb(0xFF, 0xE0, 0xA3));
                    DrawPixelLeaf(g, motif, x + side * 0.84f, y + side * 0.24f, side * 0.085f,
                        Color.FromArgb(0xFF, 0x7A, 0x5C), Color.FromArgb(0xFF, 0xD1, 0x8A));
                    DrawPixelLeaf(g, motif, x + side * 0.83f, y + side * 0.68f, side * 0.092f,
                        Color.FromArgb(0xFF, 0xC0, 0x6E), Color.FromArgb(0xFF, 0xE8, 0xB0));
                    DrawPixelLeaf(g, motif, x + side * 0.19f, y + side * 0.76f, side * 0.082f,
                        Color.FromArgb(0xFF, 0x9A, 0x4C), Color.FromArgb(0xFF, 0xD1, 0x8A));
                    break;
            }
        }
        finally
        {
            g.Restore(saved);
        }

        using (var rim = new LinearGradientBrush(new RectangleF(x - 1, y - 1, side + 2, side + 2), Alpha(pal.RimA, 0.95f), Alpha(pal.RimB, 0.95f), 45f))
        using (var rimPen = new Pen(rim, Math.Max(1f, side * 0.042f)))
        using (var path = Ui.Round(tile, rad))
            g.DrawPath(rimPen, path);

        var inset = side * 0.205f;
        var markBox = new RectangleF(x + inset, y + inset * 0.92f, side - inset * 2f, side - inset * 1.84f);
        DrawMarkSeason(g, markBox, pal.MarkA, Color.FromArgb(0xFF, 0xFF, 0xFF), pal.MarkB);

        if (season == Season.Winter)
        {
            // Pixel Santa hat seated on the S's upper-right terminal. Coordinates are the mark's own 42 x 46 view
            // box, mirrored from the engine's logo.rs WINTER_HAT table (checked by the_winter_hat_matches_the_launcher_mark):
            // the brim bottom (v 5.2) and the pom's right edge (u 31.6) line up with the terminal's outer corner at
            // (31.57, 5.13), so the hat ends with the S instead of hanging past it.
            var hatScale = Math.Min(markBox.Width / MarkW, markBox.Height / MarkH);
            var hx = markBox.X + (markBox.Width - MarkW * hatScale) / 2f;
            var hy = markBox.Y + (markBox.Height - MarkH * hatScale) / 2f;
            void Hat(float u0, float v0, float u1, float v1, Color c)
            {
                using var brush = new SolidBrush(c);
                g.FillRectangle(brush, hx + u0 * hatScale, hy + v0 * hatScale, (u1 - u0) * hatScale, (v1 - v0) * hatScale);
            }
            var hatRed = Color.FromArgb(0xE2, 0x3B, 0x4C);
            var hatWhite = Color.FromArgb(0xF8, 0xFB, 0xFF);
            Hat(21.2f, -1.6f, 30.6f, 1.6f, hatRed);
            Hat(23.6f, -4.2f, 31.0f, -1.2f, hatRed);
            Hat(26.6f, -6.6f, 31.4f, -3.8f, hatRed);
            Hat(19.6f, 1.2f, 31.6f, 5.2f, hatWhite);
            Hat(28.4f, -7.0f, 31.6f, -3.8f, hatWhite);
        }
        else if (season == Season.Spring)
        {
            using var fb = new SolidBrush(Color.White);
            DrawPixelFlower(g, fb, x + side * 0.82f, y + side * 0.18f, side * 0.058f,
                Color.FromArgb(0xFF, 0xC6, 0xE4), Color.FromArgb(0xFF, 0xE8, 0x9A));
            DrawPixelFlower(g, fb, x + side * 0.18f, y + side * 0.79f, side * 0.050f,
                Color.FromArgb(0xFF, 0xF0, 0xF8), Color.FromArgb(0xFF, 0xD8, 0x7A));
            DrawPixelFlower(g, fb, x + side * 0.20f, y + side * 0.27f, side * 0.040f,
                Color.FromArgb(0xFF, 0xB4, 0xDC), Color.FromArgb(0xFF, 0xE8, 0x9A));
        }
    }

    internal static Color SeasonShadeTop(Season season) => PaletteFor(season).Top;
    internal static Color SeasonShadeBottom(Season season) => PaletteFor(season).Bottom;

    public static Color SeasonAccent(Season season) => season switch
    {
        Season.Winter => Color.FromArgb(0xBF, 0xE9, 0xFF),
        Season.Spring => Color.FromArgb(0xFF, 0xB4, 0xDC),
        Season.Summer => Color.FromArgb(0xFF, 0xD8, 0x7A),
        _ => Color.FromArgb(0xFF, 0xB0, 0x5A),
    };

    public static Color SeasonAccent2(Season season) => season switch
    {
        Season.Winter => Color.FromArgb(0xFF, 0x7A, 0x7A),
        Season.Spring => Color.FromArgb(0x8C, 0xF7, 0xC9),
        Season.Summer => Color.FromArgb(0x3F, 0xE7, 0xFF),
        _ => Color.FromArgb(0xFF, 0x8A, 0x4C),
    };

    public static string SeasonLabel(Season season) => season switch
    {
        Season.Winter => "WINTER",
        Season.Spring => "SPRING",
        Season.Summer => "SUMMER",
        _ => "AUTUMN",
    };

    /// <summary>Season-tinted aurora wash and faint pixel motifs over the base app backdrop, confined to the content field.</summary>
    public static void DrawSeasonalAppBackdrop(Graphics g, float w, float h, Season season)
    {
        if (w <= 8f || h <= 8f)
            return;
        var field = new RectangleF(ShellView.SidebarW, ShellView.TopH, w - ShellView.SidebarW, h - ShellView.TopH - ShellView.StatusH);
        if (field.Width <= 8f || field.Height <= 8f)
            return;
        var pal = PaletteFor(season);
        var saved = g.Save();
        try
        {
            g.SetClip(field, CombineMode.Intersect);

            // Seasonal aurora pools replace the neutral cast with the season palette (soft, never over the cards).
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(field.X - 280f, field.Y - 250f, 820f, 660f);
                using var b = new PathGradientBrush(path)
                {
                    CenterColor = Alpha(pal.Glow, 0.20f),
                    SurroundColors = [Alpha(pal.Glow, 0f)],
                    CenterPoint = new PointF(field.X + 130f, field.Y + 60f),
                };
                g.FillPath(b, path);
            }
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(w * 0.36f, -330f, 800f, 580f);
                using var b = new PathGradientBrush(path)
                {
                    CenterColor = Alpha(pal.Accent, 0.13f),
                    SurroundColors = [Alpha(pal.Accent, 0f)],
                    CenterPoint = new PointF(w * 0.36f + 400f, -40f),
                };
                g.FillPath(b, path);
            }
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(field.Right - 560f, field.Bottom - 380f, 820f, 640f);
                using var b = new PathGradientBrush(path)
                {
                    CenterColor = Alpha(pal.RimB, 0.16f),
                    SurroundColors = [Alpha(pal.RimB, 0f)],
                    CenterPoint = new PointF(field.Right - 150f, field.Bottom - 60f),
                };
                g.FillPath(b, path);
            }

            using var motif = new SolidBrush(Color.White);
            var rnd = new Random(0x5EA50 + (int)season * 977);
            switch (season)
            {
                case Season.Winter:
                {
                    motif.Color = Color.FromArgb(18, 0xDB, 0xF2, 0xFF);
                    g.FillEllipse(motif, field.X - 40f, field.Bottom - 42f, field.Width * 0.60f, 78f);
                    g.FillEllipse(motif, field.X + field.Width * 0.46f, field.Bottom - 30f, field.Width * 0.62f, 64f);
                    for (var i = 0; i < 18; i++)
                    {
                        var left = i % 2 == 0;
                        var x = left ? field.X + 16f + (float)rnd.NextDouble() * 120f : field.Right - 16f - (float)rnd.NextDouble() * 120f;
                        var y = field.Y + 20f + (float)rnd.NextDouble() * Math.Max(1f, field.Height - 56f);
                        var arm = 3.0f + (float)rnd.NextDouble() * 3.6f;
                        var c = i % 3 == 0 ? Color.FromArgb(0xEC, 0xF8, 0xFF) : i % 3 == 1 ? Color.FromArgb(0xBF, 0xE9, 0xFF) : Color.White;
                        DrawPixelSnowflake(g, motif, x, y, arm, c, 0.12f + (float)rnd.NextDouble() * 0.10f);
                    }
                    for (var i = 0; i < 26; i++)
                    {
                        var x = field.X + 10f + (float)rnd.NextDouble() * Math.Max(1f, field.Width - 20f);
                        var y = field.Y + 10f + (float)rnd.NextDouble() * Math.Max(1f, field.Height - 20f);
                        motif.Color = Color.FromArgb((int)(26 + rnd.NextDouble() * 30), 0xEC, 0xF8, 0xFF);
                        var s = 1.4f + (float)rnd.NextDouble() * 1.4f;
                        g.FillRectangle(motif, x, y, s, s);
                    }
                    break;
                }
                case Season.Spring:
                {
                    motif.Color = Color.FromArgb(18, 0x7B, 0xF0, 0xC0);
                    g.FillEllipse(motif, field.X - 30f, field.Bottom - 40f, field.Width * 0.58f, 72f);
                    g.FillEllipse(motif, field.X + field.Width * 0.50f, field.Bottom - 30f, field.Width * 0.58f, 60f);
                    for (var i = 0; i < 16; i++)
                    {
                        var left = i % 2 == 0;
                        var x = left ? field.X + 22f + (float)rnd.NextDouble() * 130f : field.Right - 22f - (float)rnd.NextDouble() * 130f;
                        var y = field.Y + 26f + (float)rnd.NextDouble() * Math.Max(1f, field.Height - 64f);
                        var u = 3.0f + (float)rnd.NextDouble() * 2.6f;
                        var petal = i % 3 == 0 ? Color.FromArgb(40, 0xFF, 0xC6, 0xE4) : i % 3 == 1 ? Color.FromArgb(40, 0xFF, 0xF0, 0xF8) : Color.FromArgb(36, 0xFF, 0xB4, 0xDC);
                        DrawPixelFlower(g, motif, x, y, u, petal, Color.FromArgb(58, 0xFF, 0xE8, 0x9A));
                    }
                    for (var i = 0; i < 24; i++)
                    {
                        var x = field.X + 10f + (float)rnd.NextDouble() * Math.Max(1f, field.Width - 20f);
                        var y = field.Y + 10f + (float)rnd.NextDouble() * Math.Max(1f, field.Height - 20f);
                        motif.Color = i % 2 == 0 ? Color.FromArgb(34, 0xFF, 0xA8, 0xD0) : Color.FromArgb(26, 0x8C, 0xF7, 0xC9);
                        var sW = 2.4f + (float)rnd.NextDouble() * 2.2f;
                        g.FillRectangle(motif, x, y, sW, 1.6f);
                    }
                    break;
                }
                case Season.Summer:
                {
                    // Warm sunlit corner wash from the top-right, plus aqua swells along the bottom edge.
                    using (var rays = new LinearGradientBrush(new RectangleF(field.Right - 460f, field.Y - 60f, 460f, 380f), Color.FromArgb(26, 0xFF, 0xD8, 0x7A), Color.FromArgb(0, 0xFF, 0xD8, 0x7A), 60f))
                        g.FillRectangle(rays, field.Right - 460f, field.Y - 60f, 460f, 380f);
                    for (var i = 0; i < 12; i++)
                    {
                        var left = i % 2 == 0;
                        var x = left ? field.X + 18f + (float)rnd.NextDouble() * 90f : field.Right - 18f - (float)rnd.NextDouble() * 90f;
                        var y = field.Y + 24f + (float)rnd.NextDouble() * Math.Max(1f, field.Height - 60f);
                        var u = 3.4f + (float)rnd.NextDouble() * 3.4f;
                        motif.Color = Color.FromArgb(40, 0xFF, 0xD8, 0x7A);
                        g.FillRectangle(motif, x - u, y - u * 0.24f, u * 2f, u * 0.48f);
                        g.FillRectangle(motif, x - u * 0.24f, y - u, u * 0.48f, u * 2f);
                    }
                    for (var row = 0; row < 2; row++)
                    {
                        var wy = field.Bottom - 14f - row * 8f;
                        motif.Color = Color.FromArgb(row == 0 ? 30 : 20, 0x3F, 0xE7, 0xFF);
                        for (var x = field.X - 10f + row * 22f; x < field.Right; x += 46f)
                        {
                            g.FillRectangle(motif, x, wy, 26f, 2.6f);
                            g.FillRectangle(motif, x + 7f, wy - 2.6f, 12f, 2.6f);
                        }
                    }
                    break;
                }
                default:
                {
                    motif.Color = Color.FromArgb(18, 0xFF, 0x8A, 0x4C);
                    g.FillEllipse(motif, field.X - 40f, field.Bottom - 44f, field.Width * 0.62f, 80f);
                    g.FillEllipse(motif, field.X + field.Width * 0.48f, field.Bottom - 32f, field.Width * 0.58f, 66f);
                    for (var i = 0; i < 16; i++)
                    {
                        var left = i % 2 == 0;
                        var x = left ? field.X + 22f + (float)rnd.NextDouble() * 120f : field.Right - 22f - (float)rnd.NextDouble() * 120f;
                        var y = field.Y + 26f + (float)rnd.NextDouble() * Math.Max(1f, field.Height - 64f);
                        var u = 4.2f + (float)rnd.NextDouble() * 3.8f;
                        var (c, vein) = i % 3 == 0
                            ? (Color.FromArgb(42, 0xFF, 0xB0, 0x5A), Color.FromArgb(36, 0xFF, 0xE0, 0xA3))
                            : i % 3 == 1
                                ? (Color.FromArgb(42, 0xFF, 0x7A, 0x5C), Color.FromArgb(34, 0xFF, 0xD1, 0x8A))
                                : (Color.FromArgb(42, 0xFF, 0xC0, 0x6E), Color.FromArgb(34, 0xFF, 0xE8, 0xB0));
                        DrawPixelLeaf(g, motif, x, y, u, c, vein);
                    }
                    for (var i = 0; i < 22; i++)
                    {
                        var x = field.X + 10f + (float)rnd.NextDouble() * Math.Max(1f, field.Width - 20f);
                        var y = field.Y + 10f + (float)rnd.NextDouble() * Math.Max(1f, field.Height - 20f);
                        motif.Color = i % 2 == 0 ? Color.FromArgb(30, 0xFF, 0x8A, 0x4C) : Color.FromArgb(24, 0xFF, 0xD1, 0x8A);
                        var s = 1.6f + (float)rnd.NextDouble() * 1.6f;
                        g.FillRectangle(motif, x, y, s * 1.6f, s);
                    }
                    break;
                }
            }
        }
        finally
        {
            g.Restore(saved);
        }
    }

    /// <summary>Cached sidebar brand card backdrop: season-tinted glass with faint seasonal motifs behind the logo.</summary>
    public static void DrawSeasonalBrandBackdrop(Graphics g, RectangleF card, Season season)
    {
        if (card.Width <= 2f || card.Height <= 2f)
            return;
        var rad = Math.Min(14f, card.Height / 2f);
        var pal = PaletteFor(season);
        var saved = g.Save();
        try
        {
            using (var clip = Ui.Round(card, rad))
                g.SetClip(clip, CombineMode.Intersect);
            using (var bg = new LinearGradientBrush(
                new RectangleF(card.X - 1f, card.Y - 1f, card.Width + 2f, card.Height + 2f),
                pal.Top, pal.Bottom, 64f))
                g.FillRectangle(bg, card);

            using var motif = new SolidBrush(Color.White);
            switch (season)
            {
                case Season.Winter:
                {
                    using var halo = new GraphicsPath();
                    halo.AddEllipse(card.X - card.Width * 0.18f, card.Y - card.Height * 0.55f, card.Width * 0.80f, card.Height * 1.50f);
                    using var hb = new PathGradientBrush(halo)
                    {
                        CenterColor = Color.FromArgb(46, 0xBF, 0xE9, 0xFF),
                        SurroundColors = [Color.FromArgb(0, 0xBF, 0xE9, 0xFF)],
                        CenterPoint = new PointF(card.X + card.Width * 0.22f, card.Y + card.Height * 0.20f),
                    };
                    g.FillPath(hb, halo);
                    motif.Color = Color.FromArgb(28, 0xDB, 0xF2, 0xFF);
                    g.FillEllipse(motif, card.X - card.Width * 0.10f, card.Bottom - card.Height * 0.30f, card.Width * 0.78f, card.Height * 0.62f);
                    motif.Color = Color.FromArgb(22, 0xF2, 0xFB, 0xFF);
                    g.FillEllipse(motif, card.X + card.Width * 0.50f, card.Bottom - card.Height * 0.22f, card.Width * 0.62f, card.Height * 0.48f);
                    DrawPixelSnowflake(g, motif, card.Right - 22f, card.Y + 15f, 3.8f, Color.FromArgb(0xEC, 0xF8, 0xFF), 0.34f);
                    DrawPixelSnowflake(g, motif, card.Right - 42f, card.Y + 44f, 3.0f, Color.FromArgb(0xBF, 0xE9, 0xFF), 0.28f);
                    DrawPixelSnowflake(g, motif, card.Right - 15f, card.Bottom - 13f, 2.6f, Color.FromArgb(0xEC, 0xF8, 0xFF), 0.32f);
                    motif.Color = Color.FromArgb(190, 0xFF, 0xD1, 0x66);
                    g.FillRectangle(motif, card.Right - 58f, card.Y + 9f, 2f, 5f);
                    g.FillRectangle(motif, card.Right - 60.5f, card.Y + 11.5f, 7f, 2f);
                    break;
                }
                case Season.Spring:
                {
                    motif.Color = Color.FromArgb(34, 0xFF, 0xA8, 0xD0);
                    g.FillEllipse(motif, card.Right - 62f, card.Y - 22f, 78f, 62f);
                    motif.Color = Color.FromArgb(26, 0x7B, 0xF0, 0xC0);
                    g.FillEllipse(motif, card.Right - 38f, card.Bottom - 22f, 62f, 40f);
                    DrawPixelFlower(g, motif, card.Right - 20f, card.Y + 17f, 5.2f,
                        Color.FromArgb(155, 0xFF, 0xC6, 0xE4), Color.FromArgb(200, 0xFF, 0xE8, 0x9A));
                    DrawPixelFlower(g, motif, card.Right - 44f, card.Bottom - 16f, 4.2f,
                        Color.FromArgb(150, 0xFF, 0xF0, 0xF8), Color.FromArgb(190, 0xFF, 0xD8, 0x7A));
                    motif.Color = Color.FromArgb(95, 0x8F, 0xE8, 0xB5);
                    g.FillRectangle(motif, card.Right - 36f, card.Bottom - 12f, 18f, 2f);
                    g.FillRectangle(motif, card.Right - 30f, card.Bottom - 17f, 2f, 8f);
                    break;
                }
                case Season.Summer:
                {
                    using var halo = new GraphicsPath();
                    halo.AddEllipse(card.Right - 74f, card.Y - 36f, 96f, 84f);
                    using var hb = new PathGradientBrush(halo)
                    {
                        CenterColor = Color.FromArgb(84, 0xFF, 0xD8, 0x7A),
                        SurroundColors = [Color.FromArgb(0, 0xFF, 0xD8, 0x7A)],
                        CenterPoint = new PointF(card.Right - 26f, card.Y + 10f),
                    };
                    g.FillPath(hb, halo);
                    motif.Color = Color.FromArgb(230, 0xFF, 0xD8, 0x7A);
                    g.FillRectangle(motif, card.Right - 32f, card.Y + 5f, 13f, 13f);
                    motif.Color = Color.FromArgb(255, 0xFF, 0xF3, 0xB0);
                    g.FillRectangle(motif, card.Right - 29f, card.Y + 8f, 7f, 7f);
                    motif.Color = Color.FromArgb(58, 0x3F, 0xE7, 0xFF);
                    for (var i = 0; i < 3; i++)
                    {
                        var wx = card.Right - 64f + i * 22f;
                        var wy = card.Bottom - 12f - (i % 2) * 4f;
                        g.FillRectangle(motif, wx, wy, 22f, 3f);
                        g.FillRectangle(motif, wx + 5f, wy - 3f, 12f, 3f);
                    }
                    break;
                }
                default:
                {
                    motif.Color = Color.FromArgb(36, 0xFF, 0x8A, 0x4C);
                    g.FillEllipse(motif, card.Right - 68f, card.Bottom - 28f, 78f, 46f);
                    DrawPixelLeaf(g, motif, card.Right - 22f, card.Y + 18f, 7f,
                        Color.FromArgb(155, 0xFF, 0x7A, 0x5C), Color.FromArgb(200, 0xFF, 0xD1, 0x8A));
                    DrawPixelLeaf(g, motif, card.Right - 48f, card.Bottom - 15f, 5.6f,
                        Color.FromArgb(145, 0xFF, 0xB0, 0x5A), Color.FromArgb(190, 0xFF, 0xE0, 0xA3));
                    DrawPixelLeaf(g, motif, card.Right - 13f, card.Bottom - 22f, 4.6f,
                        Color.FromArgb(140, 0xFF, 0x9A, 0x4C), Color.FromArgb(185, 0xFF, 0xD1, 0x8A));
                    break;
                }
            }
        }
        finally
        {
            g.Restore(saved);
        }

        using var rim = new LinearGradientBrush(
            new RectangleF(card.X - 1f, card.Y - 1f, card.Width + 2f, card.Height + 2f),
            Alpha(pal.RimA, 0.56f), Alpha(pal.RimB, 0.34f), 24f);
        using var rimPen = new Pen(rim, 1f);
        using var path = Ui.Round(card, rad);
        g.DrawPath(rimPen, path);
    }

    /// <summary>Season-tinted wash and faint motifs for the Home hero card behind the wordmark and controls.</summary>
    public static void DrawSeasonalHeroBackdrop(Graphics g, RectangleF hero, Season season)
    {
        if (hero.Width <= 8f || hero.Height <= 8f)
            return;
        var pal = PaletteFor(season);
        var saved = g.Save();
        try
        {
            using (var clip = Ui.Round(hero, 16))
                g.SetClip(clip, CombineMode.Intersect);

            var washW = Math.Min(hero.Width * 0.72f, 760f);
            using (var wash = new LinearGradientBrush(
                new RectangleF(hero.X - 1f, hero.Y - 1f, washW + 1f, hero.Height + 2f),
                Alpha(pal.Top, 0.56f), Alpha(pal.Bottom, 0f), 0f))
                g.FillRectangle(wash, hero.X, hero.Y, washW, hero.Height);

            using (var floor = new LinearGradientBrush(
                new RectangleF(hero.X - 1f, hero.Bottom - 96f, hero.Width + 2f, 97f),
                Alpha(pal.Bottom, 0f), Alpha(pal.Bottom, 0.58f), 90f))
                g.FillRectangle(floor, hero.X, hero.Bottom - 96f, hero.Width, 96f);

            using (var halo = new GraphicsPath())
            {
                halo.AddEllipse(hero.X - 120f, hero.Y - 150f, 540f, 460f);
                using var hb = new PathGradientBrush(halo)
                {
                    CenterColor = Alpha(pal.Glow, 0.20f),
                    SurroundColors = [Alpha(pal.Glow, 0f)],
                    CenterPoint = new PointF(hero.X + 126f, hero.Y + 118f),
                };
                g.FillPath(hb, halo);
            }

            using var motif = new SolidBrush(Color.White);
            switch (season)
            {
                case Season.Winter:
                    motif.Color = Color.FromArgb(22, 0xDB, 0xF2, 0xFF);
                    g.FillEllipse(motif, hero.X - 50f, hero.Bottom - 30f, 330f, 86f);
                    motif.Color = Color.FromArgb(18, 0xF2, 0xFB, 0xFF);
                    g.FillEllipse(motif, hero.X + 190f, hero.Bottom - 22f, 390f, 62f);
                    DrawPixelSnowflake(g, motif, hero.X + 27f, hero.Y + 26f, 7.4f, Color.FromArgb(0xEC, 0xF8, 0xFF), 0.36f);
                    DrawPixelSnowflake(g, motif, hero.X + 184f, hero.Bottom - 28f, 6.2f, Color.FromArgb(0xBF, 0xE9, 0xFF), 0.34f);
                    DrawPixelSnowflake(g, motif, hero.X + 604f, hero.Y + 26f, 5.2f, Color.FromArgb(0xEC, 0xF8, 0xFF), 0.24f);
                    motif.Color = Color.FromArgb(190, 0xFF, 0xD1, 0x66);
                    g.FillRectangle(motif, hero.X + 19f, hero.Y + 105f, 2f, 9f);
                    g.FillRectangle(motif, hero.X + 15.5f, hero.Y + 108.5f, 9f, 2f);
                    g.FillRectangle(motif, hero.X + 88f, hero.Y + 18f, 2f, 8f);
                    g.FillRectangle(motif, hero.X + 85f, hero.Y + 21f, 8f, 2f);
                    break;
                case Season.Spring:
                    motif.Color = Color.FromArgb(34, 0xFF, 0xA8, 0xD0);
                    g.FillEllipse(motif, hero.X - 60f, hero.Bottom - 34f, 260f, 90f);
                    motif.Color = Color.FromArgb(26, 0x7B, 0xF0, 0xC0);
                    g.FillEllipse(motif, hero.X + 510f, hero.Y - 30f, 220f, 120f);
                    DrawPixelFlower(g, motif, hero.X + 25f, hero.Y + 26f, 8.2f,
                        Color.FromArgb(190, 0xFF, 0xC6, 0xE4), Color.FromArgb(225, 0xFF, 0xE8, 0x9A));
                    DrawPixelFlower(g, motif, hero.X + 178f, hero.Bottom - 28f, 6.4f,
                        Color.FromArgb(180, 0xFF, 0xF0, 0xF8), Color.FromArgb(215, 0xFF, 0xD8, 0x7A));
                    DrawPixelFlower(g, motif, hero.X + 600f, hero.Y + 24f, 5.4f,
                        Color.FromArgb(150, 0xFF, 0xC6, 0xE4), Color.FromArgb(190, 0xFF, 0xE8, 0x9A));
                    motif.Color = Color.FromArgb(70, 0x8F, 0xE8, 0xB5);
                    g.FillRectangle(motif, hero.X + 38f, hero.Bottom - 16f, 24f, 2.4f);
                    g.FillRectangle(motif, hero.X + 48f, hero.Bottom - 23f, 2.4f, 11f);
                    break;
                case Season.Summer:
                    using (var sun = new GraphicsPath())
                    {
                        sun.AddEllipse(hero.X - 70f, hero.Y - 70f, 240f, 240f);
                        using var sb = new PathGradientBrush(sun)
                        {
                            CenterColor = Color.FromArgb(84, 0xFF, 0xD8, 0x7A),
                            SurroundColors = [Color.FromArgb(0, 0xFF, 0xD8, 0x7A)],
                            CenterPoint = new PointF(hero.X + 48f, hero.Y + 48f),
                        };
                        g.FillPath(sb, sun);
                    }
                    motif.Color = Color.FromArgb(200, 0xFF, 0xD8, 0x7A);
                    g.FillRectangle(motif, hero.X + 16f, hero.Y + 16f, 15f, 15f);
                    motif.Color = Color.FromArgb(230, 0xFF, 0xF3, 0xB0);
                    g.FillRectangle(motif, hero.X + 20f, hero.Y + 20f, 7f, 7f);
                    motif.Color = Color.FromArgb(64, 0x3F, 0xE7, 0xFF);
                    for (var i = 0; i < 4; i++)
                    {
                        var wx = hero.X + 16f + i * 48f;
                        var wy = hero.Bottom - 14f - (i % 2) * 4f;
                        g.FillRectangle(motif, wx, wy, 42f, 3f);
                        g.FillRectangle(motif, wx + 9f, wy - 3f, 22f, 3f);
                    }
                    DrawPixelSnowflake(g, motif, hero.X + 600f, hero.Y + 24f, 5.2f, Color.FromArgb(0xFF, 0xD8, 0x7A), 0.32f);
                    break;
                default:
                    motif.Color = Color.FromArgb(34, 0xFF, 0x8A, 0x4C);
                    g.FillEllipse(motif, hero.X - 50f, hero.Bottom - 28f, 280f, 84f);
                    motif.Color = Color.FromArgb(24, 0xFF, 0xB0, 0x5A);
                    g.FillEllipse(motif, hero.X + 500f, hero.Y - 20f, 230f, 96f);
                    DrawPixelLeaf(g, motif, hero.X + 26f, hero.Y + 28f, 11f,
                        Color.FromArgb(190, 0xFF, 0xB0, 0x5A), Color.FromArgb(220, 0xFF, 0xE0, 0xA3));
                    DrawPixelLeaf(g, motif, hero.X + 178f, hero.Bottom - 28f, 9f,
                        Color.FromArgb(180, 0xFF, 0x7A, 0x5C), Color.FromArgb(215, 0xFF, 0xD1, 0x8A));
                    DrawPixelLeaf(g, motif, hero.X + 604f, hero.Y + 24f, 7.6f,
                        Color.FromArgb(155, 0xFF, 0xC0, 0x6E), Color.FromArgb(195, 0xFF, 0xE8, 0xB0));
                    break;
            }
        }
        finally
        {
            g.Restore(saved);
        }
    }

    /// <summary>Animated seasonal particles around the brand tile (snow, petals, sun glints + rain, leaves).</summary>
    public static void DrawSeasonalAppFx(Graphics g, RectangleF box, Season season, float now)
    {
        var side = Math.Min(box.Width, box.Height);
        var x = box.X + (box.Width - side) / 2f;
        var y = box.Y + (box.Height - side) / 2f;
        var cx = x + side / 2f;
        var cy = y + side / 2f;
        using var b = new SolidBrush(Color.White);
        var twoPi = MathF.PI * 2f;
        float Frac(float v) => v - MathF.Floor(v);
        switch (season)
        {
            case Season.Winter:
                for (var i = 0; i < 10; i++)
                {
                    var cyc = Frac(now * 0.20f + i * 0.137f);
                    var px = cx + MathF.Sin(now * 0.9f + i * 1.9f) * side * 0.62f;
                    var py = y - 3f + cyc * (side + 8f);
                    var fade = MathF.Sin(cyc * MathF.PI);
                    var size = 1.6f + (i % 3) * 0.5f;
                    if (i % 3 == 0)
                        DrawPixelSnowflake(g, b, px, py, size * 1.9f, Color.FromArgb(0xF2, 0xFB, 0xFF), 0.35f + 0.6f * fade);
                    else
                    {
                        b.Color = Color.FromArgb((int)((0.35f + 0.55f * fade) * 255f), 0xEC, 0xF8, 0xFF);
                        g.FillRectangle(b, px - size / 2f, py - size / 2f, size, size);
                    }
                }
                break;
            case Season.Spring:
                for (var i = 0; i < 9; i++)
                {
                    var a = now * 0.55f + i * (twoPi / 9f);
                    var px = cx + MathF.Cos(a) * (side * 0.62f + (i % 2) * 3f);
                    var py = cy + MathF.Sin(a * 1.35f + i * 0.7f) * side * 0.58f;
                    var alpha = 110 + (int)(90 * MathF.Abs(MathF.Sin(now * 1.6f + i)));
                    var c = i % 3 == 0 ? Color.FromArgb(0xC8, 0xFF, 0xFF) : i % 3 == 1 ? Color.FromArgb(0xFF, 0xC6, 0xE4) : Color.FromArgb(0xFF, 0xA8, 0xD0);
                    b.Color = Color.FromArgb(alpha, c);
                    g.FillRectangle(b, px - 2f, py - 1f, 4f, 2f);
                    g.FillRectangle(b, px - 1f, py - 2.5f, 2f, 2f);
                }
                break;
            case Season.Summer:
                for (var i = 0; i < 4; i++)
                {
                    var cyc = Frac(now * 0.62f + i * 0.26f);
                    var px = cx + (-side * 0.58f + i * side * 0.37f) + MathF.Sin(now * 2f + i) * 1.5f;
                    var py = y - 4f + cyc * (side + 10f);
                    var fade = MathF.Sin(cyc * MathF.PI);
                    b.Color = Color.FromArgb((int)((0.25f + 0.6f * fade) * 255f), 0x6F, 0xE8, 0xFF);
                    g.FillRectangle(b, px - 1f, py - 2.5f, 2.2f, 5f);
                }
                for (var i = 0; i < 6; i++)
                {
                    var a = now * 0.42f + i * (twoPi / 6f);
                    var px = cx + MathF.Cos(a) * side * 0.64f;
                    var py = cy + MathF.Sin(a) * side * 0.58f;
                    var tw = 0.35f + 0.65f * MathF.Abs(MathF.Sin(now * 2.6f + i * 1.3f));
                    var s = 1.8f + (i % 2) * 0.9f;
                    b.Color = Color.FromArgb((int)(tw * 240f), 0xFF, 0xD8, 0x7A);
                    g.FillRectangle(b, px - s, py - s * 0.35f, s * 2f, s * 0.7f);
                    g.FillRectangle(b, px - s * 0.35f, py - s, s * 0.7f, s * 2f);
                }
                break;
            default:
                for (var i = 0; i < 8; i++)
                {
                    var cyc = Frac(now * 0.17f + i * 0.163f);
                    var px = cx + MathF.Sin(now * 0.85f + i * 2.2f) * side * 0.62f;
                    var py = y - 3f + cyc * (side + 8f);
                    var fade = MathF.Sin(cyc * MathF.PI);
                    var c = i % 3 == 0 ? Color.FromArgb(0xFF, 0xC0, 0x6E) : i % 3 == 1 ? Color.FromArgb(0xFF, 0x8A, 0x4C) : Color.FromArgb(0xFF, 0xB0, 0x5A);
                    b.Color = Color.FromArgb((int)((0.30f + 0.62f * fade) * 255f), c);
                    g.FillRectangle(b, px - 2.2f, py - 1.4f, 4.4f, 2.8f);
                    g.FillRectangle(b, px - 1.0f, py - 2.8f, 2.0f, 1.6f);
                }
                break;
        }
    }

    // ---------- line icons ----------
    private static readonly Dictionary<(string, float), Pen> PenCache = new();

    private static Pen IconPen(Color c, float w, float width)
    {
        var key = ($"{c.ToArgb()}:{w}", width);
        if (!PenCache.TryGetValue(key, out var pen))
        {
            pen = new Pen(c, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            PenCache[key] = pen;
        }
        return pen;
    }

    /// <summary>Draws a 24-unit line glyph scaled into `box`.</summary>
    public static void DrawGlyph(Graphics g, string name, RectangleF box, Color c, float width = 1.7f)
    {
        var s = box.Width / 24f;
        var ox = box.X;
        var oy = box.Y;
        PointF P(float x, float y) => new(ox + x * s, oy + y * s);
        RectangleF R(float x, float y, float w, float h) => new(ox + x * s, oy + y * s, w * s, h * s);
        using var p = new Pen(c, width * Math.Max(0.85f, s)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        var saved = g.Save();

        void Poly(params float[] xy)
        {
            var pts = new PointF[xy.Length / 2];
            for (var i = 0; i < pts.Length; i++)
                pts[i] = P(xy[i * 2], xy[i * 2 + 1]);
            if (pts.Length >= 3)
                g.DrawPolygon(p, pts);
            else if (pts.Length == 2)
                g.DrawLine(p, pts[0], pts[1]);
        }

        void Line(float x1, float y1, float x2, float y2) => g.DrawLine(p, P(x1, y1), P(x2, y2));
        void Circle(float cx, float cy, float r) => g.DrawEllipse(p, cx * s - r * s + ox, cy * s - r * s + oy, 2 * r * s, 2 * r * s);

        switch (name)
        {
            case "home":
                Poly(3, 11, 12, 3.5f, 21, 11); Poly(5.5f, 9.5f, 5.5f, 20, 18.5f, 20, 18.5f, 9.5f);
                Poly(10, 20, 10, 14, 14, 14, 14, 20);
                break;
            case "graphics": // sliders
                Line(4, 7, 20, 7); Line(4, 12, 20, 12); Line(4, 17, 20, 17);
                Circle(9, 7, 1.9f); Circle(15, 12, 1.9f); Circle(7.5f, 17, 1.9f);
                break;
            case "performance": // pulse
                Poly(2.5f, 13, 7, 13, 9.5f, 6.5f, 13, 19, 15.5f, 11, 21.5f, 11);
                break;
            case "mods": // grid blocks
                g.DrawRectangle(p, R(4, 4, 7, 7)); g.DrawRectangle(p, R(13, 4, 7, 7));
                g.DrawRectangle(p, R(4, 13, 7, 7)); g.DrawRectangle(p, R(13, 13, 7, 7));
                break;
            case "library": // stacked layers
                Poly(12, 3, 21, 8, 12, 13, 3, 8); Line(3, 12, 12, 17); Line(21, 12, 12, 17);
                Line(3, 16, 12, 21); Line(21, 16, 12, 21);
                break;
            case "diagnostics": // monitor
                g.DrawRectangle(p, R(3, 4.5f, 18, 12)); Line(8, 20, 16, 20); Line(12, 16.5f, 12, 20);
                Poly(7, 10.5f, 10, 10.5f, 11.5f, 8, 13.5f, 13, 15, 10.5f, 17, 10.5f);
                break;
            case "news": // document
                Poly(6, 3.5f, 14, 3.5f, 18, 7.5f, 18, 20.5f, 6, 20.5f); Poly(14, 3.5f, 14, 7.5f, 18, 7.5f);
                Line(9, 12, 15, 12); Line(9, 15.5f, 15, 15.5f);
                break;
            case "settings": // gear
                Circle(12, 12, 3.2f); Circle(12, 12, 7.4f);
                g.DrawLine(p, P(12, 2.2f), P(12, 4.6f)); g.DrawLine(p, P(12, 19.4f), P(12, 21.8f));
                g.DrawLine(p, P(2.2f, 12), P(4.6f, 12)); g.DrawLine(p, P(19.4f, 12), P(21.8f, 12));
                g.DrawLine(p, P(5.1f, 5.1f), P(6.8f, 6.8f)); g.DrawLine(p, P(17.2f, 17.2f), P(18.9f, 18.9f));
                g.DrawLine(p, P(18.9f, 5.1f), P(17.2f, 6.8f)); g.DrawLine(p, P(6.8f, 17.2f), P(5.1f, 18.9f));
                break;
            case "play":
                using (var b = new SolidBrush(c)) g.FillPolygon(b, new[] { P(8, 5), P(19, 12), P(8, 19) });
                break;
            case "stop":
                using (var b = new SolidBrush(c)) g.FillRectangle(b, R(6, 6, 12, 12));
                break;
            case "refresh":
                g.DrawArc(p, R(4, 4, 16, 16), -40, 280);
                Poly(19.5f, 3.8f, 19.5f, 8.8f, 14.5f, 8.8f);
                break;
            case "folder":
                Poly(3, 6.5f, 9.5f, 6.5f, 11.5f, 9, 21, 9, 21, 19, 3, 19);
                break;
            case "check":
                Poly(4.5f, 12.5f, 9.8f, 17.5f, 19.5f, 6.5f);
                break;
            case "shield":
                Poly(12, 3, 20, 6, 20, 12.5f, 12, 21, 4, 12.5f, 4, 6);
                Poly(8.5f, 12, 11.2f, 14.8f, 15.8f, 9.4f);
                break;
            case "chip":
                g.DrawRectangle(p, R(6.5f, 6.5f, 11, 11)); g.DrawRectangle(p, R(9.5f, 9.5f, 5, 5));
                for (var i = 0; i < 3; i++)
                {
                    var o = 8.5f + i * 3.5f;
                    Line(o, 3, o, 6.5f); Line(o, 17.5f, o, 21); Line(3, o, 6.5f, o); Line(17.5f, o, 21, o);
                }
                break;
            case "external":
                Poly(13, 5, 19, 5, 19, 11); Line(19, 5, 11, 13); Poly(17, 14, 17, 19, 5, 19, 5, 7, 10, 7);
                break;
            case "edit":
                Poly(4, 20, 5, 15, 16, 4, 20, 8, 9, 19); Line(14, 6, 18, 10);
                break;
            case "save":
                Poly(4, 4, 17, 4, 20, 7, 20, 20, 4, 20); Poly(8, 4, 8, 9, 15, 9, 15, 4); g.DrawRectangle(p, R(7.5f, 13, 9, 7));
                break;
            case "copy":
                g.DrawRectangle(p, R(8.5f, 8.5f, 11.5f, 11.5f)); Poly(5, 15.5f, 4, 15.5f, 4, 4, 15.5f, 4, 15.5f, 5);
                break;
            case "trash":
                Line(4, 6.5f, 20, 6.5f); Poly(6.5f, 6.5f, 7.5f, 20.5f, 16.5f, 20.5f, 17.5f, 6.5f); Poly(9, 6.5f, 9.5f, 3.5f, 14.5f, 3.5f, 15, 6.5f);
                break;
            case "minimize":
                Line(5, 12, 19, 12);
                break;
            case "maximize":
                g.DrawRectangle(p, R(5.5f, 5.5f, 13, 13));
                break;
            case "restore":
                g.DrawRectangle(p, R(5, 8, 11, 11)); Poly(8.5f, 4.5f, 19.5f, 4.5f, 19.5f, 15.5f);
                break;
            case "close":
                Line(6, 6, 18, 18); Line(18, 6, 6, 18);
                break;
            case "lock":
                g.DrawRectangle(p, R(5.5f, 10.5f, 13, 9.5f)); g.DrawArc(p, R(8.5f, 3.5f, 7, 11), 180, 180);
                break;
            case "spark":
                Poly(12, 3, 14.2f, 9.8f, 21, 12, 14.2f, 14.2f, 12, 21, 9.8f, 14.2f, 3, 12, 9.8f, 9.8f);
                break;
            case "music":
                Poly(9, 17, 9, 5, 21, 3, 21, 15); Poly(9, 9, 21, 7);
                Circle(6, 17, 3); Circle(18, 15, 3);
                break;
            case "pause":
                using (var b = new SolidBrush(c))
                {
                    g.FillRectangle(b, R(6.5f, 5, 4, 14));
                    g.FillRectangle(b, R(13.5f, 5, 4, 14));
                }
                break;
            case "plus":
                Line(12, 5, 12, 19); Line(5, 12, 19, 12);
                break;
            case "minus":
                Line(5, 12, 19, 12);
                break;
            default:
                Circle(12, 12, 6);
                break;
        }
        g.Restore(saved);
    }
}

/// <summary>Cached fonts and text helpers. Text is drawn through the shell's DPI transform, so sizes are logical pixels.</summary>
internal static class Typo
{
    private static readonly Dictionary<(string, float, FontStyle), Font> Cache = new();
    private static readonly Dictionary<(string, float, FontStyle, char), float> CharWidths = new();
    private static readonly Dictionary<(string, float, FontStyle, string), float> TextWidths = new();
    private static readonly Dictionary<(string, float, FontStyle, string), RectangleF> InkBounds = new();
    private static readonly Dictionary<int, SolidBrush> Brushes = new();
    private static readonly StringFormat FmtNear = MakeFormat(StringAlignment.Near);
    private static readonly StringFormat FmtCenter = MakeFormat(StringAlignment.Center);
    private static readonly StringFormat FmtFar = MakeFormat(StringAlignment.Far);
    public const string Ui = "Pixelify Sans";
    public const string Display = "Pixelify Sans";
    public const string Mono = "Pixelify Sans";

    private static readonly byte[] PixelFontBytes = LoadPixelFontBytes();
    private static readonly System.Runtime.InteropServices.GCHandle PixelFontPin =
        System.Runtime.InteropServices.GCHandle.Alloc(PixelFontBytes, System.Runtime.InteropServices.GCHandleType.Pinned);
    private static readonly PrivateFontCollection PixelFonts = CreatePixelFonts();
    private static readonly FontFamily PixelFamily = PixelFonts.Families[0];

    private static byte[] LoadPixelFontBytes()
    {
        using var stream = typeof(Typo).Assembly.GetManifestResourceStream("SuspicionLauncher.fonts.PixelifySans.ttf")
            ?? throw new InvalidOperationException("Embedded pixel font is missing.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static PrivateFontCollection CreatePixelFonts()
    {
        var fonts = new PrivateFontCollection();
        fonts.AddMemoryFont(PixelFontPin.AddrOfPinnedObject(), PixelFontBytes.Length);
        return fonts;
    }

    /// <summary>Fresh pixel-family font for child controls (TextBox etc.) that own their Font instance.</summary>
    public static Font NewFont(float px, FontStyle style = FontStyle.Regular) => new(PixelFamily, px, style, GraphicsUnit.Pixel);

    private static StringFormat MakeFormat(StringAlignment align) => new(StringFormat.GenericTypographic)
    {
        Alignment = align,
        Trimming = StringTrimming.EllipsisCharacter,
        FormatFlags = StringFormatFlags.NoWrap,
    };

    private static SolidBrush Brush(Color c)
    {
        var key = c.ToArgb();
        if (!Brushes.TryGetValue(key, out var b))
        {
            if (Brushes.Count > 768)
            {
                foreach (var old in Brushes.Values)
                    old.Dispose();
                Brushes.Clear();
            }
            b = new SolidBrush(c);
            Brushes[key] = b;
        }
        return b;
    }

    public static Font Font(float px, FontStyle style = FontStyle.Regular, string family = Ui)
    {
        var key = (family, px, style);
        if (!Cache.TryGetValue(key, out var f))
        {
            var ff = family == Ui ? PixelFamily : new FontFamily(family);
            f = new Font(ff, px, style, GraphicsUnit.Pixel);
            Cache[key] = f;
        }
        return f;
    }

    public static SizeF Measure(Graphics g, string text, Font font) => g.MeasureString(text, font, int.MaxValue, StringFormat.GenericTypographic);

    public static float Width(Graphics g, string text, float px, FontStyle style = FontStyle.Regular, string family = Ui)
    {
        var key = (family, px, style, text);
        if (!TextWidths.TryGetValue(key, out var w))
        {
            if (TextWidths.Count > 6144)
                TextWidths.Clear();
            w = Measure(g, text, Font(px, style, family)).Width;
            TextWidths[key] = w;
        }
        return w;
    }

    private static float CharWidth(Graphics g, char ch, float px, FontStyle style, string family, Font font)
    {
        // GenericTypographic trims a lone space to zero width; give it a proper em advance.
        if (ch == ' ')
            return font.Size * 0.34f;
        var key = (family, px, style, ch);
        if (!CharWidths.TryGetValue(key, out var w))
        {
            if (CharWidths.Count > 4096)
                CharWidths.Clear();
            w = g.MeasureString(ch.ToString(), font, int.MaxValue, StringFormat.GenericTypographic).Width;
            CharWidths[key] = w;
        }
        return w;
    }

    /// <summary>Actual glyph-outline bounds relative to the Draw origin (not the padded line box).</summary>
    private static RectangleF InkBox(string text, Font font, string family)
    {
        var key = (text, font.Size, font.Style, family);
        if (InkBounds.TryGetValue(key, out var box))
            return box;
        if (InkBounds.Count > 4096)
            InkBounds.Clear();
        using var path = new GraphicsPath();
        path.AddString(text, font.FontFamily, (int)font.Style, font.Size, new PointF(0, 0), StringFormat.GenericTypographic);
        box = path.GetBounds();
        InkBounds[key] = box;
        return box;
    }

    public static SizeF InkSize(string text, float px, FontStyle style = FontStyle.Regular, string family = Ui)
    {
        var font = Font(px, style, family);
        var b = InkBox(text, font, family);
        return new SizeF(b.Width, b.Height);
    }

    /// <summary>Centres the visible glyph ink (not the font line box) on a point.</summary>
    public static void DrawCentered(Graphics g, string text, float centerX, float centerY, Font font, Color color, string family = Ui)
    {
        if (string.IsNullOrEmpty(text))
            return;
        var b = InkBox(text, font, family);
        var left = centerX - (b.X + b.Width / 2f);
        var top = centerY - (b.Y + b.Height / 2f);
        Draw(g, text, left, top + font.Size * 0.12f, font, color);
    }

    /// <summary>Draws text with the baseline at the top of `y` (adjusted for the font's leading).</summary>
    public static void Draw(Graphics g, string text, float x, float y, Font font, Color color, StringAlignment align = StringAlignment.Near, float boxWidth = 0)
    {
        if (string.IsNullOrEmpty(text))
            return;
        // Far callers pass the right edge and the max width; Center callers pass the box's left edge.
        var boxW = Math.Max(boxWidth, 1);
        var rect = new RectangleF(
            align == StringAlignment.Far ? x - boxW : x,
            y - font.Size * 0.12f,
            align == StringAlignment.Near ? (boxWidth > 0 ? boxWidth : 4000) : boxW,
            font.GetHeight(g) + 4);
        var fmt = align == StringAlignment.Far ? FmtFar : align == StringAlignment.Center ? FmtCenter : FmtNear;
        g.DrawString(text, font, Brush(color), rect, fmt);
    }

    /// <summary>Upper-case label with letter spacing, for eyebrows and chips. Display face (Pixelify Sans).</summary>
    public static void Tracked(Graphics g, string text, float x, float y, float px, Color color, float tracking = 1.2f, FontStyle style = FontStyle.Bold, StringAlignment align = StringAlignment.Near, float boxWidth = 0, string family = Display)
    {
        var font = Font(px, style, family);
        var widths = new float[text.Length];
        var total = tracking * Math.Max(0, text.Length - 1);
        for (var i = 0; i < text.Length; i++)
        {
            widths[i] = CharWidth(g, text[i], px, style, family, font);
            total += widths[i];
        }
        var cx = align switch
        {
            StringAlignment.Center => x + (boxWidth - total) / 2f,
            StringAlignment.Far => x + boxWidth - total,
            _ => x,
        };
        var brush = Brush(color);
        var fmt = StringFormat.GenericTypographic;
        for (var i = 0; i < text.Length; i++)
        {
            g.DrawString(text[i].ToString(), font, brush, new PointF(cx, y - font.Size * 0.12f), fmt);
            cx += widths[i] + tracking;
        }
    }

    public static float TrackedWidth(Graphics g, string text, float px, float tracking = 1.2f, FontStyle style = FontStyle.Bold, string family = Display)
    {
        var font = Font(px, style, family);
        var total = 0f;
        for (var i = 0; i < text.Length; i++)
            total += CharWidth(g, text[i], px, style, family, font);
        return total + tracking * Math.Max(0, text.Length - 1);
    }
}
