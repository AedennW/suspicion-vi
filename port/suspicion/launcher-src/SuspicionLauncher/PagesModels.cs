using System.Globalization;

namespace Suspicion.Launcher;

// Models page: real engine geometry/LOD keys exposed as sliders plus one-click blends.
internal sealed partial class ShellView
{
    private sealed record ModelSliderDef(
        string Id, string Section, string Key, string Label, string Hint,
        string[] Tokens, string[] Labels, string DefaultToken, float Weight);

    private static readonly string[] ModelQuality = ["low", "medium", "high", "ultra"];
    private static readonly string[] ModelQualityLabels = ["Low", "Medium", "High", "Ultra"];
    private static readonly string[] ModelLodTokens = ["0.25", "0.5", "0.75", "1", "1.5", "2", "4"];
    private static readonly string[] ModelLodLabels = ["0.25×", "0.5×", "0.75×", "1×", "1.5×", "2×", "4×"];

    private static readonly ModelSliderDef[] ModelSliders =
    [
        new("vehicle_lod_bias", "raw_block", "vehicle_lod_bias", "Car mesh detail",
            "Engine vehicle detail bias: higher keeps dense car meshes on screen longer",
            ["-1", "-0.5", "0", "0.5", "1"], ["Lowest", "Low", "Stock", "High", "Maximum"], "-1", 0.13f),
        new("vehicle_hd_count", "raw_block", "vehicle_hd_count", "High-detail cars on screen",
            "How many vehicles the engine keeps in its high-detail mesh tier at once",
            ["0", "1", "2", "3", "4", "6", "8"], ["Off", "1 car", "2 cars", "3 cars", "4 cars", "6 cars", "8 cars"], "2", 0.12f),
        new("small_cull_threshold", "raw_block", "small_cull_threshold", "Small-object cull",
            "Lower culls fewer street props and small meshes, so more of them reach the screen",
            ["4", "2", "1", "0.5", "0"], ["Cull most", "Cull 2", "Stock (1)", "Cull 0.5", "Keep all"], "1", 0.07f),
        new("tree_quality", "raw_block", "tree_quality", "Tree & foliage meshes",
            "Geometry tier for trees, bushes and foliage cards",
            ModelQuality, ModelQualityLabels, "medium", 0.13f),
        new("imposter_quality", "raw_block", "imposter_quality", "Distant model stand-ins",
            "Mesh quality of far-away imposters before a full model streams in",
            ModelQuality, ModelQualityLabels, "medium", 0.10f),
        new("lod_scale", "graphics", "lod_scale", "Object detail distance",
            "Distance scale for object LOD swaps across the whole world",
            ModelLodTokens, ModelLodLabels, "0.75", 0.15f),
        new("grass_lod", "raw_block", "grass_lod", "Grass detail distance",
            "Distance scale for grass geometry and ground cover",
            ModelLodTokens, ModelLodLabels, "0.75", 0.08f),
        new("tessellation", "raw_block", "tessellation", "Geometry tessellation",
            "Subdivides nearby world surfaces into finer polygons",
            ModelQuality, ModelQualityLabels, "high", 0.08f),
        new("fur_display_quality", "raw_block", "fur_display_quality", "Fur & hair detail",
            "Shell and strand detail on fur, hair and fringed materials",
            ModelQuality, ModelQualityLabels, "medium", 0.07f),
        new("water_tessellation_quality", "raw_block", "water_tessellation_quality", "Water tessellation",
            "Polygon density of animated water surfaces",
            ModelQuality, ModelQualityLabels, "high", 0.07f),
    ];

    private static readonly string[] ModelBlendSafe = ["-1", "2", "1", "medium", "medium", "0.75", "0.75", "high", "medium", "high"];
    private static readonly string[] ModelBlendShowcase = ["0.5", "6", "0.5", "high", "high", "1", "1", "high", "high", "high"];
    private static readonly string[] ModelBlendMax = ["1", "8", "0", "ultra", "ultra", "2", "2", "ultra", "ultra", "ultra"];

    private readonly Dictionary<string, RectangleF> _modelTracks = new(StringComparer.Ordinal);
    private bool _modelSliderDragging;
    private string? _modelSliderId;

    private static ModelSliderDef? ModelSliderById(string id)
    {
        foreach (var def in ModelSliders)
        {
            if (def.Id == id)
                return def;
        }
        return null;
    }

