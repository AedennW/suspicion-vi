using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Text;

namespace Suspicion.Launcher;

/// <summary>One custom-drawn surface for the whole launcher: chrome, sidebar, pages, transitions and hit testing.</summary>
internal sealed partial class ShellView : Control
{
    private sealed record HitTarget(string Id, RectangleF Rect, Action OnClick, bool Hand);

    private readonly MainForm _app;
    private readonly List<HitTarget> _hits = [];
    private readonly List<HitTarget> _chromeHits = [];
    private readonly List<HitTarget> _pageHits = [];
    private List<HitTarget>? _sink;
    private readonly Dictionary<string, float> _glow = new(StringComparer.Ordinal);
    private float _dpi = 1f;
    private string? _hot;
    private string? _pressed;
    private float _pageT = 1f;
    private float _pageDir = 1f;
    private const float PageTransitionSeconds = 0.42f;
    private readonly Dictionary<string, float> _glowVel = new(StringComparer.Ordinal);
    private readonly List<ClickRipple> _ripples = [];
    private RectangleF _content;
    private PointF _hitOffset;
    private DateTime _lastInput = DateTime.UtcNow;

    // Layered paint caches: static chrome and page are rasterised once per state, then blitted.
    // Hover/press feedback is a live overlay on top so animations never re-rasterise text.
    private long _stamp = 1;
    private bool _cachePass;
    private Bitmap? _chromeBmp;
    private Size _chromeSize;
    private string _chromeKey = string.Empty;
    private Bitmap? _pageBmp;
    private string _pageKey = string.Empty;
    private Bitmap? _prevPageBmp;
    private const float GlowEnterSeconds = 0.075f;
    private const float GlowExitSeconds = 0.14f;
    private const float RippleSeconds = 0.52f;

    private sealed class ClickRipple
    {
        public double Start;
        public RectangleF Rect;
        public PointF Origin;
        public Color Accent;
        public float Duration = RippleSeconds;
    }

    public const float SidebarW = 228f;
    public const float TopH = 64f;
    public const float StatusH = 34f;
    public string Page { get; private set; }

    public ShellView(MainForm app)
    {
        _app = app;
        Page = app.Settings.LastPage is { Length: > 0 } p && Pages.All.Contains(p) ? p : Pages.Home;
        // Capture harness hook: open straight on a page without touching the saved LastPage.
        var startPage = Environment.GetEnvironmentVariable("SUSPICION_START_PAGE");
        if (!string.IsNullOrEmpty(startPage) && Pages.All.Contains(startPage))
            Page = startPage;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        UpdateStyles();
        DoubleBuffered = true;
        BackColor = Brand.Void;
        TabStop = false;
        _dpi = DeviceDpi / 96f;
        BuildEditor();
        BuildMusicEditor();
        AllowDrop = true;
        WireModsDragDrop();
        InitExtras();
    }

    public void SetPage(string page)
    {
        if (!Pages.All.Contains(page) || page == Page)
            return;
        if (_editorOpen)
            CloseEditor(discard: true);
        // Keep the outgoing frame so the next paint can crossfade and glide between pages.
        if (_pageBmp is not null)
        {
            _prevPageBmp?.Dispose();
            _prevPageBmp = _pageBmp.Clone(new Rectangle(0, 0, _pageBmp.Width, _pageBmp.Height), _pageBmp.PixelFormat);
        }
        var oldIndex = PageIndex(Page);
        var newIndex = PageIndex(page);
        _pageDir = newIndex >= oldIndex ? 1f : -1f;
        CancelModelSliderDrag();
        _nameOpen = false;
        Page = page;
        _pageT = 0f;
        _app.Settings.LastPage = page;
        _app.SaveSettings();
        _app.OnPageShown(page);
        Refresh();
    }

    internal void SyncAfterSettingsRestore()
    {
        ApplySeasonMode(_app.Settings.SeasonMode);
        ExtrasSettingsChanged();
        Refresh();
    }

    private static int PageIndex(string page)
    {
        for (var i = 0; i < Pages.All.Count; i++)
        {
            if (Pages.All[i] == page)
                return i;
        }
        return 0;
    }

