using System.Globalization;

namespace Suspicion.Launcher;

// OPTIONS explorer: the full engine option registry (OptionCatalog), grouped by section,
// with live search, section chips, a changed-only filter and per-row editors.
internal sealed partial class ShellView
{
    private const float OptRowH = 50f;
    private const float OptGroupH = 32f;
    private const float OptPageStep = OptRowH * 8f;

    private TextBox? _optSearch;
    private string _optQuery = "";
    private string _optSection = "all";
    private bool _optChangedOnly;
    private float _optScroll;
    private float _optMaxScroll;
    private RectangleF _optSearchRect;
    // Active only while the visible option rows are drawn: Hit() intersects against it so
    // partially-scrolled rows do not leave invisible click targets above or below the list.
    private RectangleF _optViewClip = RectangleF.Empty;

    private static readonly string[] OptSectionOrder =
    [
        "meta", "graphics", "display", "controls", "ui", "achievements", "addons", "updates", "suspect", "raw_block",
    ];

    private static string OptSectionLabel(string section) => section switch
    {
        "all" => "All",
        "meta" => "Meta",
        "graphics" => "Graphics",
        "display" => "Display",
        "controls" => "Controls",
        "ui" => "UI",
        "achievements" => "Achievements",
        "addons" => "Add-ons",
        "updates" => "Updates",
        "suspect" => "Suspect",
        "raw_block" => "Raw block",
        _ => Pretty(section),
    };

    private static string OptSectionHeader(OptionDef def)
    {
        if (def.Section == "suspect")
            return (def.Tab.Length > 0 ? def.Tab : "Own") + " · [suspect]";
        return OptSectionLabel(def.Section) + " · [" + def.Section + "]";
    }

    private static IEnumerable<string> OptAllSections()
    {
        foreach (var s in OptSectionOrder)
            if (OptionCatalog.All.Any(d => d.Section == s))
                yield return s;
        foreach (var s in OptionCatalog.All.Select(d => d.Section).Distinct())
            if (!OptSectionOrder.Contains(s))
                yield return s;
    }