    private static int ModelTokenIndex(ModelSliderDef def, string? token)
    {
        if (!string.IsNullOrWhiteSpace(token))
        {
            for (var i = 0; i < def.Tokens.Length; i++)
            {
                if (string.Equals(def.Tokens[i], token, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var wanted))
            {
                for (var i = 0; i < def.Tokens.Length; i++)
                {
                    if (double.TryParse(def.Tokens[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var candidate) &&
                        Math.Abs(candidate - wanted) < 0.0001)
                        return i;
                }
            }
        }
        for (var i = 0; i < def.Tokens.Length; i++)
        {
            if (string.Equals(def.Tokens[i], def.DefaultToken, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return 0;
    }

    private int ModelSliderIndex(ModelSliderDef def) => ModelTokenIndex(def, _app.Val(def.Section, def.Key));

    private string ModelActiveBlend()
    {
        var safe = true;
        var showcase = true;
        var max = true;
        for (var i = 0; i < ModelSliders.Length; i++)
        {
            var token = ModelSliders[i].Tokens[ModelSliderIndex(ModelSliders[i])];
            safe &= token == ModelBlendSafe[i];
            showcase &= token == ModelBlendShowcase[i];
            max &= token == ModelBlendMax[i];
        }
        if (safe)
            return "safe";
        if (showcase)
            return "showcase";
        if (max)
            return "max";
        return "custom";
    }

    private static string ModelBlendName(string blend) => blend switch
    {
        "safe" => "30 FPS safe",
        "showcase" => "Showcase",
        "max" => "Max polygons",
        _ => "Custom",
    };

    private static string[] ModelBlendTokens(string blend) => blend switch
    {
        "safe" => ModelBlendSafe,
        "showcase" => ModelBlendShowcase,
        "max" => ModelBlendMax,
        _ => ModelBlendSafe,
    };

    private int ModelLoadScore()
    {
        var total = 0f;
        foreach (var def in ModelSliders)
        {
            var idx = ModelSliderIndex(def);
            total += def.Weight * (idx / (float)(def.Tokens.Length - 1));
        }
        return Math.Clamp((int)MathF.Round(total * 100f), 0, 100);
    }

    private void ApplyModelBlend(string blend)
    {
        var tokens = ModelBlendTokens(blend);
        var edits = new List<(string Section, string Key, string Literal)>(ModelSliders.Length);
        for (var i = 0; i < ModelSliders.Length && i < tokens.Length; i++)
        {
            var def = ModelSliders[i];
            edits.Add((def.Section, def.Key, CustomToml.Str(tokens[i])));
        }
        _app.ApplySettingEdits(edits);
    }

    private void DrawModelSlider(Graphics g, RectangleF row, ModelSliderDef def)
    {
        var idx = ModelSliderIndex(def);
        Typo.Draw(g, def.Label, row.X, row.Y + 1, Typo.Font(12.5f, FontStyle.Bold), Brand.Text);
        var valW = Typo.Width(g, def.Labels[idx], 11.8f, FontStyle.Bold);
        Typo.Draw(g, def.Labels[idx], row.Right - valW, row.Y, Typo.Font(11.8f, FontStyle.Bold), Brand.Cyan);
        Typo.Draw(g, Fit(g, def.Hint, 10f, row.Width - 2), row.X, row.Y + 20, Typo.Font(10f), Brand.Text3);

        var track = new RectangleF(row.X + 5, row.Y + 42, row.Width - 10, 6);
        Ui.FillRound(g, track, 3, Brand.Alpha(Brand.Void, 0.92f));
        Ui.StrokeRound(g, new RectangleF(track.X - 1, track.Y - 1, track.Width + 2, track.Height + 2), 4, Brand.LineSoft, 1f);

        var frac = idx / (float)(def.Tokens.Length - 1);
        var thumbX = track.X + track.Width * frac;
        var fillW = thumbX - track.X;
        if (fillW > 1.5f)
            Ui.FillRoundGradient(g, new RectangleF(track.X, track.Y, fillW, track.Height), 3, Brand.Cyan, Brand.Azure, 0f);

        for (var i = 0; i < def.Tokens.Length; i++)
        {
            var tx = track.X + track.Width * (i / (float)(def.Tokens.Length - 1));
            var on = i <= idx;
            Ui.FillRound(g, new RectangleF(tx - 1, track.Bottom + 4, 2, 3), 1, on ? Brand.Alpha(Brand.Cyan, 0.75f) : Brand.Alpha(Brand.Line, 0.95f));
        }

        Ui.FillRound(g, new RectangleF(thumbX - 8, track.Y - 5, 16, 16), 8, Brand.Alpha(Brand.Cyan, 0.22f));
        Ui.FillRound(g, new RectangleF(thumbX - 6, track.Y - 3, 12, 12), 6, Color.FromArgb(0xEA, 0xFC, 0xFF));
        Ui.FillRound(g, new RectangleF(thumbX - 2, track.Y + 1, 4, 4), 2, Brand.CyanDeep);

        Hit("slider:models." + def.Id, new RectangleF(track.X - 10, track.Y - 16, track.Width + 20, 42), () => { });
        _modelTracks[def.Id] = track;
    }

    private void DrawModels(Graphics g, RectangleF c)
    {
        _modelTracks.Clear();
        var blend = ModelActiveBlend();
        var custom = blend == "custom";

        // ---------- hero ----------
        var hero = new RectangleF(c.X, c.Y, c.Width, 94);
        Ui.Card(g, hero, 14, accent: true);
        var wash = new RectangleF(hero.Right - 440, hero.Y, 440, hero.Height);
        var ws = g.Save();
        using (var clip = Ui.Round(hero, 14))
        {
            g.SetClip(clip);
            using var wb = Ui.ClampedBrush(wash, [Brand.Alpha(Brand.Cyan, 0f), Brand.Alpha(Brand.Cyan, 0.10f), Brand.Alpha(Brand.Lavender, 0.09f)], [0f, 0.55f, 1f], 0f);
            g.FillRectangle(wb, wash);
        }
        g.Restore(ws);

        var tile = new RectangleF(hero.X + 22, hero.Y + 23, 48, 48);
        Ui.FillRoundGradient(g, tile, 12, Brand.Alpha(Brand.Cyan, 0.22f), Brand.Alpha(Brand.Azure, 0.10f), 90f);
        Ui.RimStroke(g, tile, 12, Brand.Alpha(Brand.Cyan, 0.55f), Brand.Alpha(Brand.Lavender, 0.40f), 1f, 45f);
        Brand.DrawGlyph(g, "graphics", new RectangleF(tile.X + 11, tile.Y + 11, 26, 26), Brand.Cyan, 1.9f);

        Typo.Tracked(g, "MODEL WORKSHOP", hero.X + 84, hero.Y + 14, 9.4f, Brand.Cyan, 1.5f);
        Typo.Draw(g, "Polygon detail", hero.X + 84, hero.Y + 30, Typo.Font(22f, FontStyle.Bold, Typo.Display), Brand.Text);
        var sub = custom
            ? $"Custom blend · {ModelSliders.Length} real engine keys for cars, foliage and surfaces. Restart the engine to apply."
            : $"{ModelBlendName(blend)} blend · {ModelSliders.Length} real engine keys for cars, foliage and surfaces. Restart the engine to apply.";
        Typo.Draw(g, Fit(g, sub, 11f, hero.Width - 430), hero.X + 84, hero.Y + 64, Typo.Font(11f), Brand.Text2);

        var pRestart = "RESTART REQUIRED";
        var rw = Typo.Width(g, pRestart, 8.8f, FontStyle.Bold) + 34f;
        var px = hero.Right - rw - 20f;
        Ui.Pill(g, px, hero.Y + 20, pRestart, Brand.Amber, Brand.Alpha(Brand.Amber, 0.12f), 8.8f, 11f, 22f, true);
        var pBlend = custom ? "CUSTOM BLEND" : ModelBlendName(blend).ToUpperInvariant();
        var bw = Typo.Width(g, pBlend, 8.8f, FontStyle.Bold) + 24f;
        Ui.Pill(g, hero.Right - bw - 20f, hero.Y + 51, pBlend, custom ? Brand.Lavender : Brand.Cyan, Brand.Alpha(custom ? Brand.Lavender : Brand.Cyan, 0.12f), 8.8f, 11f, 22f);

        // ---------- body layout ----------
        var bodyY = hero.Bottom + 12f;
        var bodyH = Math.Max(300f, c.Bottom - bodyY);
        var gap = 12f;
        var leftW = (c.Width - gap) * 0.57f;
        var rightW = c.Width - gap - leftW;
        var rx = c.X + leftW + gap;
        const float rowH = 56f;
        const float cardPad = 18f;
        const float headerH = 30f;

        var vehiclesCard = new RectangleF(c.X, bodyY, leftW, cardPad * 2 + headerH + 3 * rowH);
        var worldCard = new RectangleF(c.X, vehiclesCard.Bottom + gap, leftW, cardPad * 2 + headerH + 4 * rowH);

        DrawModelsCard(g, vehiclesCard, "Cars & traffic meshes", "VEHICLE GEOMETRY", Brand.Cyan, [0, 1, 2]);
        DrawModelsCard(g, worldCard, "World, foliage & distance", "LOD + STREAMING", Brand.Green, [3, 4, 5, 6]);

        // ---------- left bottom: engine-key note ----------
        var infoY = worldCard.Bottom + gap;
        var infoH = Math.Max(76f, c.Bottom - infoY);
        var infoCard = new RectangleF(c.X, infoY, leftW, infoH);
        Ui.Card(g, infoCard, 14);
        var ii = RectangleF.Inflate(infoCard, -20, -14);
        var iconBox = new RectangleF(ii.X, ii.Y + Math.Max(0f, (ii.Height - 36f) / 2f), 36, 36);
        Ui.FillRoundGradient(g, iconBox, 10, Brand.Alpha(Brand.Cyan, 0.18f), Brand.Alpha(Brand.Azure, 0.08f), 90f);
        Brand.DrawGlyph(g, "shield", new RectangleF(iconBox.X + 8, iconBox.Y + 8, 20, 20), Brand.Cyan, 1.7f);
        var tx = iconBox.Right + 12f;
        var tw = Math.Max(120f, ii.Right - tx - 164f);
        Typo.Draw(g, "Engine keys, not cosmetics", tx, ii.Y + 1, Typo.Font(12.5f, FontStyle.Bold), Brand.Text);
        Typo.Draw(g, Fit(g, "Each slider writes its real key into config\\custom.toml on top of fidelity30.", 9.8f, tw), tx, ii.Y + 19, Typo.Font(9.8f), Brand.Text2);
        Typo.Draw(g, Fit(g, "Restart the engine to apply. 30 fps cap and upscaler stay untouched.", 9.8f, tw), tx, ii.Y + 33, Typo.Font(9.8f), Brand.Text3);
        Button(g, "models:toml", new RectangleF(ii.Right - 148, ii.Y + (ii.Height - 34f) / 2f, 148, 34), "Open TOML editor", "outline", "edit", true, OpenEditor, 11f);

        // ---------- right: surface card, gauge, blends ----------
        var surfaceCard = new RectangleF(rx, bodyY, rightW, cardPad * 2 + headerH + 3 * rowH);
        DrawModelsCard(g, surfaceCard, "Surface detail", "TESSELLATION", Brand.Lavender, [7, 8, 9]);

        var gaugeH = 142f;
        var gaugeCard = new RectangleF(rx, surfaceCard.Bottom + gap, rightW, gaugeH);
        DrawModelsGauge(g, gaugeCard);

        var blendY = gaugeCard.Bottom + gap;
        var blendCard = new RectangleF(rx, blendY, rightW, Math.Max(150f, c.Bottom - blendY));
        DrawModelsBlends(g, blendCard, blend);
    }

    private void DrawModelsCard(Graphics g, RectangleF card, string title, string right, Color rightColor, int[] indices)
    {
        Ui.Card(g, card, 14);
        var inner = RectangleF.Inflate(card, -18, -18);
        CardHeader(g, inner, title, right, rightColor);
        var y = inner.Y + 30f;
        foreach (var i in indices)
        {
            DrawModelSlider(g, new RectangleF(inner.X, y, inner.Width, 56f), ModelSliders[i]);
            y += 56f;
        }
    }

    private void DrawModelsGauge(Graphics g, RectangleF card)
    {
        Ui.Card(g, card, 14);
        var inner = RectangleF.Inflate(card, -20, -16);
        CardHeader(g, inner, "Estimated model load", "HEURISTIC", Brand.Text3);
        var score = ModelLoadScore();
        var (verdict, col) = score < 40 ? ("LIGHT", Brand.Green)
            : score < 60 ? ("BALANCED", Brand.Cyan)
            : score < 80 ? ("HEAVY", Brand.Amber)
            : ("EXTREME", Brand.Rose);
        Typo.Draw(g, score.ToString(CultureInfo.InvariantCulture), inner.X, inner.Y + 27, Typo.Font(27f, FontStyle.Bold, Typo.Display), Brand.Text);
        var sw = Typo.Width(g, score.ToString(CultureInfo.InvariantCulture), 27f, FontStyle.Bold, Typo.Display);
        Typo.Draw(g, "/100", inner.X + sw + 4, inner.Y + 42, Typo.Font(11f), Brand.Text3);
        var pw = Typo.Width(g, verdict, 9.6f, FontStyle.Bold) + 34f;
        Ui.Pill(g, inner.Right - pw, inner.Y + 33, verdict, col, Brand.Alpha(col, 0.13f), 9.6f, 10f, 22f, true);
        var bar = new RectangleF(inner.X, inner.Y + 72, inner.Width, 8);
        Ui.FillRound(g, bar, 4, Brand.Alpha(Brand.Void, 0.92f));
        var fillW = Math.Max(8f, bar.Width * score / 100f);
        Ui.FillRoundGradient(g, new RectangleF(bar.X, bar.Y, fillW, bar.Height), 4, col, Brand.Mix(col, Brand.Azure, 0.35f), 0f);
        Typo.Draw(g, Fit(g, "A rough cost signal only; scene, resolution and VRAM decide the real frame hit.", 9.8f, inner.Width), inner.X, inner.Y + 88, Typo.Font(9.8f), Brand.Text3);
    }

    private void DrawModelsBlends(Graphics g, RectangleF card, string activeBlend)
    {
        Ui.Card(g, card, 14);
        var inner = RectangleF.Inflate(card, -20, -18);
        var activeLabel = activeBlend == "custom" ? "CUSTOM" : ModelBlendName(activeBlend).ToUpperInvariant();
        CardHeader(g, inner, "Quick blends", activeLabel, activeBlend == "custom" ? Brand.Lavender : Brand.Cyan);
        var y = inner.Y + 30f;
        const float bh = 36f;
        var items = new (string Id, string Label, string Icon, string Blend)[]
        {
            ("models:blend:safe", "30 FPS safe", "shield", "safe"),
            ("models:blend:showcase", "Showcase", "spark", "showcase"),
            ("models:blend:max", "Max polygons", "library", "max"),
        };
        foreach (var item in items)
        {
            var active = activeBlend == item.Blend;
            Button(g, item.Id, new RectangleF(inner.X, y, inner.Width, bh), item.Label, active ? "primary" : "outline", item.Icon, true, () => ApplyModelBlend(item.Blend), 11.5f);
            y += bh + 8f;
        }
        var note = activeBlend == "custom"
            ? "Custom blend active. Blends touch only these 10 model keys; everything else in your profile stays put."
            : "Blends touch only these 10 model keys. Drag any slider to fine-tune into a custom blend.";
        Typo.Draw(g, Fit(g, note, 9.8f, inner.Width), inner.X, Math.Min(inner.Bottom - 14f, y + 2f), Typo.Font(9.8f), Brand.Text3);
    }

    private bool TryBeginModelSlider(string hitId, PointF pt)
    {
        const string prefix = "slider:models.";
        if (!hitId.StartsWith(prefix, StringComparison.Ordinal))
            return false;
        var def = ModelSliderById(hitId[prefix.Length..]);
        if (def is null || !_modelTracks.ContainsKey(def.Id))
            return false;
        _modelSliderId = def.Id;
        _modelSliderDragging = true;
        Capture = true;
        UpdateModelSlider(pt.X);
        return true;
    }

    private void UpdateModelSlider(float pointerX)
    {
        if (!_modelSliderDragging || _modelSliderId is null)
            return;
        var def = ModelSliderById(_modelSliderId);
        if (def is null || !_modelTracks.TryGetValue(def.Id, out var track) || track.Width <= 1f)
            return;
        var frac = Math.Clamp((pointerX - track.X) / track.Width, 0f, 1f);
        var idx = (int)MathF.Round(frac * (def.Tokens.Length - 1));
        if (idx == ModelSliderIndex(def))
            return;
        _app.EditSetting(def.Section, def.Key, CustomToml.Str(def.Tokens[idx]));
    }

    private void EndModelSliderDrag()
    {
        if (!_modelSliderDragging)
            return;
        _modelSliderDragging = false;
        _modelSliderId = null;
        if (Capture)
            Capture = false;
        Refresh();
    }

    private void CancelModelSliderDrag()
    {
        _modelSliderDragging = false;
        _modelSliderId = null;
        if (Capture)
            Capture = false;
    }
}