    /// <summary>State changed: drop the cached page and repaint (hover-only animation uses Invalidate).</summary>
    public new void Refresh()
    {
        _stamp++;
        base.Refresh();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        CancelScan();
        base.OnHandleDestroyed(e);
    }
    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        _dpi = DeviceDpi / 96f;
        Refresh();
    }

    private PointF Logical(Point p) => new(p.X / _dpi, p.Y / _dpi);

    private HitTarget? HitAt(PointF pt)
    {
        for (var i = _hits.Count - 1; i >= 0; i--)
        {
            if (_hits[i].Rect.Contains(pt))
                return _hits[i];
        }
        return null;
    }

    private void Hit(string id, RectangleF r, Action? onClick, bool hand = true)
    {
        if (onClick is null)
            return;
        if (_optViewClip.Width > 0f)
        {
            r = RectangleF.Intersect(r, _optViewClip);
            if (r.Width <= 1f || r.Height <= 1f)
                return;
        }
        (_sink ?? _hits).Add(new HitTarget(id, new RectangleF(r.X + _hitOffset.X, r.Y + _hitOffset.Y, r.Width, r.Height), onClick, hand));
    }

    public float Glow(string id) => !_cachePass && _glow.TryGetValue(id, out var v) ? v : 0f;

    private void RebuildHits()
    {
        _hits.Clear();
        _hits.AddRange(_chromeHits);
        _hits.AddRange(_pageHits);
    }

    // ---------- animation ----------
    private readonly HashSet<string> _aliveIds = new(StringComparer.Ordinal);
    private readonly List<string> _deadIds = [];

    private static float SmoothDamp(float current, float target, ref float velocity, float smoothTime, float dt)
    {
        smoothTime = Math.Max(0.0001f, smoothTime);
        var omega = 2f / smoothTime;
        var x = omega * dt;
        var exp = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
        var change = current - target;
        var temp = (velocity + omega * change) * dt;
        velocity = (velocity - omega * temp) * exp;
        return target + (change + temp) * exp;
    }

    public bool Animate(float dt)
    {
        var changed = false;
        var alive = _aliveIds;
        alive.Clear();
        foreach (var h in _hits)
            alive.Add(h.Id);
        foreach (var id in alive)
        {
            var target = id == _hot || id == _pressed ? 1f : 0f;
            _glow.TryGetValue(id, out var cur);
            _glowVel.TryGetValue(id, out var vel);
            if (Math.Abs(cur - target) > 0.0008f || Math.Abs(vel) > 0.0008f)
            {
                var smooth = target > cur ? GlowEnterSeconds : GlowExitSeconds;
                cur = SmoothDamp(cur, target, ref vel, smooth, dt);
                if (Math.Abs(cur - target) < 0.0008f && Math.Abs(vel) < 0.0008f)
                {
                    cur = target;
                    vel = 0f;
                }
                _glow[id] = cur;
                _glowVel[id] = vel;
                changed = true;
            }
        }
        if (_glow.Count > 0 || _glowVel.Count > 0)
        {
            _deadIds.Clear();
            foreach (var key in _glow.Keys)
            {
                if (!alive.Contains(key))
                    _deadIds.Add(key);
            }
            foreach (var key in _glowVel.Keys)
            {
                if (!alive.Contains(key))
                    _deadIds.Add(key);
            }
            foreach (var key in _deadIds)
            {
                _glow.Remove(key);
                _glowVel.Remove(key);
            }
        }
        if (_pageT < 1f)
        {
            _pageT = Math.Min(1f, _pageT + dt / PageTransitionSeconds);
            if (_pageT >= 1f)
            {
                _prevPageBmp?.Dispose();
                _prevPageBmp = null;
            }
            changed = true;
        }
        var now = PaintClock.Elapsed.TotalSeconds;
        for (var i = _ripples.Count - 1; i >= 0; i--)
        {
            if (now - _ripples[i].Start >= _ripples[i].Duration)
                _ripples.RemoveAt(i);
            else
                changed = true;
        }
        if (AnimateExtras(dt))
            changed = true;
        return changed;
    }

    // ---------- input ----------
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var pt = Logical(e.Location);
        _pointer = pt;
        _pointerInside = true;
        _pointerSeenAt = (float)PaintClock.Elapsed.TotalSeconds;
        if (_petDragging)
        {
            DragPet(pt);
            _lastInput = DateTime.UtcNow;
            return;
        }
        if (_modelSliderDragging)
        {
            UpdateModelSlider(pt.X);
            _lastInput = DateTime.UtcNow;
            return;
        }
        if (_musicDragging)
        {
            MusicSliderTo(pt);
            return;
        }
        if (_dropActive)
            UpdateDropHover(pt);
        var hit = HitAt(pt);
        var id = hit?.Id;
        if (id != _hot)
        {
            _hot = id;
            Cursor = hit is { Hand: true } ? Cursors.Hand : id == "fx:pet" ? Cursors.SizeAll : Cursors.Default;
            Invalidate();
        }
        _lastInput = DateTime.UtcNow;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _pointerInside = false;
        if (_hot is not null)
        {
            _hot = null;
            _pressed = null;
            Cursor = Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        // Losing capture mid-drag (alt-tab, popup, another window stealing it) is not a throw.
        if (_petDragging && !Capture)
            EndPetDrag(allowThrow: false);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        var pt = Logical(e.Location);
        var hit = HitAt(pt);
        if (e.Button == MouseButtons.Right)
        {
            if (hit is not null && hit.Id == "fx:pet")
            {
                if (_app.Settings.SlimePet && _extrasInteractive && _slimeAlive)
                    ExplodeSlime();
                return;
            }
            return;
        }
        if (e.Button == MouseButtons.Left)
        {
            if (hit is not null && hit.Id == "fx:pet")
            {
                if (e.Clicks >= 2)
                {
                    if (_app.Settings.SlimePet && _extrasInteractive && _slimeAlive)
                    {
                        _petDragging = false;
                        if (Capture)
                            Capture = false;
                        ExplodeSlime();
                    }
                    return;
                }
                if (TryBeginPetDrag(hit, pt))
                    return;
            }
            if (hit is not null && hit.Id.StartsWith("slider:models.", StringComparison.Ordinal))
            {
                if (TryBeginModelSlider(hit.Id, pt))
                    return;
            }
            if (_musicOpen && _musicSliderRect.Width > 1f &&
                new RectangleF(_musicSliderRect.X - 8, _musicSliderRect.Y - 12, _musicSliderRect.Width + 16, _musicSliderRect.Height + 24).Contains(pt))
            {
                _musicDragging = true;
                MusicSliderTo(pt);
                return;
            }
            if (hit is not null)
            {
                if (_musicOpen && hit.Id != "music:key" && !hit.Id.StartsWith("music:", StringComparison.Ordinal) && !_musicBoxRect.Contains(pt))
                {
                    _musicOpen = false;
                    _musicHits.Clear();
                    HideMusicEditors();
                    // Drop the stale music:* entries now so the click that dismissed the box can't leave ghost hits behind.
                    RebuildHits();
                }
                _pressed = hit.Id;
                Invalidate();
            }
            else
            {
                if (_musicOpen && !_musicBoxRect.Contains(pt))
                {
                    _musicOpen = false;
                    _musicHits.Clear();
                    HideMusicEditors();
                    RebuildHits();
                    Refresh();
                }
                if (pt.Y < TopH && pt.X > SidebarW)
                {
                    if (e.Clicks == 2)
                        _app.ToggleMaximize();
                    else
                        _app.BeginWindowDrag();
                }
            }
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_petDragging)
        {
            if (e.Button == MouseButtons.Left)
                EndPetDrag(allowThrow: true);
            return;
        }
        if (_modelSliderDragging)
        {
            if (e.Button == MouseButtons.Left)
                EndModelSliderDrag();
            return;
        }
        if (_musicDragging)
        {
            _musicDragging = false;
            _app.SaveSettings();
            Refresh();
            return;
        }
        var pressed = _pressed;
        _pressed = null;
        if (e.Button != MouseButtons.Left || pressed is null)
            return;
        var hit = HitAt(Logical(e.Location));
        if (hit is not null && hit.Id == pressed)
        {
            SpawnRipple(hit, Logical(e.Location));
            try
            {
                hit.OnClick();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception or FileNotFoundException)
            {
                _app.ReportError(ex.Message);
            }
            Refresh();
        }
        else
        {
            Invalidate();
        }
    }

    // ---------- paint ----------
    private static readonly bool PaintLogOn = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SUSPICION_PAINT_LOG"));
    private static readonly System.Diagnostics.Stopwatch PaintClock = System.Diagnostics.Stopwatch.StartNew();
    private static double _paintSumMs, _paintMaxMs;
    private static int _paintCount, _paintBucket;

    private static string CurrentPageForLog = "";
    private static void PaintLog(double ms, int hits, double gap, double work, double chrome)
    {
        if (!PaintLogOn)
            return;
        _paintSumMs += ms;
        if (ms > _paintMaxMs) _paintMaxMs = ms;
        _paintCount++;
        if (_paintCount % 4 == 0)
        {
            try
            {
                File.AppendAllText(Environment.GetEnvironmentVariable("SUSPICION_PAINT_LOG")!,
                    $"{PaintClock.Elapsed.TotalSeconds:0.0} tot={ms:0.0} work={work:0.0} chrome={chrome:0.0} gap={gap:0.0} hits={hits} page={CurrentPageForLog}{Environment.NewLine}");
            }
            catch (IOException) { }
        }
        _paintBucket++;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var paintStart = PaintClock.Elapsed.TotalMilliseconds;
        CurrentPageForLog = Page;
        var g = e.Graphics;
        var size = ClientSize;
        var w = size.Width / _dpi;
        var h = size.Height / _dpi;

        EnsureChrome(size, w, h);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImageUnscaled(_chromeBmp!, 0, 0);
        var chromeMs = PaintClock.Elapsed.TotalMilliseconds - paintStart;

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.ScaleTransform(_dpi, _dpi);

        var content = new RectangleF(SidebarW + 26, TopH + 18, Math.Max(10, w - SidebarW - 52), Math.Max(10, h - TopH - StatusH - 34));
        _content = content;

        if (_editorOpen)
        {
            _pageHits.Clear();
            _sink = _pageHits;
            _hitOffset = PointF.Empty;
            Ui.SetSeasonalTint(_season, _app.Settings.SeasonalFx);
            try { DrawTomlEditor(g, content); }
            finally { Ui.SetSeasonalTint(_season, false); _sink = null; }
            RebuildHits();
        }
        else
        {
            EnsurePageBitmap(content);
            if (_pageT < 1f)
                DrawPageTransition(g, content);
            else
            {
                var state = g.Save();
                g.ResetTransform();
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImageUnscaled(_pageBmp!, (int)Math.Round(content.X * _dpi), (int)Math.Round(content.Y * _dpi));
                g.Restore(state);
            }
            RebuildHits();
        }

        // live layer on top of the cached bitmaps: hover/press glow and running pulse
        if (_pageT >= 1f || _editorOpen)
            DrawHoverOverlays(g, w, h);
        DrawRipples(g);

        // live extras layer: seasonal edges/particles and the slime pet sit above page content and below the music box
        _extraHits.Clear();
        if (!_editorOpen && !_dropActive)
        {
            _optViewClip = RectangleF.Empty;
            _sink = _extraHits;
            _hitOffset = PointF.Empty;
            try
            {
                DrawExtras(g, w, h);
            }
            finally
            {
                _sink = null;
            }
        }
        _hits.AddRange(_extraHits);

        // live chrome layer: music key and its box sit above everything and stay out of the chrome cache
        _musicHits.Clear();
        _sink = _musicHits;
        _hitOffset = PointF.Empty;
        try
        {
            DrawMusicToggle(g, h);
            DrawMusicBox(g, w, h);
        }
        finally
        {
            _sink = null;
        }
        _hits.AddRange(_musicHits);
        if (_dropActive)
            DrawDropOverlay(g, w, h);

        // keep the hot id honest when pages change under the cursor
        if (_hot is not null && !_hits.Any(x => x.Id == _hot))
            _hot = null;

        using var border = new Pen(Brand.Line, 1f);
        g.DrawRectangle(border, 0.5f, 0.5f, w - 1, h - 1);
        SyncEditorBounds();
        SyncMusicBounds();
        var work = PaintClock.Elapsed.TotalMilliseconds - paintStart;
        g.Flush();
        var flushed = PaintClock.Elapsed.TotalMilliseconds - paintStart;
        var gap = PaintClock.Elapsed.TotalMilliseconds - LastPaintEnd;
        LastPaintEnd = PaintClock.Elapsed.TotalMilliseconds;
        PaintLog(flushed, _hits.Count, gap, work, chromeMs);
    }

    private static double LastPaintEnd;

    private void EnsureChrome(Size size, float w, float h)
    {
        var key = string.Join("|", size.Width, size.Height, _dpi.ToString("0.###"), Page,
            _app.StatusText, _app.IsRunning, _app.Busy, _app.Maximized, _app.Settings.Callsign, _app.Paths.Root,
            _season, _app.Settings.SeasonalFx, _app.UpdateState, _app.UpdateLatestVersion,
            _app.UpdateState == UpdateState.Downloading ? (int)Math.Round(Math.Max(0d, Math.Min(1d, _app.UpdateProgress)) * 100) : -1);
        if (_chromeBmp is not null && _chromeSize == size && _chromeKey == key)
            return;
        if (_chromeBmp is null || _chromeSize != size)
        {
            _chromeBmp?.Dispose();
            _chromeBmp = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height), PixelFormat.Format32bppPArgb);
        }
        using (var cg = Graphics.FromImage(_chromeBmp))
        {
            cg.SmoothingMode = SmoothingMode.AntiAlias;
            cg.PixelOffsetMode = PixelOffsetMode.HighQuality;
            cg.InterpolationMode = InterpolationMode.HighQualityBicubic;
            cg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            cg.ScaleTransform(_dpi, _dpi);
            _chromeHits.Clear();
            _sink = _chromeHits;
            _hitOffset = PointF.Empty;
            _cachePass = true;
            Ui.SetSeasonalTint(_season, _app.Settings.SeasonalFx);
            try
            {
                DrawBackdrop(cg, w, h);
                DrawSidebar(cg, h);
                DrawTopBar(cg, w);
                DrawStatusBar(cg, w, h);
            }
            finally
            {
                Ui.SetSeasonalTint(_season, false);
                _cachePass = false;
                _sink = null;
            }
        }
        _chromeSize = size;
        _chromeKey = key;
    }

    private void EnsurePageBitmap(RectangleF content)
    {
        var pw = Math.Max(1, (int)Math.Ceiling(content.Width * _dpi));
        var ph = Math.Max(1, (int)Math.Ceiling(content.Height * _dpi));
        var key = string.Join("|", Page, _stamp, pw, ph, _dpi.ToString("0.###"), _nameOpen, _season, _app.Settings.SeasonalFx, _scanVersion);
        if (_pageBmp is not null && _pageKey == key)
            return;
        if (_pageBmp is null || _pageBmp.Width != pw || _pageBmp.Height != ph)
        {
            _pageBmp?.Dispose();
            _pageBmp = new Bitmap(pw, ph, PixelFormat.Format32bppPArgb);
        }
        using (var pg = Graphics.FromImage(_pageBmp))
        {
            pg.SmoothingMode = SmoothingMode.AntiAlias;
            pg.PixelOffsetMode = PixelOffsetMode.HighQuality;
            pg.InterpolationMode = InterpolationMode.HighQualityBicubic;
            pg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            pg.Clear(Color.Transparent);
            pg.ScaleTransform(_dpi, _dpi);
            pg.TranslateTransform(-content.X, -content.Y);
            _pageHits.Clear();
            _sink = _pageHits;
            // Pages draw and register hits in client coordinates (the translate only moves the bitmap);
            // adding the content origin here again shifted every page hit under the cursor.
            _hitOffset = PointF.Empty;
            _cachePass = true;
            Ui.SetSeasonalTint(_season, _app.Settings.SeasonalFx);
            try
            {
                DrawPage(pg, content);
            }
            finally
            {
                Ui.SetSeasonalTint(_season, false);
                _cachePass = false;
                _sink = null;
                _hitOffset = PointF.Empty;
            }
        }
        _pageKey = key;
    }

    private void DrawPageTransition(Graphics g, RectangleF content)
    {
        var pw = _pageBmp!.Width;
        var ph = _pageBmp.Height;
        var t = Math.Clamp(_pageT, 0f, 1f);
        var forward = _pageDir >= 0f;
        var seamT = EaseInOutCubic(t);
        var incoming = EaseOutQuint(t);
        // Forward: new page pushes in from the right while the old one drifts left.
        // Backward: new page enters from the left. A moving clip seam keeps both pages crisp (no ghosted double exposure).
        var dxIn = (int)Math.Round((forward ? 1f : -1f) * 40f * (1f - incoming) * _dpi);
        var dxOut = (int)Math.Round((forward ? -1f : 1f) * 18f * seamT * _dpi);
        var destX = (int)Math.Round(content.X * _dpi);
        var destY = (int)Math.Round(content.Y * _dpi);
        var seamX = forward
            ? destX + (int)Math.Round(pw * (1f - seamT))
            : destX + (int)Math.Round(pw * seamT);

        void Blit(Bitmap bmp, int dx, bool leftSide)
        {
            var x0 = leftSide ? destX : seamX;
            var x1 = leftSide ? seamX : destX + pw;
            if (x1 <= x0)
                return;
            var state = g.Save();
            try
            {
                g.ResetTransform();
                g.SetClip(new RectangleF(x0, destY, x1 - x0, ph), CombineMode.Intersect);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(bmp, new Rectangle(destX + dx, destY, bmp.Width, bmp.Height),
                    0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel);
            }
            finally
            {
                g.Restore(state);
            }
        }

        if (_prevPageBmp is not null)
            Blit(_prevPageBmp, dxOut, leftSide: forward);
        Blit(_pageBmp, dxIn, leftSide: !forward);

        // Soft light seam where the new page overtakes the old.
        if (seamX > destX && seamX < destX + pw)
        {
            var state = g.Save();
            try
            {
                g.ResetTransform();
                var glow = (float)Math.Sin(Math.PI * t);
                using var seam = new Pen(Brand.Alpha(Brand.Cyan, 0.32f * glow), Math.Max(1f, _dpi));
                g.DrawLine(seam, seamX + 0.5f, destY, seamX + 0.5f, destY + ph);
            }
            finally
            {
                g.Restore(state);
            }
        }
    }

    private void DrawHoverOverlays(Graphics g, float w, float h)
    {
        var now = PaintClock.Elapsed.TotalSeconds;
        foreach (var hit in _hits)
        {
            if (!hit.Hand)
                continue;
            var id = hit.Id;
            if (id.StartsWith("slider:", StringComparison.Ordinal) || id.StartsWith("fx:", StringComparison.Ordinal))
                continue;
            var glow = Glow(id);
            var pressed = _pressed == id;
            if (glow <= 0.004f && !pressed)
                continue;
            var r = hit.Rect;
            var a = Math.Clamp(glow, 0f, 1f);
            var radius = r.Height >= 40f ? 11f : r.Height <= 26f ? 7f : 8f;
            var accent = id == "win:close" || id.Contains("danger", StringComparison.OrdinalIgnoreCase) ? Brand.Rose : Brand.Cyan;
            var isNav = id.StartsWith("nav:", StringComparison.Ordinal) || id.StartsWith("sub:", StringComparison.Ordinal);
            var isToggle = id.StartsWith("tg:", StringComparison.Ordinal) || id.StartsWith("seg:", StringComparison.Ordinal);
            var isBig = r.Width >= 150f && r.Height >= 38f;
            if (id == "top:check-updates")
            {
                // Cached chrome already holds the base pill; lift fill 0.10 -> ~0.16 and border ~0.38 -> ~0.68 over it.
                var spec = UpdateButtonSpec();
                var col = spec.Color;
                Ui.FillRound(g, r, 13, Brand.Alpha(col, 0.06f * a + (pressed ? 0.04f : 0f)));
                Ui.StrokeRound(g, r, 13, Brand.Alpha(col, 0.48f * a), 1f);
                continue;
            }
            if (isBig)
            {
                // Hero / wide buttons: soft sheen, a travelling specular band and an aurora rim.
                var saved = g.Save();
                using (var clip = Ui.Round(r, 13f))
                {
                    g.SetClip(clip);
                    using (var sheen = Ui.ClampedBrush(r, [Brand.Alpha(Color.White, 0.02f * a), Brand.Alpha(Color.White, 0.16f * a)], [0f, 0.60f], 90f))
                        g.FillRectangle(sheen, r);
                    if (a > 0.02f)
                    {
                        var phase = (float)((now * 0.75 + (id.GetHashCode() & 7) * 0.11) % 1.0);
                        var bandX = r.X - 70f + (r.Width + 140f) * phase;
                        using var band = new SolidBrush(Brand.Alpha(Color.White, 0.13f * a));
                        var slant = Math.Min(26f, r.Height * 0.55f);
                        var pts = new[]
                        {
                            new PointF(bandX, r.Y), new PointF(bandX + slant, r.Y),
                            new PointF(bandX + slant - 22f, r.Bottom), new PointF(bandX - 22f, r.Bottom),
                        };
                        g.FillPolygon(band, pts);
                    }
                    if (pressed)
                        using (var pb = new SolidBrush(Brand.Alpha(Color.White, 0.10f)))
                            g.FillRectangle(pb, r);
                }
                g.Restore(saved);
                Ui.RimStroke(g, r, 13f, Brand.Alpha(Color.White, 0.42f * a), Brand.Alpha(accent, 0.34f * a), 1.2f, 22f);
                continue;
            }
            if (isNav)
            {
                Ui.FillRound(g, r, 10, Brand.Alpha(Brand.Hover, 0.52f * a + (pressed ? 0.16f : 0f)));
                Ui.StrokeRound(g, r, 10, Brand.Alpha(accent, 0.20f * a), 1f);
                continue;
            }
            if (isToggle)
            {
                var tr = r.Height <= 26f ? RectangleF.Inflate(r, 1.5f, 1.5f) : r;
                var rad = Math.Min(12f, tr.Height / 2f);
                Ui.FillRound(g, tr, rad, Brand.Alpha(accent, (0.11f * a) + (pressed ? 0.10f : 0f)));
                Ui.StrokeRound(g, tr, rad, Brand.Alpha(accent, 0.42f * a + (pressed ? 0.25f : 0f)), 1f);
                continue;
            }
            // Standard buttons / rows: luminous rim, gentle inner lift, crisp press flash.
            Ui.FillRound(g, RectangleF.Inflate(r, 2f, 2f), radius + 2f, Brand.Alpha(accent, 0.055f * a));
            Ui.FillRound(g, r, radius, Brand.Alpha(accent, (0.09f * a) + (pressed ? 0.10f : 0f)));
            var savedStd = g.Save();
            using (var clip = Ui.Round(r, radius))
            {
                g.SetClip(clip);
                using var top = Ui.ClampedBrush(r, [Brand.Alpha(Color.White, 0.10f * a), Brand.Alpha(Color.White, 0f)], [0f, 0.55f], 90f);
                g.FillRectangle(top, r);
                if (pressed)
                    using (var pb = new SolidBrush(Brand.Alpha(accent, 0.10f)))
                        g.FillRectangle(pb, r);
            }
            g.Restore(savedStd);
            Ui.RimStroke(g, r, radius, Brand.Alpha(Color.White, 0.26f * a), Brand.Alpha(accent, 0.34f * a), 1f, 30f);
        }
        if (_app.IsRunning || _app.Busy)
        {
            var y = h - StatusH;
            var dot = _app.Busy ? Brand.Amber : Brand.Green;
            var pulse = 0.55f + 0.45f * (float)Math.Sin(now * 2.6);
            using var pen = new Pen(Brand.Alpha(dot, 0.4f * pulse), 2.5f);
            g.DrawEllipse(pen, SidebarW + 25, y + 10, 14, 14);
        }
    }

    private void SpawnRipple(HitTarget hit, PointF origin)
    {
        if (_ripples.Count >= 10)
            _ripples.RemoveAt(0);
        var accent = hit.Id == "win:close" || hit.Id.Contains("danger", StringComparison.OrdinalIgnoreCase) ? Brand.Rose : Brand.Cyan;
        var big = hit.Rect.Width >= 150f && hit.Rect.Height >= 38f;
        _ripples.Add(new ClickRipple
        {
            Start = PaintClock.Elapsed.TotalSeconds,
            Rect = hit.Rect,
            Origin = origin,
            Accent = accent,
            Duration = big ? 0.56f : 0.44f,
        });
    }

    private void DrawRipples(Graphics g)
    {
        if (_ripples.Count == 0)
            return;
        var now = PaintClock.Elapsed.TotalSeconds;
        foreach (var ripple in _ripples)
        {
            var t = (float)((now - ripple.Start) / ripple.Duration);
            if (t < 0f || t >= 1f)
                continue;
            var ease = EaseOutCubic(t);
            var r = ripple.Rect;
            var maxR = Math.Max(r.Width, r.Height) * (0.72f + 0.58f * ease);
            var rad = Math.Min(12f, Math.Min(r.Width, r.Height) / 2f);
            var saved = g.Save();
            using (var clip = Ui.Round(r, rad))
            {
                g.SetClip(clip, CombineMode.Intersect);
                var radius = Math.Max(1f, maxR * ease);
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(ripple.Origin.X - radius, ripple.Origin.Y - radius, radius * 2f, radius * 2f);
                    using var brush = new PathGradientBrush(path)
                    {
                        CenterColor = Brand.Alpha(Color.White, 0.30f * (1f - t) * (1f - t)),
                        SurroundColors = [Brand.Alpha(ripple.Accent, 0.10f * (1f - t))],
                        CenterPoint = ripple.Origin,
                    };
                    g.FillPath(brush, path);
                }
                using (var ring = new Pen(Brand.Alpha(ripple.Accent, 0.55f * (1f - t) * (1f - t)), 1.6f))
                    g.DrawEllipse(ring, ripple.Origin.X - radius, ripple.Origin.Y - radius, radius * 2f, radius * 2f);
            }
            g.Restore(saved);
        }
    }

    private static float EaseOutCubic(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        var u = 1f - t;
        return 1f - u * u * u;
    }

    private static float EaseOutQuint(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        var u = 1f - t;
        return 1f - u * u * u * u * u;
    }

    private static float EaseInOutCubic(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t < 0.5f ? 4f * t * t * t : 1f - MathF.Pow(-2f * t + 2f, 3f) / 2f;
    }

    private void DrawBackdrop(Graphics g, float w, float h)
    {
        var full = new RectangleF(0, 0, w, h);
        using (var bg = Ui.ClampedBrush(full, [Color.FromArgb(0x09, 0x0D, 0x1A), Brand.Void], [0f, 1f], 90f))
            g.FillRectangle(bg, full);

        // aurora: cyan behind the rail, iris under the lower content, a magenta kiss top-right.
        // The seasonal wash replaces this neutral cast so the season's own palette stays clean.
        var seasonalFx = _app.Settings.SeasonalFx;
        if (!seasonalFx)
        {
            DrawGlow(g, new RectangleF(-220, -220, 780, 680), Brand.Alpha(Brand.Cyan, 0.11f));
            DrawGlow(g, new RectangleF(w - 660, h - 540, 860, 720), Brand.Alpha(Brand.Lavender, 0.10f));
            DrawGlow(g, new RectangleF(w * 0.36f, -320, 760, 560), Brand.Alpha(Brand.Hot, 0.05f));
        }

        // fine dot lattice across the content field
        using (var dot = new SolidBrush(Color.FromArgb(20, 0xCF, 0xE2, 0xFF)))
        {
            const float step = 26f;
            for (var y = TopH + 12f; y < h - StatusH; y += step)
            for (var x = SidebarW + 18f; x < w; x += step)
                g.FillRectangle(dot, x, y, 1.2f, 1.2f);
        }

        // depth at the bottom edge
        var floor = new RectangleF(0, h - 220, w, 220);
        using (var vig = Ui.ClampedBrush(floor, [Brand.Alpha(Brand.Void, 0f), Brand.Alpha(Brand.Void, 0.55f)], null, 90f))
            g.FillRectangle(vig, floor);

        // seasonal wash + motifs ride over the base backdrop; nothing is drawn when seasonal effects are off
        if (seasonalFx)
            Brand.DrawSeasonalAppBackdrop(g, w, h, _season);
    }

    private static void DrawGlow(Graphics g, RectangleF r, Color center)
    {
        using var path = new GraphicsPath();
        path.AddEllipse(r);
        using var brush = new PathGradientBrush(path)
        {
            CenterColor = center,
            SurroundColors = [Color.FromArgb(0, center.R, center.G, center.B)],
            CenterPoint = new PointF(r.X + r.Width / 2f, r.Y + r.Height / 2f),
        };
        g.FillPath(brush, path);
    }

    private void DrawSidebar(Graphics g, float h)
    {
        // brand block — seasonal tile, card backdrop and pixel wordmark when seasonal effects are on
        var seasonalBrand = _app.Settings.SeasonalFx;
        var brandAccent = seasonalBrand ? Brand.SeasonAccent(_season) : Brand.Cyan;
        var sideAccent = seasonalBrand ? Brand.SeasonAccent(_season) : Brand.Cyan;
        var sideAccent2 = seasonalBrand ? Brand.SeasonAccent2(_season) : Brand.Lavender;

        // midnight glass rail; when seasonal effects are on the rail itself takes the season's dark shades
        var railTop = seasonalBrand ? Brand.Mix(Color.FromArgb(0x0C, 0x12, 0x20), Brand.SeasonShadeTop(_season), 0.42f) : Color.FromArgb(0x0C, 0x12, 0x20);
        var railBottom = seasonalBrand ? Brand.Mix(Color.FromArgb(0x07, 0x0A, 0x13), Brand.SeasonShadeBottom(_season), 0.46f) : Color.FromArgb(0x07, 0x0A, 0x13);
        using (var b = Ui.ClampedBrush(new RectangleF(0, 0, SidebarW, h), [railTop, railBottom], null, 90f))
            g.FillRectangle(b, 0, 0, SidebarW, h);
        using (var edge = Ui.ClampedBrush(new RectangleF(SidebarW - 30, 0, 30, h), [Brand.Alpha(sideAccent, 0f), Brand.Alpha(sideAccent, 0.04f)], null, 0f))
            g.FillRectangle(edge, SidebarW - 30, 0, 30, h);
        using (var pen = new Pen(Brand.Alpha(Brand.Line, 0.9f), 1f))
            g.DrawLine(pen, SidebarW - 0.5f, 0, SidebarW - 0.5f, h);
        using (var tick = Ui.ClampedBrush(new RectangleF(SidebarW - 2, 0, 2, 170), [sideAccent, Brand.Alpha(sideAccent2, 0f)], null, 90f))
            g.FillRectangle(tick, SidebarW - 2, 0, 2, 170);
        if (seasonalBrand)
            Brand.DrawSeasonalBrandBackdrop(g, new RectangleF(10, 11, SidebarW - 20, 61), _season);
        if (seasonalBrand)
            Brand.DrawSeasonalAppMark(g, new RectangleF(19, 17, 42, 42), _season);
        else
            Brand.DrawAppMark(g, new RectangleF(18, 16, 42, 42));
        var nameW = Typo.TrackedWidth(g, Brand.Name, 17f, 1.6f);
        Typo.Tracked(g, Brand.Name, 70, 22, 17f, Brand.Text, 1.6f);
        Typo.Tracked(g, Brand.Edition, 70 + nameW + 8, 24, 11.5f, brandAccent, 1.2f);
        Typo.Tracked(g, seasonalBrand ? Brand.SeasonLabel(_season) + " EDITION" : "CALIBRATION SUITE", 70, 45, 8.2f,
            seasonalBrand ? brandAccent : Brand.Text3, 1.3f);
        Ui.Divider(g, 18, 76, SidebarW - 36);

        // Nested rail: 7 top-level groups; the active group unfolds its pages underneath.
        var currentGroup = Pages.GroupOf(Page);
        var y = 90f;
        foreach (var grp in Pages.Groups)
        {
            var inGroup = grp.Id == currentGroup.Id;
            var r = new RectangleF(12, y, SidebarW - 24, 42);
            var id = "nav:" + grp.Id;
            var glow = Glow(id);
            if (inGroup)
            {
                Ui.FillRound(g, r, 11, seasonalBrand ? Brand.Mix(Color.FromArgb(0x14, 0x1E, 0x31), sideAccent, 0.05f) : Color.FromArgb(0x14, 0x1E, 0x31));
                Ui.RimStroke(g, r, 11, Brand.Alpha(sideAccent, 0.60f), Brand.Alpha(sideAccent2, 0.35f), 1f, 20f);
                Ui.FillRoundGradient(g, new RectangleF(r.X + 1, r.Y + 9, 3, 24), 1.5f, sideAccent, seasonalBrand ? sideAccent2 : Brand.Azure, 90f);
                Ui.FillRoundGradient(g, new RectangleF(r.X + 4, r.Y + 2, 46, r.Height - 4), 9, Brand.Alpha(sideAccent, 0.10f), Brand.Alpha(sideAccent, 0f), 0f);
            }
            else if (glow > 0.01f)
            {
                Ui.FillRound(g, r, 11, Brand.Alpha(Brand.Raised, glow));
                Ui.StrokeRound(g, r, 11, Brand.Alpha(sideAccent, 0.22f * glow), 1f);
            }
            var iconColor = inGroup ? sideAccent : Brand.Mix(Brand.Text3, Brand.Text, glow);
            var textColor = inGroup ? Brand.Text : Brand.Mix(Brand.Text2, Brand.Text, glow);
            Brand.DrawGlyph(g, grp.Glyph, new RectangleF(r.X + 16, r.Y + 11, 20, 20), iconColor, inGroup ? 1.8f : 1.5f);
            Typo.Draw(g, grp.Label, r.X + 48, r.Y + 11, Typo.Font(13f, inGroup ? FontStyle.Bold : FontStyle.Regular), textColor);
            if (grp.Pages.Length > 1)
            {
                // chevron mirrors the open state
                var cx = r.Right - 20;
                var cy = r.Y + 21;
                using var cp = new Pen(Brand.Mix(Brand.Text3, Brand.Text, glow), 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                if (inGroup)
                {
                    g.DrawLine(cp, cx - 4, cy + 2, cx, cy - 2);
                    g.DrawLine(cp, cx, cy - 2, cx + 4, cy + 2);
                }
                else
                {
                    g.DrawLine(cp, cx - 2, cy - 4, cx + 2, cy);
                    g.DrawLine(cp, cx + 2, cy, cx - 2, cy + 4);
                }
            }
            var first = grp.Pages[0];
            Hit(id, r, () => SetPage(first));
            y += 46;
            if (!inGroup)
                continue;
            if (grp.Pages.Length > 1)
            {
                foreach (var sub in grp.Pages)
                {
                    var meta = Pages.Meta[sub];
                    var active = sub == Page;
                    var sr = new RectangleF(28, y, SidebarW - 40, 30);
                    var sglow = Glow("sub:" + sub);
                    if (active)
                    {
                        Ui.FillRound(g, sr, 8, seasonalBrand ? Brand.Mix(Color.FromArgb(0x17, 0x22, 0x36), sideAccent, 0.05f) : Color.FromArgb(0x17, 0x22, 0x36));
                        Ui.StrokeRound(g, sr, 8, Brand.Alpha(sideAccent, 0.24f), 1f);
                        Ui.FillRoundGradient(g, new RectangleF(sr.X + 8, sr.Y + 9, 4, 12), 2f, sideAccent, sideAccent2, 90f);
                    }
                    else if (sglow > 0.01f)
                    {
                        Ui.FillRound(g, sr, 8, Brand.Alpha(Brand.Raised, sglow));
                    }
                    Typo.Draw(g, meta.Title, sr.X + 22, sr.Y + 6, Typo.Font(12f, active ? FontStyle.Bold : FontStyle.Regular),
                        active ? Brand.Text : Brand.Mix(Brand.Text2, Brand.Text, sglow));
                    Hit("sub:" + sub, sr, () => SetPage(sub));
                    y += 32;
                }
                y += 6;
            }
        }

        // footer card
        var foot = new RectangleF(14, h - StatusH - 88, SidebarW - 28, 74);
        Ui.Glass(g, foot, 13, Color.FromArgb(0x15, 0x20, 0x36), Color.FromArgb(0x0A, 0x0F, 0x1B), Brand.Alpha(brandAccent, 0.4f), 0.45f, 0.92f);
        if (seasonalBrand)
            Brand.DrawSeasonalAppMark(g, new RectangleF(foot.X + 11, foot.Y + 13, 30, 30), _season);
        else
            Brand.DrawAppMark(g, new RectangleF(foot.X + 11, foot.Y + 13, 30, 30));
        Typo.Tracked(g, Brand.Name + " " + Brand.Edition, foot.X + 48, foot.Y + 13, 11.5f, Brand.Text, 1.1f);
        Typo.Draw(g, $"Launcher v{Brand.Version} · own build", foot.X + 48, foot.Y + 31, Typo.Font(9.3f), Brand.Text3);
        Ui.Divider(g, foot.X + 12, foot.Y + 51, foot.Width - 24);
        Typo.Draw(g, Brand.Slogan, foot.X + 13, foot.Y + 56, Typo.Font(9.6f, FontStyle.Italic), Brand.Alpha(brandAccent, 0.9f));
        Ui.GlowDot(g, foot.Right - 16, foot.Y + 15, 2.4f, Brand.Green, 0.5f);
    }

    private void DrawTopBar(Graphics g, float w)
    {
        var meta = Pages.Meta[Page];
        var grp = Pages.GroupOf(Page);
        var seasonal = _app.Settings.SeasonalFx;
        var topAccent = seasonal ? Brand.SeasonAccent(_season) : Brand.Cyan;
        var topAccent2 = seasonal ? Brand.SeasonAccent2(_season) : Brand.Lavender;
        if (seasonal)
        {
            // soft seasonal wash behind the header and a thin seasonal keyline over the hairline
            var band = new RectangleF(SidebarW, 0, Math.Max(1f, w - SidebarW), TopH);
            using (var wash = Ui.ClampedBrush(band, [Brand.Alpha(topAccent, 0.14f), Brand.Alpha(topAccent2, 0.055f), Brand.Alpha(Brand.Void, 0f)], [0f, 0.55f, 1f], 0f))
                g.FillRectangle(wash, band);
            using (var keyline = Ui.ClampedBrush(new RectangleF(SidebarW, TopH - 2, Math.Max(1f, w - SidebarW), 1.5f), [Brand.Alpha(topAccent, 0.55f), Brand.Alpha(topAccent2, 0.12f), Brand.Alpha(topAccent, 0f)], [0f, 0.5f, 1f], 0f))
                g.FillRectangle(keyline, SidebarW, TopH - 2, Math.Max(1f, w - SidebarW), 1.5f);
        }
        Ui.FillRoundGradient(g, new RectangleF(SidebarW + 14, 17, 3, 30), 1.5f, topAccent, topAccent2, 90f);
        Typo.Tracked(g, grp.Label.ToUpperInvariant() + "  /  " + Brand.WindowTitle.ToUpperInvariant(), SidebarW + 28, 10, 8.2f, Brand.Alpha(topAccent, 0.85f), 1.3f);
        Typo.Draw(g, meta.Title, SidebarW + 28, 21, Typo.Font(21f, FontStyle.Bold, Typo.Display), Brand.Text);
        var titleW = Typo.Width(g, meta.Title, 21f, FontStyle.Bold, Typo.Display);
        Typo.Draw(g, meta.Subtitle, SidebarW + 28 + titleW + 16, 30, Typo.Font(11f), Brand.Text3);

        // window buttons
        var bx = w - 12 - 36;
        WinButton(g, "win:close", new RectangleF(bx, 14, 36, 34), "close", Brand.Rose, () => _app.RequestClose());
        bx -= 38;
        WinButton(g, "win:max", new RectangleF(bx, 14, 36, 34), _app.Maximized ? "restore" : "maximize", topAccent, () => _app.ToggleMaximize());
        bx -= 38;
        WinButton(g, "win:min", new RectangleF(bx, 14, 36, 34), "minimize", topAccent, () => _app.RequestMinimize());

        // status + preset pills sit left of the window controls
        bx -= 12;
        var presetText = _app.CustomActive ? "CUSTOM TOML" : _app.CurrentPreset.Name.Split(" - ")[0].ToUpperInvariant();
        var prW = Ui.PillWidth(g, presetText, 9f, 11f);
        var px = bx - prW;

        // updater pill sits left of the preset pill; hidden entirely when the updater is disabled
        if (_app.UpdateState != UpdateState.Disabled)
        {
            var spec = UpdateButtonSpec();
            var uBtn = new RectangleF(px - 8 - 132, 18, 132, 26);
            var dim = spec.Actionable ? 1f : 0.5f;
            var glow = spec.Actionable ? Glow("top:check-updates") : 0f;
            var uCol = spec.Color;
            Ui.FillRound(g, uBtn, 13, Brand.Alpha(uCol, (0.10f + 0.06f * glow) * dim));
            Ui.StrokeRound(g, uBtn, 13, Brand.Alpha(uCol, (spec.Actionable ? 0.38f + 0.30f * glow : 0.26f) * dim), 1f);
            var uLabel = Fit(g, spec.Label, 9.5f, 116, FontStyle.Bold);
            Typo.DrawCentered(g, uLabel, uBtn.X + uBtn.Width / 2f, uBtn.Y + uBtn.Height / 2f, Typo.Font(9.5f, FontStyle.Bold), Brand.Alpha(Brand.Mix(uCol, Brand.Text, 0.35f), dim));
            if (spec.Actionable && spec.OnClick is not null)
                Hit("top:check-updates", uBtn, spec.OnClick);
        }

        var presetTint = seasonal ? topAccent2 : Brand.Lavender;
        Ui.Pill(g, px, 18, presetText, _app.CustomActive ? Brand.Amber : Brand.Alpha(presetTint, 0.95f), Brand.Alpha(presetTint, 0.12f), 9f, 11f, 26f);
        // status pill sits left of the preset pill; when the updater pill is visible it shifts further left by 8 px.
        bx = _app.UpdateState != UpdateState.Disabled ? px - 8 - 132 - 8 : px - 8;
        var stText = _app.Busy ? "WORKING" : _app.IsRunning ? "RUNNING" : "READY";
        var stColor = _app.Busy ? Brand.Amber : _app.IsRunning ? Brand.Green : Brand.Cyan;
        var stW = Ui.PillWidth(g, stText, 9f, 11f, dot: true);
        Ui.Pill(g, bx - stW, 18, stText, stColor, Brand.Alpha(stColor, 0.10f), 9f, 11f, 26f, dot: true);

        // hairline under the bar
        var line = new RectangleF(SidebarW, TopH - 1, w - SidebarW, 1f);
        using (var lb = Ui.ClampedBrush(line, [Brand.Alpha(Brand.Line, 0f), Brand.Line, Brand.Alpha(Brand.Line, 0f)], [0f, 0.4f, 1f], 0f))
            g.FillRectangle(lb, line);
    }

    /// <summary>Top-bar updater pill model: label, colour, actionable flag and click handler for the current state.</summary>
    private (string Label, Color Color, bool Actionable, Action? OnClick) UpdateButtonSpec()
    {
        var accent = _app.Settings.SeasonalFx ? Brand.SeasonAccent(_season) : Brand.Cyan;
        var latest = _app.UpdateLatestVersion;
        switch (_app.UpdateState)
        {
            case UpdateState.Idle:
                return ("Check updates", Brand.Text2, true, () => _ = _app.CheckForUpdatesAsync(true));
            case UpdateState.Checking:
                return ("Checking…", Brand.Text3, false, null);
            case UpdateState.UpToDate:
                return ("Up to date", Brand.Green, false, null);
            case UpdateState.Available:
                return ($"Update {latest}", accent, true, () => _app.StartUpdateDownload());
            case UpdateState.Downloading:
                return (_app.UpdateProgress >= 0d
                    ? $"Downloading {(int)Math.Round(_app.UpdateProgress * 100d)}%"
                    : "Downloading…", accent, false, null);
            case UpdateState.Verifying:
                return ("Verifying…", accent, false, null);
            case UpdateState.Ready:
                return ("Restart to update", Brand.Green, true, () => _app.InstallUpdateAndRestart());
            case UpdateState.Installing:
                return ("Restarting…", Brand.Text3, false, null);
            case UpdateState.Failed:
                return ("Update failed", Brand.Rose, true, () => _ = _app.CheckForUpdatesAsync(true));
            default:
                return (string.Empty, Brand.Text2, false, null);
        }
    }

    private void WinButton(Graphics g, string id, RectangleF r, string glyph, Color accent, Action onClick)
    {
        var glow = Glow(id);
        if (glow > 0.01f)
        {
            Ui.FillRound(g, r, 10, Brand.Alpha(accent, 0.18f * glow));
            Ui.StrokeRound(g, r, 10, Brand.Alpha(accent, 0.40f * glow), 1f);
        }
        Brand.DrawGlyph(g, glyph, new RectangleF(r.X + 9, r.Y + 8, 18, 18), Brand.Mix(Brand.Text3, Brand.Text, glow), 1.5f);
        Hit(id, r, onClick);
    }

    private void DrawStatusBar(Graphics g, float w, float h)
    {
        var y = h - StatusH;
        var statusSeason = _app.Settings.SeasonalFx ? Brand.SeasonShadeBottom(_season) : Brand.Void;
        using (var b = Ui.ClampedBrush(new RectangleF(SidebarW, y, w - SidebarW, StatusH), [Brand.Alpha(Brand.Mix(Brand.Void, statusSeason, 0.35f), 0.62f), Brand.Alpha(Brand.Void, 0.94f)], null, 90f))
            g.FillRectangle(b, SidebarW, y, w - SidebarW, StatusH);
        Ui.Divider(g, SidebarW, y, w - SidebarW);

        var running = _app.IsRunning;
        var dot = _app.Busy ? Brand.Amber : running ? Brand.Green : Brand.Cyan;
        Ui.GlowDot(g, SidebarW + 31, y + 17.5f, 3.2f, dot, 0.5f);
        var status = _app.StatusText;
        Typo.Draw(g, status, SidebarW + 46, y + 9, Typo.Font(11.2f), Brand.Text2, StringAlignment.Near, Math.Max(100, w - SidebarW - 440));

        var right = $"{_app.Settings.Callsign}  ·  store: {_app.Paths.Root}";
        var rw = Typo.Width(g, right, 10f, FontStyle.Regular, Typo.Mono);
        Typo.Draw(g, right, w - 24 - rw, y + 10f, Typo.Font(10f, FontStyle.Regular, Typo.Mono), Brand.Muted);
    }

    private void DrawPage(Graphics g, RectangleF c)
    {
        _optViewClip = RectangleF.Empty;
        if (_editorOpen)
        {
            DrawTomlEditor(g, c);
            return;
        }
        switch (Page)
        {
            case Pages.Home: DrawHome(g, c); break;
            case Pages.Graphics: DrawGraphics(g, c); break;
            case Pages.Models: DrawModels(g, c); break;
            case Pages.Display: DrawDisplay(g, c); break;
            case Pages.Nvidia: DrawNvidia(g, c); break;
            case Pages.Performance: DrawPerformance(g, c); break;
            case Pages.Boost: DrawBoost(g, c); break;
            case Pages.Mods: DrawMods(g, c); break;
            case Pages.Bench: DrawBench(g, c); break;
            case Pages.Pc: DrawPc(g, c); break;
            case Pages.Saves: DrawSaves(g, c); break;
            case Pages.Achievements: DrawAchievements(g, c); break;
            case Pages.Storage: DrawStorage(g, c); break;
            case Pages.Versions: DrawVersions(g, c); break;
            case Pages.Diagnostics: DrawDiagnostics(g, c); break;
            case Pages.News: DrawNews(g, c); break;
            case Pages.Community: DrawCommunity(g, c); break;
            case Pages.Settings: DrawSettings(g, c); break;
            case Pages.Controls: DrawControls(g, c); break;
            case Pages.Overlay: DrawOverlay(g, c); break;
            case Pages.Options: DrawOptionsExplorer(g, c); break;
            case Pages.Presets: DrawPresets(g, c); break;
            default: DrawHome(g, c); break;
        }
    }

    // ---------- shared controls ----------
    private bool Button(Graphics g, string id, RectangleF r, string label, string style = "ghost", string? icon = null, bool enabled = true, Action? onClick = null, float fontSize = 12f)
    {
        var glow = enabled ? Glow(id) : 0f;
        var press = !_cachePass && _pressed == id && enabled ? 1.2f : 0f;
        var textColor = Brand.Text;
        switch (style)
        {
            case "primary":
            {
                var top = Brand.Mix(Color.FromArgb(0xA8, 0xF4, 0xFF), Color.White, glow * 0.45f);
                var mid = Brand.Mix(Color.FromArgb(0x3F, 0xC9, 0xFF), Brand.SilverBot, glow * 0.35f);
                var bot = Brand.Mix(Color.FromArgb(0x5A, 0x8C, 0xFF), Brand.Azure, glow * 0.30f);
                if (!enabled)
                {
                    top = Color.FromArgb(0x26, 0x33, 0x47);
                    mid = Color.FromArgb(0x20, 0x2B, 0x3D);
                    bot = Color.FromArgb(0x1A, 0x24, 0x35);
                }
                // layered aurora drop glow
                Ui.FillRound(g, new RectangleF(r.X + 4, r.Y + 6, r.Width - 8, r.Height - 2), 13, Color.FromArgb(enabled ? (int)(46 + 46 * glow) : 10, Brand.Cyan));
                Ui.FillRound(g, new RectangleF(r.X + 10, r.Y + 4, r.Width - 20, r.Height - 6), 13, Color.FromArgb(enabled ? (int)(24 + 30 * glow) : 0, Brand.Azure));
                var body = new RectangleF(r.X, r.Y + press, r.Width, r.Height);
                Ui.FillRoundGradient(g, body, 13, [top, mid, bot], [0f, 0.45f, 1f], 90f);
                var saved = g.Save();
                using (var clip = Ui.Round(body, 13))
                {
                    g.SetClip(clip);
                    using (var gloss = Ui.ClampedBrush(new RectangleF(body.X, body.Y, body.Width, body.Height * 0.55f), [Color.FromArgb(96, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)], [0f, 1f], 90f))
                        g.FillRectangle(gloss, body.X, body.Y, body.Width, body.Height * 0.55f);
                    if (glow > 0.01f && enabled)
                    {
                        var bandX = body.X - 80 + (body.Width + 160) * glow;
                        using var band = new SolidBrush(Color.FromArgb((int)(80 * glow), 255, 255, 255));
                        var pts = new[] { new PointF(bandX, body.Y), new PointF(bandX + 34, body.Y), new PointF(bandX + 8, body.Bottom), new PointF(bandX - 26, body.Bottom) };
                        g.FillPolygon(band, pts);
                    }
                }
                g.Restore(saved);
                Ui.RimStroke(g, body, 13, Brand.Alpha(Color.White, enabled ? 0.55f : 0.12f), Brand.Alpha(Brand.Cyan, enabled ? 0.20f : 0.05f), 1f, 0f);
                textColor = enabled ? Brand.Ink : Brand.Muted;
                break;
            }
            case "danger":
            {
                var top = Brand.Mix(Color.FromArgb(0xFF, 0xA8, 0xBC), Color.White, glow * 0.30f);
                var bot = Brand.Mix(Color.FromArgb(0xD8, 0x46, 0x6C), Brand.Rose, glow * 0.45f);
                if (!enabled)
                {
                    top = Color.FromArgb(0x26, 0x33, 0x47);
                    bot = Color.FromArgb(0x1A, 0x24, 0x35);
                }
                Ui.FillRound(g, new RectangleF(r.X + 2, r.Y + 5, r.Width - 4, r.Height - 2), 12, Color.FromArgb(enabled ? (int)(44 + 40 * glow) : 8, Brand.Rose));
                var body = new RectangleF(r.X, r.Y + press, r.Width, r.Height);
                Ui.FillRoundGradient(g, body, 12, top, bot, 90f);
                if (enabled)
                    Ui.RimStroke(g, body, 12, Brand.Alpha(Color.White, 0.45f), Brand.Alpha(Brand.Rose, 0.2f), 1f, 0f);
                textColor = enabled ? Color.FromArgb(0x1A, 0x05, 0x0C) : Brand.Muted;
                break;
            }
            case "outline":
            {
                Ui.FillRoundGradient(g, r, 10, Brand.Mix(Brand.Raised, Brand.Hover, glow), Brand.Mix(Brand.Base, Brand.Raised, glow), 90f);
                if (enabled)
                    Ui.RimStroke(g, r, 10, Brand.Alpha(Brand.Mix(Brand.Line, Brand.Cyan, glow * 0.75f), 0.9f), Brand.Alpha(Brand.Mix(Brand.LineSoft, Brand.Lavender, glow * 0.5f), 0.85f), 1f, 30f);
                else
                    Ui.StrokeRound(g, r, 10, Brand.LineSoft, 1f);
                textColor = enabled ? Brand.Mix(Brand.Text, Color.White, glow * 0.5f) : Brand.Muted;
                break;
            }
            case "card":
            {
                Ui.FillRoundGradient(g, r, 10, Brand.Mix(Brand.Raised, Brand.Hover, glow * 0.7f), Brand.Mix(Color.FromArgb(0x0B, 0x11, 0x1D), Brand.Raised, glow * 0.5f), 90f);
                Ui.StrokeRound(g, r, 10, enabled ? Brand.Alpha(Brand.Mix(Brand.Line, Brand.Cyan, glow * 0.6f), 0.95f) : Brand.LineSoft, 1f);
                textColor = enabled ? Brand.Text : Brand.Muted;
                break;
            }
            default: // ghost
            {
                if (glow > 0.01f)
                {
                    Ui.FillRound(g, r, 9, Brand.Alpha(Brand.Hover, glow * 0.85f));
                    Ui.StrokeRound(g, r, 9, Brand.Alpha(Brand.Cyan, 0.25f * glow), 1f);
                }
                textColor = enabled ? Brand.Mix(Brand.Text2, Brand.Text, glow) : Brand.Muted;
                break;
            }
        }
        if (!enabled)
            textColor = Brand.Muted;
        var display = style is "primary" or "danger";
        var font = display ? Typo.Font(fontSize, FontStyle.Bold, Typo.Display) : Typo.Font(fontSize, FontStyle.Regular);
        var family = display ? Typo.Display : Typo.Ui;
        var ink = Typo.InkSize(label, fontSize, font.Style, family);
        var isz = fontSize >= 14f ? 20f : 16f;
        var gap = fontSize >= 14f ? 10f : 8f;
        var iconW = icon is null ? 0f : isz + gap;
        var startX = r.X + (r.Width - ink.Width - iconW) / 2f;
        if (icon is not null)
            Brand.DrawGlyph(g, icon, new RectangleF(startX, r.Y + (r.Height - isz) / 2f, isz, isz), textColor, 1.75f);
        // Centre on the glyph outline, not the padded line box: keeps pixel-font labels optically centred.
        Typo.DrawCentered(g, label, startX + iconW + ink.Width / 2f, r.Y + r.Height / 2f, font, textColor, family);
        if (enabled && onClick is not null)
            Hit(id, r, onClick);
        return enabled && glow > 0.5f;
    }

    private void Toggle(Graphics g, float x, float y, bool on, string id, Action onClick, bool enabled = true)
    {
        var r = new RectangleF(x, y, 42, 24);
        var glow = enabled ? Glow(id) : 0f;
        if (on)
        {
            Ui.FillRound(g, new RectangleF(x - 1, y + 2, 44, 24), 12, Brand.Alpha(Brand.Cyan, 0.16f + 0.14f * glow));
            Ui.FillRoundGradient(g, r, 12, [Brand.Mix(Color.FromArgb(0x6F, 0xF2, 0xFF), Color.White, glow * 0.25f), Brand.Mix(Color.FromArgb(0x5A, 0x8C, 0xFF), Brand.Cyan, glow * 0.3f)], null, 0f);
            Ui.RimStroke(g, r, 12, Brand.Alpha(Color.White, 0.42f), Brand.Alpha(Brand.Azure, 0.30f), 1f, 0f);
        }
        else
        {
            Ui.FillRoundGradient(g, r, 12, Brand.Mix(Color.FromArgb(0x1A, 0x24, 0x38), Color.FromArgb(0x26, 0x36, 0x50), glow), Brand.Mix(Color.FromArgb(0x13, 0x1B, 0x2C), Color.FromArgb(0x1D, 0x2A, 0x40), glow), 90f);
            Ui.StrokeRound(g, r, 12, Brand.Alpha(Brand.Line, 0.9f), 1f);
        }
        var kx = on ? r.Right - 21 : r.X + 3;
        using (var shadow = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
            g.FillEllipse(shadow, kx, y + 4.5f, 18, 18);
        using (var knob = new SolidBrush(on ? Color.White : Brand.Mix(Brand.Text3, Brand.Text, glow)))
            g.FillEllipse(knob, kx, y + 3, 18, 18);
        if (on)
        {
            using var kb = new SolidBrush(Brand.Alpha(Brand.Cyan, 0.55f));
            g.FillEllipse(kb, kx + 7.4f, y + 10.4f, 3.2f, 3.2f);
        }
        if (enabled)
            Hit(id, r, onClick);
    }

    private void ToggleRow(Graphics g, RectangleF r, string label, string? hint, string id, bool on, Action onClick, bool enabled = true, string? badge = null)
    {
        var glow = enabled ? Glow(id) : 0f;
        if (glow > 0.01f)
            Ui.FillRound(g, r, 8, Brand.Alpha(Brand.Hover, glow * 0.45f));
        Typo.Draw(g, label, r.X + 10, r.Y + (hint is null ? (r.Height - 17) / 2f : 6f), Typo.Font(12.5f), enabled ? Brand.Mix(Brand.Text, Color.White, glow) : Brand.Muted);
        if (badge is not null)
        {
            var bw = Typo.Width(g, label, 12.5f);
            var bx = r.X + 10 + bw + 10;
            var color = badge.StartsWith("fix", StringComparison.OrdinalIgnoreCase) ? Brand.Green : Brand.Cyan;
            Ui.Pill(g, bx, r.Y + (hint is null ? (r.Height - 18) / 2f : 5f), badge, color, Brand.Alpha(color, 0.12f), 9f, 7f, 18f);
        }
        if (hint is not null)
            Typo.Draw(g, hint, r.X + 10, r.Y + 24, Typo.Font(10f), Brand.Text3, StringAlignment.Near, r.Width - 70);
        Toggle(g, r.Right - 52, r.Y + (r.Height - 24) / 2f, on, id, onClick, enabled);
    }

    private void Segmented(Graphics g, RectangleF r, string idPrefix, string[] options, string current, Action<string> pick, bool enabled = true, float fontSize = 11.5f)
    {
        Ui.FillRound(g, r, 9, Brand.Void);
        Ui.StrokeRound(g, r, 9, Brand.LineSoft, 1f);
        var segW = (r.Width - 6) / options.Length;
        var selAccent = _app.Settings.SeasonalFx ? Brand.SeasonAccent(_season) : Brand.Cyan;
        for (var i = 0; i < options.Length; i++)
        {
            var opt = options[i];
            var id = $"{idPrefix}:{i}";
            var sr = new RectangleF(r.X + 3 + i * segW, r.Y + 3, segW, r.Height - 6);
            var selected = string.Equals(opt, current, StringComparison.OrdinalIgnoreCase);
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
            var label = opt switch
            {
                "perf" => "Perf",
                "ultra-quality" => "Ultra Q",
                "1 level down" => "1 down",
                "2 levels down" => "2 down",
                "playstation" => "PS",
                "pt-BR" => "PT-BR",
                "zh-CN" => "简中",
                "zh-TW" => "繁中",
                "match_monitor" => "Monitor",
                "top-left" => "Top L",
                "top-center" => "Top C",
                "top-right" => "Top R",
                "bottom-left" => "Bot L",
                "bottom-right" => "Bot R",
                "0" when idPrefix.EndsWith("sharpening", StringComparison.Ordinal) || idPrefix.EndsWith("texture_bias", StringComparison.Ordinal) => "0",
                "0" when idPrefix.EndsWith("stream_budget", StringComparison.Ordinal) => "No cap",
                _ => Pretty(opt),
            };
            // Shrink a label just enough to sit inside its segment instead of clipping mid-word.
            var fs = fontSize;
            while (fs > 9f && Typo.Width(g, label, fs, selected ? FontStyle.Bold : FontStyle.Regular) > segW - 8)
                fs -= 0.5f;
            Typo.Draw(g, label, sr.X, sr.Y + (sr.Height - Typo.Font(fs, selected ? FontStyle.Bold : FontStyle.Regular).GetHeight(g)) / 2f - 0.5f,
                Typo.Font(fs, selected ? FontStyle.Bold : FontStyle.Regular), selected ? selAccent : enabled ? Brand.Mix(Brand.Text2, Brand.Text, glow) : Brand.Muted,
                StringAlignment.Center, sr.Width);
            if (enabled)
            {
                var captured = opt;
                Hit(id, sr, () => pick(captured));
            }
        }
    }

    internal static string Pretty(string opt) => opt switch
    {
        "dlss" => "DLSS",
        "fsr" => "FSR",
        "xess" => "XeSS",
        "dittosr" => "DittoSR",
        "dlss_streamline" => "Streamline",
        "dlss_ngx" => "NGX",
        "perf" => "Performance",
        "ultra-perf" => "Ultra Perf",
        "ultra-quality" => "Ultra Quality",
        "reflex_boost" => "Boost",
        "reflex" => "Reflex",
        "frame_warp" => "Frame Warp",
        "off" => "Off",
        "on" => "On",
        "auto" => "Auto",
        "native" => "Native",
        "default" => "Default",
        "crisp" => "Crisp",
        "max" => "Max",
        "raw" => "Raw",
        "rr" => "RR",
        "quality" => "Quality",
        "balanced" => "Balanced",
        "high" => "High",
        "medium" => "Medium",
        "low" => "Low",
        "ultra" => "Ultra",
        "0" => "Uncapped",
        "30" => "30 fps",
        "60" => "60 fps",
        "144" => "144 fps",
        "30s" => "30 s",
        "60s" => "60 s",
        "120s" => "120 s",
        "j" => "J",
        "k" => "K",
        "l" => "L",
        "m" => "M",
        "true" => "On",
        "false" => "Off",
        "match_monitor" => "Match monitor",
        "borderless" => "Borderless",
        "fullscreen" => "Fullscreen",
        "windowed" => "Windowed",
        "manual" => "Manual",
        "auto_vrr" => "Auto VRR",
        "top-left" => "Top left",
        "top-center" => "Top center",
        "top-right" => "Top right",
        "bottom-left" => "Bottom left",
        "bottom-right" => "Bottom right",
        "mini" => "Mini",
        "modern" => "Modern",
        "classic" => "Classic",
        "vodka" => "Vodka",
        "custom" => "Custom",
        "intro" => "Intro",
        "all" => "All",
        "xbox" => "Xbox",
        "playstation" => "PlayStation",
        "steam" => "Steam",
        "keys" => "Keys",
        "vanilla" => "Vanilla",
        "renodrt" => "RenoDRT",
        "renodx" => "RenoDX",
        "psychov" => "PsychoV",
        "aces" => "ACES",
        "dice" => "DICE",
        "reinhard" => "Reinhard",
        "nis" => "NIS",
        "cas" => "CAS",
        "rcas" => "RCAS",
        "projection" => "Projection",
        "synced" => "Synced",
        "real" => "Real",
        "full" => "Full",
        "en" => "English",
        "de" => "Deutsch",
        "fr" => "Français",
        "pl" => "Polski",
        "tr" => "Türkçe",
        "es" => "Español",
        "ru" => "Русский",
        "zh-CN" => "中文 (简)",
        "zh-TW" => "中文 (繁)",
        "pt-BR" => "Português (BR)",
        _ => opt.Length > 0 ? char.ToUpperInvariant(opt[0]) + opt[1..] : opt,
    };

    /// <summary>A settings row: label + optional hint at the left, a segmented control on the right.</summary>
    private void RowSegmented(Graphics g, RectangleF r, string label, string? hint, string[] options, string current, string idPrefix, Action<string> pick, bool enabled = true)
    {
        var w = Math.Min(r.Width * 0.5f, Math.Max(168f, options.Length * 62f));
        Typo.Draw(g, label, r.X + 4, r.Y + (hint is null ? (r.Height - 17) / 2f : 4f), Typo.Font(12.5f), enabled ? Brand.Text : Brand.Muted);
        if (hint is not null)
            Typo.Draw(g, hint, r.X + 4, r.Y + 22, Typo.Font(10f), Brand.Text3, StringAlignment.Near, r.Width - w - 24);
        Segmented(g, new RectangleF(r.Right - w, r.Y + (r.Height - 30) / 2f, w, 30), idPrefix, options, current, pick, enabled, 11f);
    }

    private void CardHeader(Graphics g, RectangleF r, string title, string? right = null, Color? rightColor = null)
    {
        Typo.Tracked(g, title.ToUpperInvariant(), r.X, r.Y, 9.6f, Brand.Text3, 1.4f);
        if (right is not null)
        {
            var w = Typo.TrackedWidth(g, right, 9.6f, 1.2f);
            Typo.Tracked(g, right, r.Right - w, r.Y, 9.6f, rightColor ?? Brand.Cyan, 1.2f);
        }
        Ui.Divider(g, r.X, r.Y + 20, r.Width, Brand.LineSoft);
    }

    private static readonly Dictionary<(string, float, int, FontStyle, string), string> FitCache = new();
    private static readonly Dictionary<(string, float, int, int, FontStyle), string[]> WrapCache = new();

    private static string Fit(Graphics g, string text, float px, float maxW, FontStyle style = FontStyle.Regular, string family = Typo.Ui)
    {
        if (string.IsNullOrEmpty(text) || maxW <= 8)
            return string.Empty;
        var key = (text, px, (int)Math.Round(maxW * 2), style, family);
        if (FitCache.TryGetValue(key, out var hit))
            return hit;
        var font = Typo.Font(px, style, family);
        string result;
        if (Typo.Measure(g, text, font).Width <= maxW)
        {
            result = text;
        }
        else
        {
            var lo = 0;
            var hi = text.Length;
            while (lo < hi)
            {
                var mid = (lo + hi + 1) / 2;
                if (Typo.Measure(g, text[..mid] + "…", font).Width <= maxW)
                    lo = mid;
                else
                    hi = mid - 1;
            }
            result = lo <= 0 ? string.Empty : text[..lo].TrimEnd() + "…";
        }
        if (FitCache.Count > 4096)
            FitCache.Clear();
        FitCache[key] = result;
        return result;
    }

    /// <summary>Greedy word wrap; returns up to `maxLines` lines (last line ellipsised when cut).</summary>
    private static string[] Wrap(Graphics g, string text, float px, float maxW, int maxLines, FontStyle style = FontStyle.Regular)
    {
        if (string.IsNullOrWhiteSpace(text) || maxW <= 20)
            return [];
        var key = (text, px, (int)Math.Round(maxW * 2), maxLines, style);
        if (WrapCache.TryGetValue(key, out var hit))
            return hit;
        var font = Typo.Font(px, style);
        var lines = new List<string>();
        foreach (var paragraph in text.Split('\n'))
        {
            var words = paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var cur = new StringBuilder();
            foreach (var word in words)
            {
                var candidate = cur.Length == 0 ? word : cur + " " + word;
                if (Typo.Measure(g, candidate, font).Width <= maxW)
                {
                    cur.Clear().Append(candidate);
                }
                else
                {
                    if (cur.Length > 0)
                    {
                        lines.Add(cur.ToString());
                        cur.Clear();
                        if (lines.Count >= maxLines)
                            break;
                    }
                    cur.Append(word);
                }
            }
            if (lines.Count >= maxLines)
                break;
            if (cur.Length > 0)
                lines.Add(cur.ToString());
            if (lines.Count >= maxLines)
                break;
        }
        if (lines.Count > maxLines)
            lines.RemoveRange(maxLines, lines.Count - maxLines);
        else if (lines.Count == maxLines && lines[^1].Length < text.Replace("\n", " ").Length && text.Length > 0)
        {
            // Only ellipsise when content was actually cut - detected by the caller's own truncation below.
            var joined = string.Join(' ', lines).Replace("  ", " ");
            if (joined.Length < text.Replace("\n", " ").Length - 1)
                lines[^1] = Fit(g, lines[^1] + "…", px, maxW, style);
        }
        var result = lines.ToArray();
        if (WrapCache.Count > 4096)
            WrapCache.Clear();
        WrapCache[key] = result;
        return result;
    }

    private void Paragraph(Graphics g, string text, float x, float y, float maxW, float px, Color color, int maxLines, float lineGap = 4f, FontStyle style = FontStyle.Regular)
    {
        var lines = Wrap(g, text, px, maxW, maxLines, style);
        var font = Typo.Font(px, style);
        var lh = font.GetHeight(g) + lineGap;
        for (var i = 0; i < lines.Length; i++)
            Typo.Draw(g, lines[i], x, y + i * lh, font, color);
    }

    private void Stat(Graphics g, RectangleF r, string label, string value, Color? valueColor = null, float valueSize = 18f)
    {
        Typo.Tracked(g, label, r.X, r.Y, 8.6f, Brand.Text3, 1.1f);
        Typo.Draw(g, value, r.X, r.Y + 16, Typo.Font(valueSize, FontStyle.Bold), valueColor ?? Brand.Text, StringAlignment.Near, r.Width);
    }

    private void SectionTitle(Graphics g, float x, float y, string text)
    {
        Typo.Tracked(g, text.ToUpperInvariant(), x, y, 9.5f, Brand.Text3, 1.4f);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        _prevPageBmp?.Dispose();
        _prevPageBmp = null;
        SyncEditorBounds();
        SyncMusicBounds();
        SyncOptionSearchBounds();
        ExtrasOnResize();
        Refresh();
    }
}