    private void EnsureOptionSearch()
    {
        if (_optSearch is not null)
            return;
        _optSearch = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = Color.FromArgb(0x0A, 0x10, 0x1A),
            ForeColor = Brand.Text,
            Font = Typo.NewFont(10.5f),
            PlaceholderText = "Search options  (name, key, section, hint)",
            Visible = false,
        };
        _optSearch.TextChanged += (_, _) =>
        {
            var q = _optSearch.Text ?? "";
            if (q == _optQuery)
                return;
            _optQuery = q;
            _optScroll = 0f;
            Refresh();
        };
        _optSearch.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                if (_optSearch.Text.Length > 0)
                    _optSearch.Text = "";
                Focus();
            }
            else if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                _optScroll = 0f;
                Refresh();
            }
            else if (e.KeyCode is Keys.Down or Keys.Up or Keys.PageDown or Keys.PageUp)
            {
                e.SuppressKeyPress = true;
                OptScrollBy(e.KeyCode switch
                {
                    Keys.Down => OptRowH,
                    Keys.Up => -OptRowH,
                    Keys.PageDown => OptPageStep,
                    _ => -OptPageStep,
                });
            }
        };
        _optSearch.MouseWheel += (_, e) => OptScrollBy(-e.Delta / 120f * 160f);
        _optSearch.GotFocus += (_, _) => Invalidate();
        _optSearch.LostFocus += (_, _) => Invalidate();
        Controls.Add(_optSearch);
    }

    private void SyncOptionSearchBounds()
    {
        if (Page == Pages.Options && !_editorOpen)
            EnsureOptionSearch();
        if (_optSearch is null)
            return;
        var show = Page == Pages.Options && !_editorOpen && _optSearchRect.Width > 20 && _optSearchRect.Height > 6;
        if (_optSearch.Visible != show)
        {
            _optSearch.Visible = show;
            if (show)
                _optSearch.BringToFront();
        }
        if (show)
        {
            var b = ToPixels(_optSearchRect);
            if (_optSearch.Bounds != b)
                _optSearch.Bounds = b;
        }
    }

    private void OptScrollBy(float delta)
    {
        if (Page != Pages.Options || _editorOpen || _optMaxScroll <= 0f)
            return;
        var next = Math.Clamp(_optScroll + delta, 0f, _optMaxScroll);
        if (Math.Abs(next - _optScroll) < 0.5f)
            return;
        _optScroll = next;
        _hot = null;
        Refresh();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        OptScrollBy(-e.Delta / 120f * 160f);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.KeyCode)
        {
            case Keys.Down: OptScrollBy(OptRowH); break;
            case Keys.Up: OptScrollBy(-OptRowH); break;
            case Keys.PageDown: OptScrollBy(OptPageStep); break;
            case Keys.PageUp: OptScrollBy(-OptPageStep); break;
            case Keys.Home: OptScrollBy(-_optMaxScroll - 1f); break;
            case Keys.End: OptScrollBy(_optMaxScroll + 1f); break;
            default: return;
        }
        e.Handled = true;
    }

    // ---------- value helpers ----------
    private string OptRaw(OptionDef def) => _app.Val(def.Section, def.Key);

    private string OptCurrent(OptionDef def)
    {
        var raw = OptRaw(def);
        return raw.Length > 0 ? raw : def.Default;
    }

    private static bool OptNumeric(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    private static bool OptValuesEqual(OptionDef def, string a, string b)
    {
        if (def.Kind is OptionKind.Int or OptionKind.Float && OptNumeric(a, out var x) && OptNumeric(b, out var y))
            return Math.Abs(x - y) < 1e-9;
        if (def.Kind == OptionKind.Bool)
            return OptBoolText(a) == OptBoolText(b);
        return string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static bool OptBoolText(string text) => text is "true" or "1" or "on";

    private bool OptChanged(OptionDef def)
    {
        var raw = OptRaw(def);
        return raw.Length > 0 && !OptValuesEqual(def, raw, def.Default);
    }

    private static string OptChoiceLabel(string text) =>
        OptNumeric(text, out _) ? text : Pretty(text);

    private static string OptDisplay(OptionDef def, string value)
    {
        if (def.Kind == OptionKind.Bool)
            return OptBoolText(value) ? "On" : "Off";
        if (def.Kind is OptionKind.Int or OptionKind.Float)
        {
            var num = value;
            if (OptNumeric(value, out var d))
                num = def.Kind == OptionKind.Int
                    ? ((long)Math.Round(d)).ToString(CultureInfo.InvariantCulture)
                    : d.ToString("0.######", CultureInfo.InvariantCulture);
            return def.Unit.Length > 0 ? num + " " + def.Unit : num;
        }
        if (value.Length == 0)
            return "(empty)";
        if (def.Kind == OptionKind.Enum)
            return OptChoiceLabel(value);
        return value;
    }

    private static string OptNormalize(string text)
    {
        var sb = new System.Text.StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (ch is '_' or '-' or ' ' or '\t')
                continue;
            sb.Append(char.ToLowerInvariant(ch));
        }
        return sb.ToString();
    }

    private bool OptMatches(OptionDef def, string[] terms)
    {
        if (_optSection != "all" && def.Section != _optSection)
            return false;
        if (_optChangedOnly && !OptChanged(def))
            return false;
        if (terms.Length == 0)
            return true;
        var hay = OptNormalize(def.Section + " " + def.Key + " " + def.Label + " " + def.Hint + " " + def.FullKey);
        foreach (var term in terms)
            if (!hay.Contains(term, StringComparison.Ordinal))
                return false;
        return true;
    }

    private string[] OptTerms()
    {
        if (string.IsNullOrWhiteSpace(_optQuery))
            return [];
        var parts = _optQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var list = new List<string>(parts.Length);
        foreach (var p in parts)
        {
            var n = OptNormalize(p);
            if (n.Length > 0)
                list.Add(n);
        }
        return list.ToArray();
    }

    private List<OptionDef> OptFiltered(string[] terms) =>
        OptionCatalog.All.Where(d => OptMatches(d, terms)).ToList();

    // ---------- edits ----------
    private void OptApply(OptionDef def, string value)
    {
        string literal;
        switch (def.Kind)
        {
            case OptionKind.Bool:
                literal = CustomToml.Bool(OptBoolText(value));
                break;
            case OptionKind.Int:
                if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l))
                    literal = l.ToString(CultureInfo.InvariantCulture);
                else
                    literal = CustomToml.Str(value);
                break;
            case OptionKind.Float:
                if (OptNumeric(value, out var d))
                    literal = d.ToString("0.######", CultureInfo.InvariantCulture);
                else
                    literal = CustomToml.Str(value);
                break;
            default:
                literal = CustomToml.Str(value);
                break;
        }
        _app.EditSetting(def.Section, def.Key, literal);
        _app.Notify(def.Label + ": " + OptDisplay(def, value));
    }

    private void OptNudge(OptionDef def, int dir)
    {
        var cur = OptCurrent(def);
        OptNumeric(cur, out var v);
        if (def.Kind == OptionKind.Float && def.Values.Length > 0)
        {
            var idx = 0;
            var best = double.MaxValue;
            for (var i = 0; i < def.Values.Length; i++)
            {
                var d = Math.Abs(def.Values[i] - v);
                if (d < best)
                {
                    best = d;
                    idx = i;
                }
            }
            idx = Math.Clamp(idx + dir, 0, def.Values.Length - 1);
            OptApply(def, def.Values[idx].ToString("0.######", CultureInfo.InvariantCulture));
            return;
        }
        var step = def.Step > 0 ? def.Step : 1;
        var next = v + dir * step;
        if (def.Max > def.Min)
            next = Math.Clamp(next, def.Min, def.Max);
        if (def.Kind == OptionKind.Int)
            OptApply(def, ((long)Math.Round(next)).ToString(CultureInfo.InvariantCulture));
        else
            OptApply(def, next.ToString("0.######", CultureInfo.InvariantCulture));
    }

    private void OptShowChoices(OptionDef def)
    {
        var current = OptCurrent(def);
        var menu = new ContextMenuStrip
        {
            ShowImageMargin = true,
            ShowCheckMargin = false,
            BackColor = Color.FromArgb(0x0E, 0x16, 0x24),
            ForeColor = Brand.Text,
            Font = Typo.Font(10.5f),
            Renderer = new ToolStripProfessionalRenderer(new OptMenuColors()) { RoundedEdges = false },
        };
        menu.Closed += (_, _) =>
        {
            Refresh();
            BeginInvoke(menu.Dispose);
        };
        foreach (var choice in def.Choices)
        {
            var text = choice.Text;
            var item = new ToolStripMenuItem(OptChoiceLabel(text))
            {
                Checked = string.Equals(text, current, StringComparison.OrdinalIgnoreCase),
                ForeColor = Brand.Text,
                BackColor = Color.FromArgb(0x0E, 0x16, 0x24),
                Padding = new Padding(4, 3, 8, 3),
            };
            item.Click += (_, _) => OptApply(def, text);
            menu.Items.Add(item);
        }
        if (menu.Items.Count > 14)
        {
            menu.MaximumSize = new Size(360, 480);
        }
        menu.Show(Cursor.Position);
    }

    private sealed class OptMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Color.FromArgb(0x0E, 0x16, 0x24);
        public override Color MenuBorder => Brand.Alpha(Brand.Cyan, 0.4f);
        public override Color MenuItemBorder => Brand.Alpha(Brand.Cyan, 0.75f);
        public override Color MenuItemSelected => Color.FromArgb(0x1C, 0x2C, 0x44);
        public override Color MenuItemSelectedGradientBegin => Color.FromArgb(0x1C, 0x2C, 0x44);
        public override Color MenuItemSelectedGradientEnd => Color.FromArgb(0x1C, 0x2C, 0x44);
        public override Color ImageMarginGradientBegin => Color.FromArgb(0x0E, 0x16, 0x24);
        public override Color ImageMarginGradientMiddle => Color.FromArgb(0x0E, 0x16, 0x24);
        public override Color ImageMarginGradientEnd => Color.FromArgb(0x0E, 0x16, 0x24);
    }

    // ---------- page ----------
    private void DrawOptionsExplorer(Graphics g, RectangleF c)
    {
        if (_optSearch is null)
            _optSearchRect = RectangleF.Empty;
        var terms = OptTerms();
        var filtered = OptFiltered(terms);
        var changedCount = OptionCatalog.All.Count(OptChanged);

        // header
        var header = new RectangleF(c.X, c.Y, c.Width, 34);
        Typo.Draw(g, "Options", header.X + 2, header.Y + 2, Typo.Font(17f, FontStyle.Bold), Brand.Text);
        var titleW = Typo.Width(g, "Options", 17f, FontStyle.Bold);
        Typo.Tracked(g, "ENGINE REGISTRY · " + OptionCatalog.All.Count + " OPTIONS · " + changedCount + " NON-DEFAULT", header.X + titleW + 16, header.Y + 11, 9f, Brand.Text3, 1.3f);
        var bw = 126f;
        var canReset = _app.CustomActive || _app.CustomTomlText is not null;
        Button(g, "optx:reset", new RectangleF(header.Right - bw, header.Y + 1, bw, 32), "Reset to preset", "outline", "refresh", canReset, () => _app.ResetCustom(), 10.8f);
        Button(g, "optx:toml", new RectangleF(header.Right - bw * 2 - 10, header.Y + 1, bw, 32), "TOML editor", "outline", "edit", true, OpenEditor, 10.8f);

        // section chips
        var chipY = header.Bottom + 8;
        var chipH = 27f;
        var cx = c.X;
        var chips = new List<string> { "all" };
        chips.AddRange(OptAllSections());
        foreach (var section in chips)
        {
            var label = OptSectionLabel(section);
            var w = Typo.Width(g, label, 10.2f, FontStyle.Bold) + 22f;
            var r = new RectangleF(cx, chipY, w, chipH);
            var id = "opt:chip:" + section;
            var selected = _optSection == section;
            var glow = Glow(id);
            if (selected)
            {
                Ui.FillRound(g, r, chipH / 2f, Brand.Alpha(Brand.Cyan, 0.16f));
                Ui.StrokeRound(g, r, chipH / 2f, Brand.Alpha(Brand.Cyan, 0.75f), 1f);
            }
            else
            {
                Ui.FillRound(g, r, chipH / 2f, Brand.Mix(Brand.Raised, Brand.Hover, glow));
                Ui.StrokeRound(g, r, chipH / 2f, Brand.Mix(Brand.LineSoft, Brand.Alpha(Brand.Cyan, 0.45f), glow), 1f);
            }
            Typo.Draw(g, label, r.X, r.Y + 5.5f, Typo.Font(10.2f, FontStyle.Bold), selected ? Brand.Cyan : Brand.Mix(Brand.Text2, Brand.Text, glow), StringAlignment.Center, r.Width);
            var captured = section;
            Hit(id, r, () =>
            {
                if (_optSection == captured)
                    return;
                _optSection = captured;
                _optScroll = 0f;
            });
            cx += w + 6f;
        }
        // changed-only chip on the right of the chip row
        {
            var label = "CHANGED ONLY";
            var w = Typo.Width(g, label, 9.2f, FontStyle.Bold) + 22f;
            var r = new RectangleF(c.Right - w, chipY, w, chipH);
            var id = "opt:changed";
            var selected = _optChangedOnly;
            var glow = Glow(id);
            if (selected)
            {
                Ui.FillRound(g, r, chipH / 2f, Brand.Alpha(Brand.Amber, 0.16f));
                Ui.StrokeRound(g, r, chipH / 2f, Brand.Alpha(Brand.Amber, 0.75f), 1f);
            }
            else
            {
                Ui.FillRound(g, r, chipH / 2f, Brand.Mix(Brand.Raised, Brand.Hover, glow));
                Ui.StrokeRound(g, r, chipH / 2f, Brand.Mix(Brand.LineSoft, Brand.Alpha(Brand.Amber, 0.45f), glow), 1f);
            }
            Typo.Draw(g, label, r.X, r.Y + 6.5f, Typo.Font(9.2f, FontStyle.Bold), selected ? Brand.Amber : Brand.Mix(Brand.Text2, Brand.Text, glow), StringAlignment.Center, r.Width);
            Hit(id, r, () =>
            {
                _optChangedOnly = !_optChangedOnly;
                _optScroll = 0f;
            });
        }

        // search row
        var searchY = chipY + chipH + 9f;
        var searchH = 32f;
        var searchW = Math.Min(360f, c.Width * 0.4f);
        var frame = new RectangleF(c.X, searchY, searchW, searchH);
        Ui.FillRound(g, frame, 9, Color.FromArgb(0x0A, 0x10, 0x1A));
        Ui.StrokeRound(g, frame, 9, _optSearch?.Focused == true ? Brand.Alpha(Brand.Cyan, 0.6f) : Brand.Alpha(Brand.Line, 1f), 1f);
        using (var lp = new Pen(Brand.Text3, 1.5f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
        {
            var lx = frame.Right - 20f;
            var ly = frame.Y + 14f;
            g.DrawEllipse(lp, lx - 5f, ly - 5f, 8f, 8f);
            g.DrawLine(lp, lx + 1.8f, ly + 1.8f, lx + 5.2f, ly + 5.2f);
        }
        _optSearchRect = new RectangleF(frame.X + 12, frame.Y + 7, frame.Width - 48, frame.Height - 14);
        var countText = filtered.Count == OptionCatalog.All.Count
            ? OptionCatalog.All.Count + " options"
            : filtered.Count + " of " + OptionCatalog.All.Count + " options";
        Typo.Draw(g, countText, frame.Right + 14, searchY + 8, Typo.Font(10.8f, FontStyle.Bold), filtered.Count == 0 ? Brand.Amber : Brand.Cyan);
        Typo.Draw(g, "Scroll or use the arrow keys · click a value to change it", c.Right, searchY + 8, Typo.Font(10.2f), Brand.Text3, StringAlignment.Far, c.Width - searchW - 180);

        // list card
        var listTop = searchY + searchH + 10f;
        var card = new RectangleF(c.X, listTop, c.Width, Math.Max(60f, c.Bottom - listTop));
        Ui.Card(g, card, 14);
        var inner = RectangleF.Inflate(card, -10, -8);
        var viewTop = inner.Y;
        var viewH = inner.Height;

        if (filtered.Count == 0)
        {
            Typo.Draw(g, "No option matches this filter.", inner.X, viewTop + 24, Typo.Font(12.5f, FontStyle.Bold), Brand.Text2, StringAlignment.Center, inner.Width);
            Typo.Draw(g, "Clear the search box or pick another section chip.", inner.X, viewTop + 46, Typo.Font(10.5f), Brand.Text3, StringAlignment.Center, inner.Width);
            _optMaxScroll = 0f;
            _optScroll = 0f;
            return;
        }

        // measure content so the scroll clamp and thumb are exact before drawing
        var contentH = 0f;
        string? lastGroup = null;
        foreach (var def in filtered)
        {
            var groupKey = def.Section == "suspect" ? "suspect|" + def.Tab : def.Section;
            if (groupKey != lastGroup)
            {
                contentH += OptGroupH;
                lastGroup = groupKey;
            }
            contentH += OptRowH;
        }
        _optMaxScroll = Math.Max(0f, contentH - viewH + 6f);
        if (_optScroll > _optMaxScroll)
            _optScroll = _optMaxScroll;
        if (_optScroll < 0f)
            _optScroll = 0f;

        var s = g.Save();
        g.SetClip(new RectangleF(inner.X, viewTop, inner.Width - 2, viewH));
        _optViewClip = new RectangleF(inner.X, viewTop, inner.Width - 2, viewH);
        var y = viewTop - _optScroll;
        lastGroup = null;
        try
        {
            foreach (var def in filtered)
            {
                var groupKey = def.Section == "suspect" ? "suspect|" + def.Tab : def.Section;
                if (groupKey != lastGroup)
                {
                    if (y + OptGroupH >= viewTop - 4 && y <= viewTop + viewH)
                        DrawOptGroupHeader(g, inner, y, OptSectionHeader(def));
                    y += OptGroupH;
                    lastGroup = groupKey;
                }
                if (y + OptRowH >= viewTop - 2 && y <= viewTop + viewH + 2)
                    DrawOptRow(g, def, new RectangleF(inner.X, y, inner.Width, OptRowH));
                y += OptRowH;
                if (y > viewTop + viewH + OptGroupH + OptRowH)
                    break;
            }
        }
        finally
        {
            _optViewClip = RectangleF.Empty;
            g.Restore(s);
        }

        // top/bottom fade hints when there is more to scroll
        if (_optScroll > 1f)
            Typo.Draw(g, "▲ more above", inner.X + inner.Width / 2f - 40, viewTop + 1, Typo.Font(8.8f, FontStyle.Bold), Brand.Text3, StringAlignment.Center, 80);
        if (_optScroll < _optMaxScroll - 1f)
            Typo.Draw(g, "▼ more below", inner.X + inner.Width / 2f - 40, inner.Bottom - 15, Typo.Font(8.8f, FontStyle.Bold), Brand.Text3, StringAlignment.Center, 80);

        // scrollbar
        if (_optMaxScroll > 0f)
        {
            var track = new RectangleF(inner.Right - 7, viewTop + 4, 5, viewH - 8);
            Ui.FillRound(g, track, 2.5f, Brand.Alpha(Brand.LineSoft, 0.9f));
            var thumbH = Math.Max(28f, track.Height * viewH / contentH);
            var thumbY = track.Y + (track.Height - thumbH) * (_optScroll / _optMaxScroll);
            Ui.FillRound(g, new RectangleF(track.X, thumbY, track.Width, thumbH), 2.5f, Brand.Alpha(Brand.Cyan, 0.6f));
        }
    }

    private void DrawOptGroupHeader(Graphics g, RectangleF inner, float y, string title)
    {
        Typo.Tracked(g, title.ToUpperInvariant(), inner.X + 12, y + 9, 9f, Brand.Cyan, 1.25f);
        var tw = Typo.TrackedWidth(g, title.ToUpperInvariant(), 9f, 1.25f);
        Ui.Divider(g, inner.X + 12 + tw + 12, y + 15, Math.Max(0, inner.Width - tw - 48), Brand.LineSoft);
    }

    private void DrawOptRow(Graphics g, OptionDef def, RectangleF r)
    {
        var raw = OptRaw(def);
        var current = raw.Length > 0 ? raw : def.Default;
        var changed = raw.Length > 0 && !OptValuesEqual(def, raw, def.Default);
        var key = def.FullKey;
        var baseId = "opt:" + key;

        if (changed)
            Ui.FillRound(g, new RectangleF(r.X + 3, r.Y + 12, 3, r.Height - 24), 1.5f, Brand.Cyan);

        // right-hand control width drives how much room the text gets
        var ctrlW = def.Kind switch
        {
            OptionKind.Bool => 46f,
            OptionKind.Int or OptionKind.Float => 138f,
            _ => 200f,
        };
        var textX = r.X + 14;
        var textW = Math.Max(60f, r.Width - 24 - ctrlW - 24);
        Typo.Draw(g, Fit(g, def.Label, 12f, textW), textX, r.Y + 7, Typo.Font(12f), Brand.Text);
        var keyFont = Typo.Font(9.3f, FontStyle.Regular, Typo.Mono);
        Typo.Draw(g, key, textX, r.Y + 26, keyFont, changed ? Brand.Azure : Brand.Text3);
        var keyW = Typo.Width(g, key, 9.3f, FontStyle.Regular, Typo.Mono);
        var meta = def.When.Length > 0 && def.When != "Live" ? def.When.ToUpperInvariant() + " · " : "";
        if (def.Hint.Length > 0 && textW - keyW - 20 > 60)
            Typo.Draw(g, Fit(g, meta + def.Hint, 9.6f, textW - keyW - 14), textX + keyW + 12, r.Y + 25.5f, Typo.Font(9.6f), Brand.Muted);

        Ui.Divider(g, r.X + 12, r.Bottom - 1, r.Width - 24, Brand.Alpha(Brand.LineSoft, 0.55f));

        var cy = r.Y + (r.Height - 24) / 2f;
        switch (def.Kind)
        {
            case OptionKind.Bool:
            {
                var on = OptBoolText(current);
                var captured = def;
                Toggle(g, r.Right - 12 - 42, cy, on, baseId + ":bool", () => OptApply(captured, CustomToml.Bool(!on)));
                break;
            }
            case OptionKind.Enum:
            {
                var pr = new RectangleF(r.Right - 12 - 200, r.Y + (r.Height - 30) / 2f, 200, 30);
                OptValuePill(g, pr, baseId + ":pick", OptDisplay(def, current), changed, true);
                var captured = def;
                Hit(baseId + ":pick", pr, () => OptShowChoices(captured));
                break;
            }
            case OptionKind.Int:
            case OptionKind.Float:
            {
                var rx = r.Right - 12 - 138;
                var minus = new RectangleF(rx, r.Y + (r.Height - 26) / 2f, 26, 26);
                var plus = new RectangleF(rx + 138 - 26, minus.Y, 26, 26);
                var box = new RectangleF(minus.Right + 4, minus.Y, 138 - 52 - 8, 26);
                var captured = def;
                OptStepButton(g, minus, baseId + ":dec", false, () => OptNudge(captured, -1));
                OptStepButton(g, plus, baseId + ":inc", true, () => OptNudge(captured, +1));
                Ui.FillRound(g, box, 7, Brand.Void);
                Ui.StrokeRound(g, box, 7, changed ? Brand.Alpha(Brand.Cyan, 0.45f) : Brand.LineSoft, 1f);
                Typo.Draw(g, Fit(g, OptDisplay(def, current), 10.8f, box.Width - 8, FontStyle.Bold), box.X, box.Y + 5, Typo.Font(10.8f, FontStyle.Bold), changed ? Brand.Cyan : Brand.Text2, StringAlignment.Center, box.Width);
                break;
            }
            default:
            {
                var pr = new RectangleF(r.Right - 12 - 200, r.Y + (r.Height - 30) / 2f, 200, 30);
                OptValuePill(g, pr, baseId + ":text", OptDisplay(def, current), changed, false);
                Hit(baseId + ":text", pr, OpenEditor);
                break;
            }
        }
    }

    private void OptValuePill(Graphics g, RectangleF r, string id, string text, bool changed, bool dropdown)
    {
        var glow = Glow(id);
        Ui.FillRound(g, r, 8, Brand.Mix(Brand.Overlay, Brand.Hover, glow));
        Ui.StrokeRound(g, r, 8, changed ? Brand.Alpha(Brand.Cyan, 0.45f + 0.3f * glow) : Brand.Mix(Brand.LineSoft, Brand.Alpha(Brand.Cyan, 0.55f), glow), 1f);
        var tx = r.X + 10;
        var tw = r.Width - (dropdown ? 34 : 20);
        Typo.Draw(g, Fit(g, text, 10.8f, tw, FontStyle.Bold), tx, r.Y + 7, Typo.Font(10.8f, FontStyle.Bold), changed ? Brand.Cyan : Brand.Text);
        if (dropdown)
        {
            var x = r.Right - 20;
            var y = r.Y + r.Height / 2f;
            using var pen = new Pen(Brand.Mix(Brand.Text3, Brand.Cyan, glow), 1.5f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
            g.DrawLines(pen, [new PointF(x - 4.5f, y - 2f), new PointF(x, y + 2.5f), new PointF(x + 4.5f, y - 2f)]);
        }
    }

    private void OptStepButton(Graphics g, RectangleF r, string id, bool plus, Action onClick)
    {
        var glow = Glow(id);
        Ui.FillRound(g, r, 7, Brand.Mix(Brand.Raised, Brand.Hover, glow));
        Ui.StrokeRound(g, r, 7, Brand.Mix(Brand.LineSoft, Brand.Alpha(Brand.Cyan, 0.6f), glow), 1f);
        Brand.DrawGlyph(g, plus ? "plus" : "minus", new RectangleF(r.X + 6, r.Y + 6, 14, 14), Brand.Mix(Brand.Text2, Brand.Cyan, glow), 1.6f);
        Hit(id, r, onClick);
    }
}
