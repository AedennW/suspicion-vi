using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Suspicion.Launcher;

internal enum Season { Winter, Spring, Summer, Autumn }

// Live overlay layer: seasonal particles/edges and the pixel slime pet.
// Sits above the cached page, below the music box and drop overlay. Both toggles off -> zero work.
internal sealed partial class ShellView
{
    private struct FxParticle
    {
        public float X, Y, Vx, Vy, Size, Phase;
        public byte Kind, ColorIdx;
        public bool Alive;
    }

    private struct FxSpark
    {
        public float X, Y, Vx, Vy, Life, MaxLife, Size;
        public byte Kind, ColorIdx;
        public bool Alive;
    }

    private struct SplatDrop
    {
        public float X, Y, Size, Tail, Delay, FlyTime;
        public byte Tint;
        public bool Drip;
    }

    private struct SlimeDrop
    {
        public float X, Y, Vx, Vy, Life, MaxLife, Size;
        public byte Tint;
        public bool Alive;
    }

    private const int MaxParticles = 170;
    private const int MaxSparks = 200;
    private const int MaxSplatDrops = 96;
    private const int MaxSlimeDrops = 120;
    private const float SlimeRespawnSeconds = 4f;
    private const float SlimeSplatSeconds = 3.8f;
    private const float SlimeShakeLimit = 9f;
    private const float SlimeShakeMinSweep = 14f;
    // Throw only on release: the pointer must still be moving within this window before mouse-up.
    // Holding the slime still (or a stalled release after a yank) drops it in place instead of launching it.
    private const float SlimeThrowSpeed = 260f;
    private const float SlimeThrowReleaseWindow = 0.22f;
    private const float SlimeThrowMinDrag = 12f;
    private const float SlimeThrowMinLaunch = 420f;
    private const float SlimeThrowMaxSpeed = 1500f;
    private const float SlimeGravity = 1500f;
    private const float SlimeCell = 4f;
    // Bottom-left tray that holds the slime's home; the slime always respawns here.
    private const float SlimeBoxW = 124f;
    private const float SlimeBoxH = 104f;
    private const float SlimeBoxMargin = 10f;
    private const float SlimeHomeOffY = 62f;
    private const float SlimeClickWindow = 0.38f;
    private const float SlimeClickFallDelay = 0.38f;
    // Body rows draw one cell below the anchor: the winter hat, scarf and glasses offsets are tuned to the 9-row layout.
    private const int SlimeRowOffset = 1;
    // Underdamped spring for the drop/respawn squash-stretch settle (rebounds once or twice, then rests).
    private const float SlimeSettleK = 240f;
    private const float SlimeSettleDamp = 11f;
    private const float SlimeTrailStep = 7f;

    // Opt-in event log for ui-click-test.ps1 (same pattern as SUSPICION_PAINT_LOG).
    private static readonly bool FxLogOn = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SUSPICION_FX_LOG"));

    private static void FxLog(string evt)
    {
        if (!FxLogOn)
            return;
        try
        {
            File.AppendAllText(Environment.GetEnvironmentVariable("SUSPICION_FX_LOG")!, evt + Environment.NewLine);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    // Slime palette layout: 0 body, 1 shade, 2 top light, 3 ink, 4 mid, 5 deep, 6 feet, 7 shine, 8 pale.
    // Palette 0 is the default blue pet.
    private static readonly Color[][] SlimePalettes =
    [
        [Color.FromArgb(0x4F, 0xB6, 0xFF), Color.FromArgb(0x1D, 0x5F, 0xC4), Color.FromArgb(0x8F, 0xD9, 0xFF), Color.FromArgb(0x08, 0x12, 0x26), Color.FromArgb(0x3D, 0x9B, 0xFF), Color.FromArgb(0x2C, 0x80, 0xEE), Color.FromArgb(0x1B, 0x5B, 0xC6), Color.FromArgb(0xEA, 0xF8, 0xFF), Color.FromArgb(0xC7, 0xED, 0xFF)],
        [Color.FromArgb(0xFF, 0x7A, 0xD1), Color.FromArgb(0xB8, 0x3A, 0x8E), Color.FromArgb(0xFF, 0xB8, 0xE8), Color.FromArgb(0x2A, 0x0E, 0x22), Color.FromArgb(0xFF, 0x5C, 0xC2), Color.FromArgb(0xE5, 0x45, 0xA8), Color.FromArgb(0xB8, 0x3A, 0x8E), Color.FromArgb(0xFF, 0xF0, 0xFA), Color.FromArgb(0xFF, 0xD3, 0xF1)],
        [Color.FromArgb(0x5F, 0xE6, 0xFF), Color.FromArgb(0x23, 0x89, 0xB8), Color.FromArgb(0xB4, 0xF3, 0xFF), Color.FromArgb(0x0A, 0x22, 0x30), Color.FromArgb(0x3F, 0xD3, 0xF7), Color.FromArgb(0x29, 0xB4, 0xDF), Color.FromArgb(0x1A, 0x86, 0xB4), Color.FromArgb(0xF0, 0xFC, 0xFF), Color.FromArgb(0xD2, 0xF8, 0xFF)],
        [Color.FromArgb(0xFF, 0xC2, 0x4D), Color.FromArgb(0xB8, 0x7A, 0x1E), Color.FromArgb(0xFF, 0xE0, 0x8F), Color.FromArgb(0x2A, 0x1C, 0x08), Color.FromArgb(0xFF, 0xB2, 0x2E), Color.FromArgb(0xF0, 0x9C, 0x1C), Color.FromArgb(0xC2, 0x7C, 0x1A), Color.FromArgb(0xFF, 0xF8, 0xE6), Color.FromArgb(0xFF, 0xEA, 0xB8)],
    ];

    private static readonly Color[] WinterFxColors =
        [Color.FromArgb(0xFF, 0xFF, 0xFF), Color.FromArgb(0xDC, 0xF1, 0xFF), Color.FromArgb(0xB6, 0xE3, 0xFF), Color.FromArgb(0x8F, 0xCF, 0xF7)];

    private static readonly Color[] SpringFxColors =
        [Color.FromArgb(0xFF, 0xC8, 0xE1), Color.FromArgb(0xFF, 0x9A, 0xC8), Color.FromArgb(0xFF, 0xF2, 0xAE), Color.FromArgb(0xBC, 0xF2, 0xC4), Color.FromArgb(0xFF, 0xFF, 0xFF)];

    private static readonly Color[] SummerFxColors =
        [Color.FromArgb(0x9A, 0xDC, 0xFF), Color.FromArgb(0x5C, 0xB6, 0xFF), Color.FromArgb(0xFF, 0xEC, 0xA6), Color.FromArgb(0xBE, 0xF6, 0xFF), Color.FromArgb(0xFF, 0xFF, 0xFF)];

    private static readonly Color[] AutumnFxColors =
        [Color.FromArgb(0xFF, 0xB3, 0x47), Color.FromArgb(0xE8, 0x74, 0x2A), Color.FromArgb(0xCB, 0x4A, 0x2B), Color.FromArgb(0xFF, 0xD2, 0x7A), Color.FromArgb(0x9B, 0x5B, 0x2A)];

    // 16x8 pixel slime, clean stepped blob with eyes, blue by default.
    // L light, B body, M mid, D deep, F feet, W shine, E eye.
    private static readonly string[] SlimeBodyRows =
    [
        "...LLLLLL.......",
        "..LBWLBBBL......",
        ".MMEMMMMEMM.....",
        ".MMMMMMMMMM.....",
        ".MMMMMMMMMMMM...",
        "DDDDDDDDDDDDDDD.",
        ".FFF.FFF.FFF....",
        ".....FFF........",
    ];

    // ---------- extras state ----------
    private readonly List<HitTarget> _extraHits = [];
    private readonly FxParticle[] _particles = new FxParticle[MaxParticles];
    private readonly FxSpark[] _sparks = new FxSpark[MaxSparks];
    private readonly SplatDrop[] _splatDrops = new SplatDrop[MaxSplatDrops];
    private readonly SolidBrush _fxBrush = new(Color.White);
    private Random _fxRandom = new(0x51A7E);
    private int _particleCount;
    private int _sparkCursor;
    private string _particleKey = string.Empty;
    private Season _season = Season.Winter;
    private bool _extrasInteractive;
    private float _logicalW, _logicalH;
    private PointF _pointer;
    private bool _pointerInside;
    private float _pointerSeenAt = -10f;
    private float _seasonFlash;

    private Bitmap? _edgeBmp;
    private string _edgeKey = string.Empty;

    // Slime state
    private bool _slimeAlive = true;
    private float _slimeDeadT;
    private float _slimeX, _slimeY, _slimeNX = 0.955f, _slimeNY = 0.93f;
    private float _slimeW, _slimeH;
    private bool _slimePosInit;
    private bool _slimeAtHome = true;
    private float _slimeGrowth;
    private float _petShake;
    private float _petShakeAt;
    private float _petShakeAccum;
    private int _petShakeDir;
    private float _petLastClickAt = -10f;
    private bool _slimeFallPending;
    private float _slimeFallAt;
    private bool _slimeEatDirty;
    private float _slimeEatSaveAt;
    private bool _petDragging;
    private float _petGrabX, _petGrabY;
    private float _petDragMoved;
    private float _petDownAt;
    private float _petVelX, _petVelY;
    private float _petRawVelX, _petRawVelY;
    private float _petLastDragAt;
    private float _petDragLastX, _petDragLastY, _petDragLastAt;
    private float _petWarp;
    private float _petWarpPhase;

    // Throw + wall splat state
    private bool _slimeThrown;
    private float _slimeVelX, _slimeVelY;
    private bool _slimeSplatActive;
    // Shake burst: a full-window radial slime blast instead of a wall impact decal.
    private bool _splatBurst;
    private float _splatX, _splatY;
    private int _splatSide;
    private int _splatCount;

    // Throw trail / splat debris pixels
    private readonly SlimeDrop[] _slimeDrops = new SlimeDrop[MaxSlimeDrops];
    private int _slimeDropCursor;
    private float _slimeTrailAccum;

    // Squash-stretch settle (+ = squashed, - = stretched); springs back to 0.
    private float _slimeSettle;
    private float _slimeSettleVel;

    /// <summary>Parses a season name or alias; "auto" and blanks return false. Keep the alias list in sync with engine season.rs::from_key.</summary>
    internal static bool TryParseSeason(string? raw, out Season season)
    {
        season = default;
        if (string.IsNullOrWhiteSpace(raw))
            return false;
        switch (raw.Trim().ToLowerInvariant())
        {
            case "winter" or "dec" or "december" or "jan" or "january" or "feb" or "february" or "snow": season = Season.Winter; return true;
            case "spring" or "mar" or "march" or "apr" or "april" or "may" or "petals": season = Season.Spring; return true;
            case "summer" or "jun" or "june" or "jul" or "july" or "aug" or "august" or "rain": season = Season.Summer; return true;
            case "autumn" or "fall" or "sep" or "september" or "oct" or "october" or "nov" or "november" or "leaves": season = Season.Autumn; return true;
            default: return false;
        }
    }

    /// <summary>Explicit process override (tests/CLI) wins, then the launcher's pinned season, then the calendar month.</summary>
    internal static Season DetectSeason(string? mode = null)
    {
        if (TryParseSeason(Environment.GetEnvironmentVariable("SUSPICION_SEASON"), out var forced))
            return forced;
        if (TryParseSeason(mode, out var chosen))
            return chosen;
        return DateTime.Now.Month switch
        {
            12 or 1 or 2 => Season.Winter,
            3 or 4 or 5 => Season.Spring,
            6 or 7 or 8 => Season.Summer,
            _ => Season.Autumn,
        };
    }

    /// <summary>Canonical lowercase season key shared with the engine's SUSPICION_SEASON contract.</summary>
    internal static string SeasonKey(Season season) => season switch
    {
        Season.Winter => "winter",
        Season.Spring => "spring",
        Season.Summer => "summer",
        _ => "autumn",
    };

    internal static string CurrentSeasonKey(string? mode = null) => SeasonKey(DetectSeason(mode));

    private static Color[] SeasonFxColors(byte kind) => kind switch
    {
        0 => WinterFxColors,
        1 => SpringFxColors,
        2 => SummerFxColors,
        _ => AutumnFxColors,
    };

    private Color SeasonAccent => Brand.SeasonAccent(_season);

    private string SeasonName => _season switch
    {
        Season.Winter => "Winter",
        Season.Spring => "Spring",
        Season.Summer => "Summer",
        _ => "Autumn",
    };

    private string SeasonFxLabel => _season switch
    {
        Season.Winter => "Snow",
        Season.Spring => "Petals",
        Season.Summer => "Rain",
        _ => "Leaves",
    };

    private byte SeasonParticleKind => _season switch
    {
        Season.Winter => 0,
        Season.Spring => 1,
        Season.Summer => 2,
        _ => 3,
    };

    private void InitExtras()
    {
        _season = DetectSeason(_app.Settings.SeasonMode);
        // Slime home is always the bottom-left tray; persisted SlimeX/SlimeY are ignored.
        _slimeAtHome = true;
    }

    // ---------- animation ----------
    private bool AnimateExtras(float dt)
    {
        var seasonal = _app.Settings.SeasonalFx;
        var slime = _app.Settings.SlimePet;
        if (!seasonal && !slime)
            return false;
        var now = (float)PaintClock.Elapsed.TotalSeconds;
        if (seasonal)
        {
            EnsureParticles(_logicalW, _logicalH);
            AdvanceParticles(dt, now);
        }
        if (slime)
        {
            AdvanceSlime(dt, now);
            AdvanceSlimeDrops(dt);
        }
        AdvanceSparks(dt);
        if (_seasonFlash > 0f)
            _seasonFlash = Math.Max(0f, _seasonFlash - dt * 2.4f);
        return true;
    }

    private int TargetParticleCount(float w, float h)
    {
        var area = w * h;
        return _season switch
        {
            Season.Winter => (int)Math.Clamp(area / 7000f, 50f, 168f),
            Season.Spring => (int)Math.Clamp(area / 11000f, 45f, 110f),
            Season.Summer => (int)Math.Clamp(area / 8000f, 60f, 150f),
            _ => (int)Math.Clamp(area / 12000f, 40f, 100f),
        };
    }

    private void EnsureParticles(float w, float h)
    {
        if (w <= 10f || h <= 10f)
            return;
        var key = $"{_season}|{(int)w}|{(int)h}";
        if (_particleKey == key)
            return;
        _particleKey = key;
        _fxRandom = new Random(0x51A7E + (int)_season * 977 + (int)w * 31 + (int)h * 17);
        _particleCount = Math.Min(MaxParticles, TargetParticleCount(w, h));
        for (var i = 0; i < _particles.Length; i++)
        {
            _particles[i].Alive = false;
            if (i < _particleCount)
            {
                InitParticle(ref _particles[i], w, h, true);
                _particles[i].Alive = true;
            }
        }
        Array.Clear(_sparks, 0, _sparks.Length);
        _sparkCursor = 0;
    }

    private void InitParticle(ref FxParticle p, float w, float h, bool anywhere)
    {
        var rnd = _fxRandom;
        p.Kind = SeasonParticleKind;
        p.ColorIdx = (byte)rnd.Next(0, SeasonFxColors(p.Kind).Length);
        p.X = (float)(rnd.NextDouble() * w);
        p.Y = anywhere ? (float)(rnd.NextDouble() * h) : -12f - (float)(rnd.NextDouble() * 28f);
        p.Phase = (float)(rnd.NextDouble() * MathF.Tau);
        switch (p.Kind)
        {
            case 0:
                p.Size = 2f + (float)rnd.NextDouble() * 2.4f;
                p.Vx = -10f + (float)rnd.NextDouble() * 20f;
                p.Vy = 20f + (float)rnd.NextDouble() * 30f;
                break;
            case 1:
                p.Size = 2.6f + (float)rnd.NextDouble() * 1.4f;
                p.Vx = -18f + (float)rnd.NextDouble() * 36f;
                p.Vy = 24f + (float)rnd.NextDouble() * 26f;
                break;
            case 2:
                p.Size = 8f + (float)rnd.NextDouble() * 9f;
                p.Vx = -75f + (float)rnd.NextDouble() * 30f;
                p.Vy = 380f + (float)rnd.NextDouble() * 260f;
                break;
            default:
                p.Size = 3.4f + (float)rnd.NextDouble() * 1.6f;
                p.Vx = -22f + (float)rnd.NextDouble() * 44f;
                p.Vy = 30f + (float)rnd.NextDouble() * 30f;
                break;
        }
    }

    private void AdvanceParticles(float dt, float now)
    {
        if (_particleCount <= 0 || _logicalW <= 10f || _logicalH <= 10f)
            return;
        var w = _logicalW;
        var h = _logicalH;
        // A synthetic or very fast move can race the control's MouseLeave; keep the pointer
        // live for a short grace window after the last move.
        var pointerLive = _pointerInside || now - _pointerSeenAt < 0.25f;
        var pointerOn = pointerLive && _extrasInteractive && !_editorOpen && !_nameOpen;
        var slimeOn = _app.Settings.SlimePet && _slimeAlive && _extrasInteractive && !_nameOpen;
        var slimeR = 28f + _slimeGrowth * 8f;
        for (var i = 0; i < _particleCount; i++)
        {
            ref var p = ref _particles[i];
            if (!p.Alive)
                continue;
            switch (p.Kind)
            {
                case 0:
                    p.X += (p.Vx + MathF.Sin(now * 1.25f + p.Phase) * 15f) * dt;
                    p.Y += p.Vy * dt;
                    break;
                case 1:
                    p.X += (p.Vx + MathF.Sin(now * 1.1f + p.Phase) * 26f) * dt;
                    p.Y += p.Vy * dt;
                    break;
                case 2:
                    p.X += p.Vx * dt;
                    p.Y += p.Vy * dt;
                    break;
                default:
                    p.X += (p.Vx + MathF.Sin(now * 0.95f + p.Phase) * 22f) * dt;
                    p.Y += p.Vy * dt;
                    break;
            }
            if (p.Y > h + 14f || p.Y < -40f || p.X < -24f || p.X > w + 24f)
            {
                InitParticle(ref p, w, h, false);
                continue;
            }
            if (slimeOn)
            {
                var sx = p.X - _slimeX;
                var sy = p.Y - (_slimeY - 2f);
                if (sx * sx + sy * sy < slimeR * slimeR)
                {
                    SlimeEat(ref p, now);
                    continue;
                }
            }
            if (pointerOn)
            {
                var dx = p.X - _pointer.X;
                var dy = p.Y - _pointer.Y;
                var hitR = p.Kind == 2 ? 9f : 8f + p.Size;
                if (dx * dx + dy * dy < hitR * hitR)
                {
                    FxLog("pop:" + p.Kind);
                    SpawnSparks(p.X, p.Y, p.Kind, p.Kind == 0 ? 5 : 4, 26f, 92f, 0.24f, 0.46f);
                    InitParticle(ref p, w, h, false);
                }
            }
        }
    }

    private void SlimeEat(ref FxParticle p, float now)
    {
        FxLog("eat");
        SpawnSparks(p.X, p.Y, p.Kind, 2, 18f, 46f, 0.22f, 0.38f);
        _slimeGrowth = Math.Min(1f, _slimeGrowth + 0.14f);
        _app.Settings.SlimeEaten = Math.Min(999999, _app.Settings.SlimeEaten + 1);
        _slimeEatDirty = true;
        if (_slimeEatSaveAt <= 0f)
            _slimeEatSaveAt = now + 3f;
        InitParticle(ref p, _logicalW, _logicalH, false);
    }

    private void SpawnSparks(float x, float y, byte kind, int count, float speedMin, float speedMax, float lifeMin, float lifeMax)
    {
        var rnd = _fxRandom;
        var colorCount = kind == 4 ? 3 : SeasonFxColors(kind).Length;
        for (var n = 0; n < count; n++)
        {
            var slot = -1;
            for (var tries = 0; tries < _sparks.Length; tries++)
            {
                var idx = (_sparkCursor + tries) % _sparks.Length;
                if (!_sparks[idx].Alive)
                {
                    slot = idx;
                    _sparkCursor = (idx + 1) % _sparks.Length;
                    break;
                }
            }
            if (slot < 0)
            {
                slot = _sparkCursor;
                _sparkCursor = (_sparkCursor + 1) % _sparks.Length;
            }
            var angle = (float)(rnd.NextDouble() * MathF.Tau);
            var speed = speedMin + (float)rnd.NextDouble() * (speedMax - speedMin);
            var life = lifeMin + (float)rnd.NextDouble() * (lifeMax - lifeMin);
            ref var s = ref _sparks[slot];
            s.X = x;
            s.Y = y;
            s.Vx = MathF.Cos(angle) * speed;
            s.Vy = MathF.Sin(angle) * speed - 18f;
            s.Life = life;
            s.MaxLife = life;
            s.Size = 2f + (float)rnd.NextDouble() * 2.2f;
            s.Kind = kind;
            s.ColorIdx = (byte)rnd.Next(0, colorCount);
            s.Alive = true;
        }
    }

    private void AdvanceSparks(float dt)
    {
        for (var i = 0; i < _sparks.Length; i++)
        {
            ref var s = ref _sparks[i];
            if (!s.Alive)
                continue;
            s.Life -= dt;
            if (s.Life <= 0f)
            {
                s.Alive = false;
                continue;
            }
            s.X += s.Vx * dt;
            s.Y += s.Vy * dt;
            s.Vy += (s.Kind == 2 ? 240f : s.Kind == 0 ? 30f : 110f) * dt;
        }
    }

    // ---------- drawing: live extras layer ----------
    private void DrawExtras(Graphics g, float w, float h)
    {
        _logicalW = w;
        _logicalH = h;
        _extrasInteractive = !_nameOpen && !_dropActive && !_editorOpen;
        var seasonal = _app.Settings.SeasonalFx;
        var slime = _app.Settings.SlimePet;
        if (!seasonal && !slime)
            return;
        var now = (float)PaintClock.Elapsed.TotalSeconds;
        if (seasonal)
            DrawSeasonalEdge(g, w, h);
        if (seasonal)
            DrawBrandSeasonFx(g, now);
        if (seasonal)
            DrawParticles(g, now);
        if (slime)
            DrawSlime(g, w, h, now);
        DrawSparks(g);
        if (seasonal && _seasonFlash > 0.01f)
            DrawSeasonFlash(g, w, h);
    }

    private void DrawBrandSeasonFx(Graphics g, float now)
    {
        var saved = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.None;
            Brand.DrawSeasonalAppFx(g, new RectangleF(12, 9, 58, 58), _season, now);
            if (Page == Pages.Home && _content.Width > 10f)
                Brand.DrawSeasonalAppFx(g, new RectangleF(_content.X + 22, _content.Y + 30, 160, 160), _season, now);
        }
        finally
        {
            g.Restore(saved);
        }
    }

    private void DrawParticles(Graphics g, float now)
    {
        if (_particleCount <= 0)
            return;
        var saved = g.Save();
        g.SmoothingMode = SmoothingMode.None;
        for (var i = 0; i < _particleCount; i++)
        {
            ref var p = ref _particles[i];
            if (!p.Alive)
                continue;
            var col = SeasonFxColors(p.Kind)[p.ColorIdx];
            switch (p.Kind)
            {
                case 0:
                {
                    var s = p.Size;
                    _fxBrush.Color = Color.FromArgb(238, 0xFF, 0xFF, 0xFF);
                    g.FillRectangle(_fxBrush, p.X - s / 2f, p.Y - s / 2f, s, s);
                    if (s >= 2.8f)
                    {
                        _fxBrush.Color = Color.FromArgb(205, 0xD8, 0xF0, 0xFF);
                        g.FillRectangle(_fxBrush, p.X - s / 2f - 1.6f, p.Y - 0.5f, 1.6f, 1f);
                        g.FillRectangle(_fxBrush, p.X + s / 2f, p.Y - 0.5f, 1.6f, 1f);
                        g.FillRectangle(_fxBrush, p.X - 0.5f, p.Y - s / 2f - 1.6f, 1f, 1.6f);
                        g.FillRectangle(_fxBrush, p.X - 0.5f, p.Y + s / 2f, 1f, 1.6f);
                    }
                    break;
                }
                case 1:
                {
                    var flutter = MathF.Abs(MathF.Sin(now * 2.4f + p.Phase));
                    var pw = 2f + 2.2f * flutter;
                    _fxBrush.Color = Color.FromArgb(230, col);
                    g.FillRectangle(_fxBrush, p.X - pw / 2f, p.Y - 1.2f, pw, 2.4f);
                    _fxBrush.Color = Color.FromArgb(235, 0xFF, 0xFF, 0xFF);
                    g.FillRectangle(_fxBrush, p.X - 0.6f, p.Y - 0.6f, 1.2f, 1.2f);
                    break;
                }
                case 2:
                {
                    _fxBrush.Color = Color.FromArgb(165, col);
                    g.FillRectangle(_fxBrush, p.X, p.Y, 1.4f, p.Size);
                    _fxBrush.Color = Color.FromArgb(70, 0xFF, 0xFF, 0xFF);
                    g.FillRectangle(_fxBrush, p.X + 1.6f, p.Y + 1.5f, 1f, p.Size * 0.7f);
                    break;
                }
                default:
                {
                    var tilt = MathF.Sin(now * 1.7f + p.Phase);
                    var s = p.Size;
                    _fxBrush.Color = Color.FromArgb(230, col);
                    g.FillRectangle(_fxBrush, p.X - s, p.Y - s * 0.55f + tilt, s * 2f, s * 1.1f);
                    _fxBrush.Color = Color.FromArgb(235, 0xFF, 0xD2, 0x7A);
                    g.FillRectangle(_fxBrush, p.X - s * 0.55f, p.Y - s * 0.35f + tilt, s * 0.9f, s * 0.55f);
                    _fxBrush.Color = Color.FromArgb(220, 0x6B, 0x3A, 0x18);
                    g.FillRectangle(_fxBrush, p.X + s * 0.9f, p.Y - 0.5f + tilt, s * 0.6f, 1.2f);
                    break;
                }
            }
        }
        g.Restore(saved);
    }

    private void DrawSparks(Graphics g)
    {
        var any = false;
        for (var i = 0; i < _sparks.Length; i++)
        {
            if (_sparks[i].Alive)
            {
                any = true;
                break;
            }
        }
        if (!any)
            return;
        var saved = g.Save();
        g.SmoothingMode = SmoothingMode.None;
        for (var i = 0; i < _sparks.Length; i++)
        {
            ref var s = ref _sparks[i];
            if (!s.Alive)
                continue;
            var alpha = Math.Clamp(s.Life / s.MaxLife, 0f, 1f);
            var col = s.Kind == 4
                ? SlimePalettes[Math.Clamp(_app.Settings.SlimeColor, 0, 3)][s.ColorIdx % 3]
                : SeasonFxColors(s.Kind)[s.ColorIdx];
            _fxBrush.Color = Color.FromArgb((int)(255 * alpha), col);
            var size = s.Size * (0.45f + 0.55f * alpha);
            g.FillRectangle(_fxBrush, s.X - size / 2f, s.Y - size / 2f, size, size);
        }
        g.Restore(saved);
    }

    private void DrawSeasonFlash(Graphics g, float w, float h)
    {
        var a = Math.Clamp(_seasonFlash, 0f, 1f);
        if (a <= 0.01f)
            return;
        var saved = g.Save();
        g.SmoothingMode = SmoothingMode.None;
        var col = SeasonAccent;
        _fxBrush.Color = Color.FromArgb((int)(150 * a), col);
        var th = 10f * a;
        g.FillRectangle(_fxBrush, 0, 0, w, th);
        g.FillRectangle(_fxBrush, 0, h - th, w, th);
        g.FillRectangle(_fxBrush, 0, 0, th, h);
        g.FillRectangle(_fxBrush, w - th, 0, th, h);
        g.Restore(saved);
    }

    // ---------- seasonal window edges ----------
    private void DrawSeasonalEdge(Graphics g, float w, float h)
    {
        var bmp = EnsureEdgeBitmap(w, h);
        if (bmp is null)
            return;
        var state = g.Save();
        g.ResetTransform();
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImageUnscaled(bmp, 0, 0);
        g.Restore(state);
    }

    private Bitmap? EnsureEdgeBitmap(float w, float h)
    {
        var pw = Math.Max(1, (int)Math.Ceiling(w * _dpi));
        var ph = Math.Max(1, (int)Math.Ceiling(h * _dpi));
        var key = $"{_season}|{pw}x{ph}|{_dpi:0.###}";
        if (_edgeBmp is not null && _edgeKey == key && _edgeBmp.Width == pw && _edgeBmp.Height == ph)
            return _edgeBmp;
        if (_edgeBmp is null || _edgeBmp.Width != pw || _edgeBmp.Height != ph)
        {
            _edgeBmp?.Dispose();
            _edgeBmp = new Bitmap(pw, ph, PixelFormat.Format32bppPArgb);
        }
        using (var eg = Graphics.FromImage(_edgeBmp))
        {
            eg.Clear(Color.Transparent);
            eg.ScaleTransform(_dpi, _dpi);
            eg.SmoothingMode = SmoothingMode.None;
            eg.PixelOffsetMode = PixelOffsetMode.Half;
            var rnd = new Random(0xE0 + (int)_season * 131);
            switch (_season)
            {
                case Season.Winter: DrawWinterEdge(eg, w, h, rnd); break;
                case Season.Spring: DrawSpringEdge(eg, w, h, rnd); break;
                case Season.Summer: DrawSummerEdge(eg, w, h, rnd); break;
                default: DrawAutumnEdge(eg, w, h, rnd); break;
            }
        }
        _edgeKey = key;
        return _edgeBmp;
    }

    private static void DrawFlower(Graphics g, SolidBrush petal, SolidBrush center, float x, float y, float s)
    {
        g.FillRectangle(petal, x + s, y, s, s * 3f);
        g.FillRectangle(petal, x, y + s, s * 3f, s);
        g.FillRectangle(petal, x + s * 0.4f, y + s * 0.4f, s * 2.2f, s * 2.2f);
        g.FillRectangle(center, x + s, y + s, s, s);
    }

    private static void DrawLeaf(Graphics g, SolidBrush leaf, SolidBrush shade, float x, float y, float s, bool flip)
    {
        var dir = flip ? -1f : 1f;
        g.FillRectangle(leaf, x, y, s * 2f, s);
        g.FillRectangle(leaf, x + (flip ? 0 : s * 0.5f), y - s * 0.5f, s, s * 2f);
        g.FillRectangle(shade, x + (flip ? 0 : s * 1.2f), y + s * 0.4f, s * 0.8f, s * 0.6f);
        g.FillRectangle(shade, x + (flip ? s * 1.6f : -s * 0.6f), y + s * 0.3f, s * 0.7f, s * 0.4f);
        g.FillRectangle(shade, x + dir * 0.2f, y + s * 0.8f, s * 1.4f, s * 0.4f);
    }

    private static void DrawWinterEdge(Graphics g, float w, float h, Random rnd)
    {
        var wI = (int)Math.Ceiling(w);
        var hI = (int)Math.Ceiling(h);
        using var snow = new SolidBrush(Color.FromArgb(225, 0xF2, 0xFA, 0xFF));
        using var bank = new SolidBrush(Color.FromArgb(165, 0xBF, 0xE4, 0xFF));
        using var frost = new SolidBrush(Color.FromArgb(105, 0xE8, 0xF6, 0xFF));
        for (var x = 0; x < wI; x += 4)
        {
            var bankH = 6f + 2.4f * MathF.Sin(x / 41f) + 1.4f * MathF.Sin(x / 17f + 1.3f);
            bankH = Math.Clamp(bankH, 2.5f, 10f);
            g.FillRectangle(bank, x, hI - bankH, 4, bankH);
            g.FillRectangle(snow, x, hI - bankH, 4, Math.Min(2.5f, bankH));
        }
        for (var x = 0; x < wI; x += 3)
            g.FillRectangle(frost, x, 0, 3, 1.5f + rnd.Next(0, 3));
        for (var x = rnd.Next(6, 20); x < wI; x += rnd.Next(18, 46))
        {
            var len = rnd.Next(4, 15);
            var iw = rnd.Next(1, 3) * 2;
            g.FillRectangle(bank, x, 0, iw, len);
            g.FillRectangle(snow, x, 0, iw, Math.Max(2, len / 2));
        }
        for (var y = 0; y < hI; y += 4)
        {
            var lw = 2 + rnd.Next(0, 3);
            g.FillRectangle(frost, 0, y, lw, 4);
            g.FillRectangle(frost, wI - lw, y, lw, 4);
        }
        for (var i = 0; i < 18; i++)
        {
            var fx = rnd.Next(4, Math.Max(5, wI - 4));
            var fy = rnd.Next(4, Math.Max(5, hI - 4));
            g.FillRectangle(snow, fx, fy, 2, 2);
        }
    }

    private static void DrawSpringEdge(Graphics g, float w, float h, Random rnd)
    {
        var wI = (int)Math.Ceiling(w);
        var hI = (int)Math.Ceiling(h);
        using var grass = new SolidBrush(Color.FromArgb(205, 0x4F, 0xB8, 0x62));
        using var vine = new SolidBrush(Color.FromArgb(190, 0x3A, 0x96, 0x50));
        using var leaf = new SolidBrush(Color.FromArgb(215, 0x7A, 0xD8, 0x7E));
        using var pink = new SolidBrush(Color.FromArgb(235, 0xFF, 0xA8, 0xD0));
        using var cream = new SolidBrush(Color.FromArgb(235, 0xFF, 0xF2, 0xB8));
        using var white = new SolidBrush(Color.FromArgb(235, 0xFF, 0xFF, 0xFF));
        using var center = new SolidBrush(Color.FromArgb(240, 0xFF, 0xD2, 0x5A));
        for (var x = 0; x < wI; x += 3)
        {
            var th = 2f + rnd.Next(0, 5);
            g.FillRectangle(grass, x, hI - th, 3, th);
            if (rnd.Next(0, 5) == 0)
                g.FillRectangle(leaf, x + 1, hI - th - 2, 2, 2);
        }
        // vines climbing both side edges
        for (var side = 0; side < 2; side++)
        {
            var baseX = side == 0 ? 3f : w - 6f;
            var y = h - 12f;
            var step = 0;
            while (y > h * 0.42f)
            {
                var wob = MathF.Sin(step * 0.6f) * 3f;
                g.FillRectangle(vine, baseX + wob, y, 3, 8);
                if (step % 2 == 0)
                {
                    var flip = step % 4 == 0;
                    DrawLeaf(g, leaf, grass, baseX + wob + (flip ? -5f : 4f), y + 2f, 2.6f, flip);
                }
                if (step % 5 == 3)
                    DrawFlower(g, step % 10 == 3 ? pink : white, center, baseX + wob - 3f, y - 3f, 2.2f);
                y -= 8f;
                step++;
            }
        }
        // bottom blossom scatter
        for (var x = rnd.Next(14, 42); x < wI - 14; x += rnd.Next(34, 78))
        {
            var by = hI - 6f - rnd.Next(0, 5);
            DrawFlower(g, rnd.Next(0, 2) == 0 ? pink : white, center, x, by - 6f, 2.4f);
            g.FillRectangle(grass, x + 3f, by, 2, 8);
        }
        // top corner blossoms
        for (var i = 0; i < 5; i++)
        {
            var left = i % 2 == 0;
            var fx = left ? 8f + i * 14f + rnd.Next(0, 8) : w - 10f - i * 14f - rnd.Next(0, 8);
            var fy = 3f + rnd.Next(0, 6);
            g.FillRectangle(vine, fx, 0, 2, fy + 6f);
            DrawFlower(g, i % 2 == 0 ? cream : pink, center, fx - 2f, fy + 4f, 2f);
        }
    }

    private static void DrawSummerEdge(Graphics g, float w, float h, Random rnd)
    {
        var wI = (int)Math.Ceiling(w);
        var hI = (int)Math.Ceiling(h);
        using var rim = new SolidBrush(Color.FromArgb(85, 0xFF, 0xD8, 0x7A));
        using var gold = new SolidBrush(Color.FromArgb(170, 0xFF, 0xE4, 0x9A));
        using var wave = new SolidBrush(Color.FromArgb(190, 0x4F, 0xC8, 0xE8));
        using var deep = new SolidBrush(Color.FromArgb(175, 0x2F, 0x9E, 0xC8));
        using var foam = new SolidBrush(Color.FromArgb(225, 0xF2, 0xFD, 0xFF));
        using var drop = new SolidBrush(Color.FromArgb(190, 0x8F, 0xE0, 0xFF));
        for (var x = 0; x < wI; x += 3)
            g.FillRectangle(rim, x, 0, 3, 2f + rnd.Next(0, 2));
        for (var x = rnd.Next(10, 40); x < wI - 10; x += rnd.Next(40, 86))
            g.FillRectangle(gold, x, 2, 4, 2);
        for (var x = 0; x < wI; x += 4)
        {
            var wh = 5f + 2.6f * MathF.Sin(x / 29f) + 1.5f * MathF.Sin(x / 11f + 2f);
            wh = Math.Clamp(wh, 2.5f, 10f);
            g.FillRectangle(deep, x, hI - wh, 4, wh);
            g.FillRectangle(wave, x, hI - wh, 4, Math.Min(3f, wh));
            g.FillRectangle(foam, x, hI - wh, 4, 1.2f);
        }
        for (var side = 0; side < 2; side++)
        {
            for (var y = rnd.Next(20, 50); y < hI - 30; y += rnd.Next(48, 110))
            {
                var dx = side == 0 ? 2f : w - 6f;
                g.FillRectangle(drop, dx, y, 3, 5);
                g.FillRectangle(foam, dx + 0.6f, y + 0.8f, 1.2f, 1.6f);
            }
        }
    }

    private static void DrawAutumnEdge(Graphics g, float w, float h, Random rnd)
    {
        var wI = (int)Math.Ceiling(w);
        var hI = (int)Math.Ceiling(h);
        using var rim = new SolidBrush(Color.FromArgb(70, 0xFF, 0xA9, 0x4D));
        using var amber = new SolidBrush(Color.FromArgb(220, 0xFF, 0xB3, 0x47));
        using var rust = new SolidBrush(Color.FromArgb(205, 0xCB, 0x4A, 0x2B));
        using var brown = new SolidBrush(Color.FromArgb(205, 0x9B, 0x5B, 0x2A));
        using var pale = new SolidBrush(Color.FromArgb(215, 0xFF, 0xD2, 0x7A));
        for (var x = 0; x < wI; x += 3)
            g.FillRectangle(rim, x, 0, 3, 2);
        for (var x = 0; x < wI; x += 4)
        {
            var bh = 5f + 2.6f * MathF.Sin(x / 33f) + 1.5f * MathF.Sin(x / 15f + 0.7f);
            bh = Math.Clamp(bh, 2.5f, 10f);
            var brush = ((x / 4) % 3) switch { 0 => amber, 1 => rust, _ => brown };
            g.FillRectangle(brush, x, hI - bh, 4, bh);
            g.FillRectangle(pale, x, hI - bh, 4, 1.2f);
        }
        for (var i = 0; i < 26; i++)
        {
            var left = i % 2 == 0;
            var fx = left ? 3f + rnd.Next(0, 14) : w - 12f - rnd.Next(0, 14);
            var fy = rnd.Next(12, Math.Max(14, hI - 18));
            var brush = i % 3 == 0 ? amber : i % 3 == 1 ? rust : pale;
            DrawLeaf(g, brush, brown, fx, fy, 2.6f, left);
        }
        for (var i = 0; i < 6; i++)
        {
            var left = i % 2 == 0;
            var fx = left ? 6f + i * 13f : w - 12f - i * 13f;
            var fy = 3f + rnd.Next(0, 6);
            DrawLeaf(g, i % 2 == 0 ? amber : rust, brown, fx, fy + 4f, 2.4f, !left);
        }
    }

    // ---------- slime pet ----------
    private static RectangleF SlimeBoxRect(float w, float h)
    {
        var left = SidebarW + SlimeBoxMargin;
        var top = MathF.Max(TopH + 4f, h - StatusH - SlimeBoxMargin - SlimeBoxH);
        return new RectangleF(left, top, SlimeBoxW, SlimeBoxH);
    }

    private static void SlimeHomeAt(float w, float h, out float hx, out float hy)
    {
        var box = SlimeBoxRect(w, h);
        hx = box.Left + box.Width * 0.5f;
        hy = box.Top + SlimeHomeOffY;
    }

    private void EnsureSlimePos(float w, float h)
    {
        if (w <= 10f || h <= 10f)
            return;
        if (_slimePosInit && MathF.Abs(_slimeW - w) < 0.5f && MathF.Abs(_slimeH - h) < 0.5f)
            return;
        _slimeW = w;
        _slimeH = h;
        var first = !_slimePosInit;
        _slimePosInit = true;
        SlimeHomeAt(w, h, out var homeX, out var homeY);
        if (first || (_slimeAtHome && _slimeAlive && !_slimeThrown && !_petDragging && !_slimeFallPending))
        {
            _slimeX = homeX;
            _slimeY = homeY;
            _slimeNX = _slimeX / w;
            _slimeNY = _slimeY / h;
            _slimeAtHome = true;
        }
        else if (_slimeAlive)
        {
            _slimeX = Math.Clamp(_slimeX, SidebarW + 34f, Math.Max(SidebarW + 35f, w - 34f));
            _slimeY = Math.Clamp(_slimeY, TopH + 42f, Math.Max(TopH + 43f, h - StatusH - 26f));
            _slimeNX = Math.Clamp(_slimeX / w, 0f, 1f);
            _slimeNY = Math.Clamp(_slimeY / h, 0f, 1f);
        }
    }

    private void PlaceSlimeHome()
    {
        if (_logicalW <= 10f || _logicalH <= 10f)
            return;
        SlimeHomeAt(_logicalW, _logicalH, out var homeX, out var homeY);
        _slimeX = homeX;
        _slimeY = homeY;
        _slimeNX = Math.Clamp(_slimeX / _logicalW, 0f, 1f);
        _slimeNY = Math.Clamp(_slimeY / _logicalH, 0f, 1f);
        _slimeAtHome = true;
    }

    private void DrawSlimeBox(Graphics g, float w, float h)
    {
        var box = SlimeBoxRect(w, h);
        var x = MathF.Round(box.X);
        var y = MathF.Round(box.Y);
        var bw = MathF.Round(box.Width);
        var bh = MathF.Round(box.Height);
        // Pixel-art tray: drop shadow, steel rim, dark floor with a lit top lip and corner rivets.
        _fxBrush.Color = Color.FromArgb(52, 0, 0, 0);
        g.FillRectangle(_fxBrush, x + 4f, y + 5f, bw, bh);
        _fxBrush.Color = Color.FromArgb(235, 82, 98, 124);
        g.FillRectangle(_fxBrush, x, y, bw, bh);
        _fxBrush.Color = Color.FromArgb(235, 28, 34, 46);
        g.FillRectangle(_fxBrush, x + 4f, y + 4f, bw - 8f, bh - 8f);
        _fxBrush.Color = Color.FromArgb(235, 20, 25, 35);
        g.FillRectangle(_fxBrush, x + 4f, y + 8f, bw - 8f, bh - 12f);
        _fxBrush.Color = Color.FromArgb(235, 116, 138, 170);
        g.FillRectangle(_fxBrush, x + 4f, y + 4f, bw - 8f, 3f);
        _fxBrush.Color = Color.FromArgb(235, 56, 68, 90);
        g.FillRectangle(_fxBrush, x + 4f, y + bh - 12f, bw - 8f, 4f);
        _fxBrush.Color = Color.FromArgb(235, 150, 170, 200);
        g.FillRectangle(_fxBrush, x + 6f, y + 9f, 3f, 3f);
        g.FillRectangle(_fxBrush, x + bw - 9f, y + 9f, 3f, 3f);
        g.FillRectangle(_fxBrush, x + 6f, y + bh - 11f, 3f, 3f);
        g.FillRectangle(_fxBrush, x + bw - 9f, y + bh - 11f, 3f, 3f);
    }

    private void DrawSlime(Graphics g, float w, float h, float now)
    {
        EnsureSlimePos(w, h);
        DrawSlimeBox(g, w, h);
        if (_extrasInteractive)
            _extraHits.Add(new HitTarget("fx:pet", new RectangleF(_slimeX - 44f, _slimeY - 60f, 88f, 98f), () => { }, false));
        var colorIdx = Math.Clamp(_app.Settings.SlimeColor, 0, 3);
        var pal = SlimePalettes[colorIdx];
        var saved = g.Save();
        g.SmoothingMode = SmoothingMode.None;
        // Trail droplets and impact debris sit behind the body and stay alive across the splat.
        DrawSlimeDrops(g, pal);
        if (!_slimeAlive)
        {
            if (_slimeSplatActive)
                DrawSlimeSplat(g, pal, now);
            else
                DrawSlimePuddle(g, pal, now);
            g.Restore(saved);
            return;
        }
        var cell = SlimeCell + _slimeGrowth * 0.6f;
        var wobble = _petDragging ? MathF.Round(MathF.Sin(now * 42f) * _petShake * 0.7f) : 0f;
        var left = MathF.Round(_slimeX - 8f * cell) + wobble;
        var top = MathF.Round(_slimeY - 4.5f * cell);
        var shades = _season is Season.Spring or Season.Summer;
        // pixel shadow
        _fxBrush.Color = Color.FromArgb(70, 0, 0, 0);
        g.FillRectangle(_fxBrush, left + 2f * cell, top + 8.7f * cell, 13f * cell, 2.4f);
        // Jelly warp while shaken/dragged; stretched along the throw in flight.
        // Idle: soft squash-stretch breathing plus the springy settle after a drop or respawn.
        var warp = _slimeThrown ? 0.55f : _petWarp;
        var pulse = MathF.Sin(_petWarpPhase);
        var idle = _petDragging || _slimeThrown ? 0f : 1f;
        var breath = MathF.Sin(now * 2.15f) * idle;
        var sx = 1f + warp * 0.26f * pulse + breath * 0.020f + _slimeSettle * 0.11f;
        var sy = 1f - warp * 0.18f * pulse - breath * 0.036f - _slimeSettle * 0.19f;
        var angle = _slimeThrown
            ? Math.Clamp(_slimeVelX / 28f, -38f, 38f)
            : warp * 0.075f * MathF.Sin(_petWarpPhase * 0.6f);
        if (MathF.Abs(sx - 1f) > 0.0005f || MathF.Abs(sy - 1f) > 0.0005f || MathF.Abs(angle) > 0.05f)
        {
            var px = _slimeX;
            var py = _slimeY + 10f;
            g.TranslateTransform(px, py);
            g.RotateTransform(angle);
            g.ScaleTransform(sx, sy);
            g.TranslateTransform(-px, -py);
        }
        var blink = !_petDragging && !_slimeThrown && !shades && (now % 3.4f) < 0.14f;
        for (var row = 0; row < SlimeBodyRows.Length; row++)
        {
            var line = SlimeBodyRows[row];
            for (var col = 0; col < line.Length; col++)
            {
                var ch = line[col];
                if (ch == '.')
                    continue;
                if (ch == 'E')
                {
                    if (shades)
                        ch = 'M';
                    else if (blink)
                        continue;
                }
                var color = ch switch
                {
                    'L' => pal[2],
                    'B' => pal[0],
                    'M' => pal[4],
                    'D' => pal[5],
                    'F' => pal[6],
                    'W' => pal[7],
                    _ => pal[3],
                };
                _fxBrush.Color = color;
                g.FillRectangle(_fxBrush, left + col * cell, top + (row + SlimeRowOffset) * cell, cell + 0.03f, cell + 0.03f);
            }
        }
        if (!shades)
        {
            if (blink)
            {
                _fxBrush.Color = pal[3];
                g.FillRectangle(_fxBrush, left + 3.15f * cell, top + 3.45f * cell, 0.7f * cell, 0.28f * cell);
                g.FillRectangle(_fxBrush, left + 8.15f * cell, top + 3.45f * cell, 0.7f * cell, 0.28f * cell);
            }
            else
            {
                var glint = _petDragging || _slimeThrown ? 0.46f : 0.36f;
                _fxBrush.Color = pal[7];
                g.FillRectangle(_fxBrush, left + 3.18f * cell, top + 3.14f * cell, glint * cell, glint * cell);
                g.FillRectangle(_fxBrush, left + 8.18f * cell, top + 3.14f * cell, glint * cell, glint * cell);
            }
        }
        DrawSlimeGear(g, left, top, cell, pal);
        // Drop the warp/stretch transform before streaks so they stay axis-aligned.
        g.Restore(saved);
        g.SmoothingMode = SmoothingMode.None;
        if (_slimeThrown)
        {
            // Motion streaks behind the flying slime; pixel droplets are drawn separately.
            var spd = MathF.Sqrt(_slimeVelX * _slimeVelX + _slimeVelY * _slimeVelY);
            if (spd > 1f)
            {
                _fxBrush.Color = Color.FromArgb(120, pal[2]);
                var ux = _slimeVelX / spd;
                var uy = _slimeVelY / spd;
                for (var i = 0; i < 3; i++)
                {
                    var dist = 34f + i * 13f;
                    var sx2 = _slimeX - ux * dist + (i - 1) * 7f;
                    var sy2 = _slimeY - uy * dist + (i - 1) * 5f;
                    g.FillRectangle(_fxBrush, sx2 - 2f, sy2 - 2f, 5f + i, 5f + i);
                }
            }
        }
    }

    private void DrawSlimeSplat(Graphics g, Color[] pal, float now)
    {
        var fade = Math.Clamp((SlimeSplatSeconds - _slimeDeadT) / 0.9f, 0f, 1f);
        if (fade <= 0.001f)
            return;
        var alpha = (int)(Math.Clamp(fade, 0f, 1f) * 255f);
        var t = _slimeDeadT;
        // Tint mapping: body, mid, light, shine, deep.
        Span<int> tintMap = [0, 4, 2, 7, 5];
        var left = 0f;
        var right = _logicalW;
        var top = 0f;
        var bottom = _logicalH;

        // The wet core splats out from the impact point with a brief springy pop, then settles.
        // A shake burst pops much larger and wider than a wall splat, reaching out around the pet.
        var burst = _splatBurst;
        var core = burst
            ? (1f - MathF.Exp(-t * 26f)) * (1f + 0.24f * MathF.Exp(-t * 8f) * MathF.Sin(t * 30f))
            : (1f - MathF.Exp(-t * 22f)) * (1f + 0.14f * MathF.Exp(-t * 9f) * MathF.Sin(t * 26f));
        var coreX = MathF.Round(_splatX);
        var coreY = MathF.Round(_splatY);
        var vertical = _splatSide <= 1;
        var pulse = 0.6f + 0.4f * MathF.Sin(now * 3.1f);
        // Outer ring first so inner bands stay visible as stepped pixel layers.
        for (var ring = 4; ring >= 0; ring--)
        {
            var rx = (ring * (burst ? 12f : 7f) + (burst ? 8f : 5f)) * core;
            var ry = (ring * (burst ? 9f : 5f) + (burst ? 6f : 4f)) * core;
            var bw = vertical ? rx : ry;
            var bh = vertical ? ry : rx;
            var bx = Math.Clamp(coreX - bw, left, MathF.Max(left, right - bw * 2f));
            var by = Math.Clamp(coreY - bh, top, MathF.Max(top, bottom - bh * 2f));
            _fxBrush.Color = Color.FromArgb((int)(alpha * (0.88f - ring * 0.09f * pulse)),
                ring % 2 == 0 ? pal[0] : pal[4]);
            g.FillRectangle(_fxBrush, MathF.Round(bx), MathF.Round(by), MathF.Round(bw * 2f), MathF.Round(bh * 2f));
        }
        // Dark underside of the core blob.
        _fxBrush.Color = Color.FromArgb((int)(alpha * 0.55f), pal[5]);
        var coreFit = MathF.Min(1f, core);
        var underW = (burst ? 38f : 20f) * coreFit;
        var underH = (vertical ? 5f : 4f) * coreFit * (burst ? 1.5f : 1f);
        if (underW >= 2f && underH >= 1f)
        {
            g.FillRectangle(_fxBrush, MathF.Round(Math.Clamp(coreX - underW * 0.5f, left, MathF.Max(left, right - underW))),
                MathF.Round(Math.Clamp(coreY + 6f, top, MathF.Max(top, bottom - underH))), MathF.Round(underW), MathF.Round(underH));
        }

        for (var i = 0; i < _splatCount; i++)
        {
            ref readonly var d = ref _splatDrops[i];
            var u = Math.Clamp((t - d.Delay) / d.FlyTime, 0f, 1f);
            if (u <= 0f)
                continue;
            var e = 1f - (1f - u) * (1f - u) * (1f - u);
            var px = _splatX + (d.X - _splatX) * e;
            var py = _splatY + (d.Y - _splatY) * e;
            var c = pal[tintMap[d.Tint % tintMap.Length]];
            _fxBrush.Color = Color.FromArgb(alpha, c);
            var dx = MathF.Round(px);
            var dy = MathF.Round(py);
            var size = MathF.Round(d.Size);
            if (size < 1f)
                continue;
            g.FillRectangle(_fxBrush, dx, dy, size, size);
            if (d.Tail > 1f)
            {
                // Drips run down the wall after the drop has landed.
                var landed = Math.Clamp((t - d.Delay - d.FlyTime) / 0.32f, 0f, 1f);
                var tail = MathF.Round(d.Tail * landed);
                if (tail <= 1f)
                    continue;
                var tw = MathF.Max(2f, MathF.Round(size * 0.42f));
                var txx = dx + MathF.Round((size - tw) * 0.5f);
                var maxTail = bottom - (dy + size);
                if (maxTail < 1f)
                    continue;
                tail = MathF.Min(tail, maxTail);
                // Thin drip with a bead at the end.
                g.FillRectangle(_fxBrush, txx, dy + size, tw, tail);
                g.FillRectangle(_fxBrush, txx - 1f, dy + size + tail - 1f, tw + 2f, tw + 1f);
            }
        }
        // Tiny wet glints on the nearest drops.
        _fxBrush.Color = Color.FromArgb((int)(alpha * 0.85f), pal[7]);
        for (var i = 0; i < _splatCount; i += 9)
        {
            ref readonly var d = ref _splatDrops[i];
            if (d.Size < 3f)
                continue;
            var u = Math.Clamp((t - d.Delay) / d.FlyTime, 0f, 1f);
            if (u <= 0f)
                continue;
            var e = 1f - (1f - u) * (1f - u) * (1f - u);
            var gx = _splatX + (d.X - _splatX) * e + 1f;
            var gy = _splatY + (d.Y - _splatY) * e + 1f;
            g.FillRectangle(_fxBrush, MathF.Round(gx), MathF.Round(gy), 2f, 2f);
        }
    }

    private void DrawSlimeGear(Graphics g, float left, float top, float cell, Color[] pal)
    {
        if (_season is Season.Spring or Season.Summer)
        {
            // Warm seasons: pixel sunglasses over the eyes.
            var frame = pal[3];
            var lens = Color.FromArgb(0x0B, 0x16, 0x2E);
            var shine = _season == Season.Summer ? Color.FromArgb(0xFF, 0xE8, 0xA0) : Color.FromArgb(0xFF, 0xC8, 0xE4);
            var gy = top + 2.92f * cell;
            var gh = cell * 1.12f;
            _fxBrush.Color = frame;
            g.FillRectangle(_fxBrush, left + 1.0f * cell, gy + 0.3f * cell, 1.15f * cell, 0.28f * cell);
            g.FillRectangle(_fxBrush, left + 9.85f * cell, gy + 0.3f * cell, 1.15f * cell, 0.28f * cell);
            g.FillRectangle(_fxBrush, left + 2.0f * cell, gy, 2.75f * cell, gh);
            g.FillRectangle(_fxBrush, left + 7.25f * cell, gy, 2.75f * cell, gh);
            g.FillRectangle(_fxBrush, left + 4.75f * cell, gy + 0.26f * cell, 2.5f * cell, 0.3f * cell);
            _fxBrush.Color = lens;
            g.FillRectangle(_fxBrush, left + 2.25f * cell, gy + 0.24f * cell, 2.25f * cell, gh - 0.48f * cell);
            g.FillRectangle(_fxBrush, left + 7.5f * cell, gy + 0.24f * cell, 2.25f * cell, gh - 0.48f * cell);
            _fxBrush.Color = shine;
            g.FillRectangle(_fxBrush, left + 2.4f * cell, gy + 0.32f * cell, 0.85f * cell, 0.24f * cell);
            g.FillRectangle(_fxBrush, left + 7.65f * cell, gy + 0.32f * cell, 0.85f * cell, 0.24f * cell);
            _fxBrush.Color = pal[8];
            g.FillRectangle(_fxBrush, left + 4.05f * cell, gy + 0.3f * cell, 0.25f * cell, 0.25f * cell);
            g.FillRectangle(_fxBrush, left + 9.3f * cell, gy + 0.3f * cell, 0.25f * cell, 0.25f * cell);
        }
        if (_season is Season.Winter or Season.Autumn)
        {
            // Cold seasons: scarf (red/cream in winter, amber/gold in autumn).
            var winter = _season == Season.Winter;
            var main = winter ? Color.FromArgb(0xE6, 0x39, 0x4A) : Color.FromArgb(0xE0, 0x8A, 0x2E);
            var dark = winter ? Color.FromArgb(0xB4, 0x20, 0x35) : Color.FromArgb(0xA8, 0x5B, 0x18);
            var stripe = winter ? Color.FromArgb(0xFF, 0xF3, 0xDE) : Color.FromArgb(0xFF, 0xE0, 0xA0);
            var sy = top + 4.45f * cell;
            var sh = cell * 0.95f;
            _fxBrush.Color = main;
            g.FillRectangle(_fxBrush, left + 0.85f * cell, sy, 10.3f * cell, sh);
            _fxBrush.Color = stripe;
            for (var i = 0; i < 3; i++)
                g.FillRectangle(_fxBrush, left + (2.35f + i * 2.6f) * cell, sy, 0.55f * cell, sh);
            _fxBrush.Color = dark;
            g.FillRectangle(_fxBrush, left + 0.85f * cell, sy + sh - 0.2f * cell, 10.3f * cell, 0.2f * cell);
            // hanging tail on the right with fringe
            var tailX = left + 9.75f * cell;
            var tailY = sy + 0.55f * cell;
            _fxBrush.Color = main;
            g.FillRectangle(_fxBrush, tailX, tailY, 1.6f * cell, 2.1f * cell);
            _fxBrush.Color = stripe;
            g.FillRectangle(_fxBrush, tailX, tailY + 0.55f * cell, 1.6f * cell, 0.3f * cell);
            g.FillRectangle(_fxBrush, tailX, tailY + 1.35f * cell, 1.6f * cell, 0.3f * cell);
            _fxBrush.Color = dark;
            g.FillRectangle(_fxBrush, tailX + 1.3f * cell, tailY, 0.3f * cell, 2.1f * cell);
            _fxBrush.Color = main;
            g.FillRectangle(_fxBrush, tailX + 0.1f * cell, tailY + 2.1f * cell, 0.32f * cell, 0.42f * cell);
            g.FillRectangle(_fxBrush, tailX + 0.64f * cell, tailY + 2.1f * cell, 0.32f * cell, 0.42f * cell);
            g.FillRectangle(_fxBrush, tailX + 1.18f * cell, tailY + 2.1f * cell, 0.32f * cell, 0.42f * cell);
        }
        if (_season == Season.Winter)
        {
            // Winter: stepped Christmas hat with white brim and pompom.
            var red = Color.FromArgb(0xE6, 0x39, 0x4A);
            var redDark = Color.FromArgb(0xB4, 0x20, 0x35);
            var white = Color.FromArgb(0xF6, 0xFA, 0xFF);
            var whiteShade = Color.FromArgb(0xC4, 0xD6, 0xEC);
            var brimY = top + 0.55f * cell;
            var brimX = left + 2.2f * cell;
            var brimW = 7.6f * cell;
            var brimH = 0.85f * cell;
            _fxBrush.Color = red;
            g.FillRectangle(_fxBrush, left + 3.1f * cell, brimY - 1.25f * cell, 5.7f * cell, 1.35f * cell);
            g.FillRectangle(_fxBrush, left + 4.1f * cell, brimY - 2.4f * cell, 4.3f * cell, 1.25f * cell);
            g.FillRectangle(_fxBrush, left + 5.3f * cell, brimY - 3.35f * cell, 2.8f * cell, 1.05f * cell);
            g.FillRectangle(_fxBrush, left + 6.6f * cell, brimY - 4.1f * cell, 1.5f * cell, 0.9f * cell);
            _fxBrush.Color = redDark;
            g.FillRectangle(_fxBrush, left + 8.05f * cell, brimY - 1.25f * cell, 0.75f * cell, 1.35f * cell);
            g.FillRectangle(_fxBrush, left + 7.65f * cell, brimY - 2.4f * cell, 0.75f * cell, 1.25f * cell);
            g.FillRectangle(_fxBrush, left + 7.5f * cell, brimY - 3.35f * cell, 0.6f * cell, 1.05f * cell);
            _fxBrush.Color = white;
            g.FillRectangle(_fxBrush, brimX, brimY, brimW, brimH);
            g.FillRectangle(_fxBrush, left + 7.5f * cell, brimY - 4.85f * cell, 1.5f * cell, 1.5f * cell);
            _fxBrush.Color = whiteShade;
            g.FillRectangle(_fxBrush, brimX, brimY + brimH - 0.22f * cell, brimW, 0.22f * cell);
            g.FillRectangle(_fxBrush, left + 8.45f * cell, brimY - 4.25f * cell, 0.55f * cell, 0.9f * cell);
        }
    }

    private void DrawSlimePuddle(Graphics g, Color[] pal, float now)
    {
        var cell = SlimeCell;
        var collapse = Math.Clamp(_slimeDeadT / 0.45f, 0f, 1f);
        var blocks = (int)MathF.Round(14f - 6f * collapse);
        var wob = MathF.Round(MathF.Sin(now * 5f) * 1.2f);
        var left = MathF.Round(_slimeX - blocks * cell / 2f);
        var baseY = MathF.Round(_slimeY + 12f);
        _fxBrush.Color = Color.FromArgb(60, 0, 0, 0);
        g.FillRectangle(_fxBrush, left - 3f, baseY + 7f, blocks * cell + 6f, 3.5f);
        _fxBrush.Color = pal[6];
        g.FillRectangle(_fxBrush, left - 2f, baseY, blocks * cell + 4f, 2f * cell);
        _fxBrush.Color = pal[4];
        g.FillRectangle(_fxBrush, left + 2f, baseY - cell, blocks * cell - 4f + wob, 2f * cell);
        _fxBrush.Color = pal[2];
        g.FillRectangle(_fxBrush, left + 3f * cell, baseY - cell, 3f * cell, cell);
        _fxBrush.Color = pal[7];
        g.FillRectangle(_fxBrush, left + 3.35f * cell, baseY - cell, cell, cell * 0.45f);
        if (_slimeDeadT > 3.2f)
        {
            var grow = Math.Clamp((_slimeDeadT - 3.2f) / 0.8f, 0f, 1f);
            var gw = 2f + 8f * grow;
            var gh = 5f * grow * cell;
            _fxBrush.Color = pal[4];
            g.FillRectangle(_fxBrush, _slimeX - gw * cell / 2f, baseY - cell - gh, gw * cell, gh + cell);
            _fxBrush.Color = pal[2];
            g.FillRectangle(_fxBrush, _slimeX - gw * cell / 2f + cell, baseY - cell - gh, 2f * cell, MathF.Max(1f, 2f * grow));
            _fxBrush.Color = pal[0];
            g.FillRectangle(_fxBrush, _slimeX - gw * cell / 2f + 3f * cell, baseY - cell - gh, MathF.Max(1f, (gw - 4f) * cell), MathF.Max(1f, 1.5f * grow));
        }
    }

    private void AdvanceSlime(float dt, float now)
    {
        if (_slimeGrowth > 0f)
            _slimeGrowth = Math.Max(0f, _slimeGrowth - dt * 0.04f);
        if (!_slimeAlive)
        {
            _slimeDeadT += dt;
            var hold = _slimeSplatActive ? SlimeSplatSeconds : SlimeRespawnSeconds;
            if (_slimeDeadT >= hold)
                RespawnSlime();
            return;
        }
        if (_slimeThrown)
        {
            AdvanceThrownSlime(dt);
            return;
        }
        // A plain click arms a short drop timer so a second click can still pop it in place.
        if (_slimeFallPending && now >= _slimeFallAt)
            BeginSlimeFall();
        if (_petShake > 0f && now - _petShakeAt > 1.4f)
            _petShake = Math.Max(0f, _petShake - dt * 1.6f);
        // Drop/respawn squash-stretch returns to rest on a damped spring; step clamped so a stalled frame stays stable.
        if (_slimeSettle != 0f || _slimeSettleVel != 0f)
        {
            var sdt = Math.Min(dt, 1f / 30f);
            _slimeSettleVel += (-SlimeSettleK * _slimeSettle - SlimeSettleDamp * _slimeSettleVel) * sdt;
            _slimeSettle += _slimeSettleVel * sdt;
            if (MathF.Abs(_slimeSettle) < 0.0015f && MathF.Abs(_slimeSettleVel) < 0.02f)
            {
                _slimeSettle = 0f;
                _slimeSettleVel = 0f;
            }
        }
        // Jelly warp: ramps with pointer speed while held, settles when still.
        var speed = MathF.Sqrt(_petVelX * _petVelX + _petVelY * _petVelY);
        var warpTarget = _petDragging ? Math.Clamp(speed / 1100f, 0.28f, 1f) : 0f;
        _petWarp += (warpTarget - _petWarp) * Math.Min(1f, dt * 12f);
        if (_petWarp < 0.002f)
            _petWarp = 0f;
        _petWarpPhase += dt * (5.5f + 17f * _petWarp);
        if (_petDragging && now - _petLastDragAt > 0.12f)
        {
            var decay = MathF.Max(0f, 1f - dt * 16f);
            _petVelX *= decay;
            _petVelY *= decay;
        }
        if (_slimeEatDirty && _slimeEatSaveAt > 0f && now >= _slimeEatSaveAt)
        {
            _slimeEatDirty = false;
            _slimeEatSaveAt = 0f;
            _app.SaveSettings();
        }
    }

    private void RespawnSlime()
    {
        FxLog("respawn");
        _slimeAlive = true;
        _slimeThrown = false;
        _slimeSplatActive = false;
        _splatBurst = false;
        _slimeDeadT = 0f;
        _slimeGrowth = 0.35f;
        _petShake = 0f;
        _petLastClickAt = -10f;
        _slimeFallPending = false;
        _petWarp = 0f;
        _petWarpPhase = 0f;
        _splatCount = 0;
        _slimeTrailAccum = 0f;
        _slimeSettle = 0.85f;       // lands squashed and springs back up
        _slimeSettleVel = 0f;
        PlaceSlimeHome();
        SpawnSparks(_slimeX, _slimeY, 0, 10, 24f, 74f, 0.28f, 0.5f);
        SpawnSparks(_slimeX, _slimeY, SeasonParticleKind, 8, 24f, 74f, 0.28f, 0.5f);
    }

    private void AdvanceThrownSlime(float dt)
    {
        if (_logicalW <= 10f || _logicalH <= 10f)
            return;
        var w = _logicalW;
        var h = _logicalH;
        // Walls are the real client edge (0..w, 0..h) so a hard throw reaches the outer frame and corners.
        const float wallL = 0f;
        var wallR = w;
        const float wallT = 0f;
        var wallB = h;
        const float rx = 26f;
        const float ry = 20f;
        var prevX = _slimeX;
        var prevY = _slimeY;
        _slimeVelY += SlimeGravity * dt;
        var nx = _slimeX + _slimeVelX * dt;
        var ny = _slimeY + _slimeVelY * dt;
        _petWarp = 0.55f;
        _petWarpPhase += dt * 11f;
        var hitL = nx - rx <= wallL;
        var hitR = nx + rx >= wallR;
        var hitT = ny - ry <= wallT;
        var hitB = ny + ry >= wallB;
        if (hitL || hitR || hitT || hitB)
        {
            var hx = Math.Clamp(nx, wallL, wallR);
            var hy = Math.Clamp(ny, wallT, wallB);
            int side;
            if (hitL)
            {
                hx = wallL;
                side = 0;
            }
            else if (hitR)
            {
                hx = wallR;
                side = 1;
            }
            else if (hitT)
            {
                hy = wallT;
                side = 2;
            }
            else
            {
                hy = wallB;
                side = 3;
            }
            // Corner hit: pin the splat to both edges.
            if (hitT)
                hy = wallT;
            if (hitB)
                hy = wallB;
            HitSlimeWall(side, hx, hy);
            return;
        }
        _slimeX = nx;
        _slimeY = ny;
        _slimeNX = Math.Clamp(nx / w, 0f, 1f);
        _slimeNY = Math.Clamp(ny / h, 0f, 1f);
        EmitSlimeTrail(prevX, prevY, nx, ny);
    }

    private void EmitSlimeTrail(float prevX, float prevY, float nx, float ny)
    {
        var mx = nx - prevX;
        var my = ny - prevY;
        var moved = MathF.Sqrt(mx * mx + my * my);
        if (moved <= 0.001f)
            return;
        var spd = MathF.Sqrt(_slimeVelX * _slimeVelX + _slimeVelY * _slimeVelY);
        if (spd < 1f)
            return;
        var ux = _slimeVelX / spd;
        var uy = _slimeVelY / spd;
        var rnd = _fxRandom;
        _slimeTrailAccum += moved;
        var guard = 0;
        while (_slimeTrailAccum >= SlimeTrailStep && guard < 4)
        {
            _slimeTrailAccum -= SlimeTrailStep;
            guard++;
            var back = 8f + (float)rnd.NextDouble() * 20f;
            var side = ((float)rnd.NextDouble() - 0.5f) * 28f;
            // Droplets peel off the back of the slime, keep a little forward drift, then fall.
            var carry = 0.08f + (float)rnd.NextDouble() * 0.22f;
            var kick = ((float)rnd.NextDouble() - 0.5f) * 90f;
            SpawnSlimeDrop(
                nx - ux * back - uy * side + ((float)rnd.NextDouble() - 0.5f) * 10f,
                ny - uy * back + ux * side + ((float)rnd.NextDouble() - 0.5f) * 10f,
                _slimeVelX * carry - uy * kick,
                _slimeVelY * carry + ux * kick - 24f,
                2f + (float)rnd.NextDouble() * 4.5f,
                0.3f + (float)rnd.NextDouble() * 0.36f,
                (byte)rnd.Next(0, 5));
        }
        if (_slimeTrailAccum > SlimeTrailStep * 6f)
            _slimeTrailAccum = 0f;
    }

    private void HitSlimeWall(int side, float x, float y)
    {
        _splatX = x;
        _splatY = y;
        _splatSide = side;
        FxLog("wall:" + side);
        SpawnSlimeSplat(side, x, y);
        SpawnSlimeDebris(x, y, side);
        // The burst sparks come from the contact point; the pet respawns at its pre-grab home.
        _slimeX = Math.Clamp(x, 0f, MathF.Max(0f, _logicalW));
        _slimeY = Math.Clamp(y, 0f, MathF.Max(0f, _logicalH));
        ExplodeSlimeCore(splat: true);
    }

    private void SpawnSlimeDebris(float x, float y, int side)
    {
        var rnd = _fxRandom;
        // Push pixel debris back into the window, away from the wall that was hit.
        var nx = side == 0 ? 1f : side == 1 ? -1f : 0f;
        var ny = side == 2 ? 1f : side == 3 ? -1f : 0f;
        for (var i = 0; i < 18; i++)
        {
            var spread = ((float)rnd.NextDouble() - 0.5f) * 2f;
            var speed = 110f + (float)rnd.NextDouble() * 230f;
            SpawnSlimeDrop(
                x + nx * 4f + ((float)rnd.NextDouble() - 0.5f) * 12f,
                y + ny * 4f + ((float)rnd.NextDouble() - 0.5f) * 12f,
                nx * speed + (ny != 0f ? spread * speed : 0f),
                ny * speed + (nx != 0f ? spread * speed : 0f) - 30f,
                2.4f + (float)rnd.NextDouble() * 5f,
                0.34f + (float)rnd.NextDouble() * 0.42f,
                (byte)rnd.Next(0, 5));
        }
    }

    private void SpawnSlimeDrop(float x, float y, float vx, float vy, float size, float life, byte tint)
    {
        var slot = _slimeDropCursor;
        for (var tries = 0; tries < MaxSlimeDrops; tries++)
        {
            var idx = (_slimeDropCursor + tries) % MaxSlimeDrops;
            if (!_slimeDrops[idx].Alive)
            {
                slot = idx;
                break;
            }
        }
        _slimeDropCursor = (slot + 1) % MaxSlimeDrops;
        ref var d = ref _slimeDrops[slot];
        d.X = x;
        d.Y = y;
        d.Vx = vx;
        d.Vy = vy;
        d.Size = size;
        d.Life = life;
        d.MaxLife = life;
        d.Tint = tint;
        d.Alive = true;
    }

    private void AdvanceSlimeDrops(float dt)
    {
        var w = _logicalW;
        var h = _logicalH;
        for (var i = 0; i < _slimeDrops.Length; i++)
        {
            ref var d = ref _slimeDrops[i];
            if (!d.Alive)
                continue;
            d.Life -= dt;
            if (d.Life <= 0f)
            {
                d.Alive = false;
                continue;
            }
            d.X += d.Vx * dt;
            d.Y += d.Vy * dt;
            d.Vy += 900f * dt;
            if (d.Y > h + 10f || d.X < -10f || d.X > w + 10f)
                d.Alive = false;
        }
    }

    private void DrawSlimeDrops(Graphics g, Color[] pal)
    {
        // Same tint mapping as the splat: body, mid, light, shine, deep.
        Span<int> tintMap = [0, 4, 2, 7, 5];
        for (var i = 0; i < _slimeDrops.Length; i++)
        {
            ref readonly var d = ref _slimeDrops[i];
            if (!d.Alive)
                continue;
            var t = Math.Clamp(d.Life / d.MaxLife, 0f, 1f);
            var col = pal[tintMap[d.Tint % tintMap.Length]];
            _fxBrush.Color = Color.FromArgb((int)(230f * MathF.Min(1f, t * 2.2f)), col);
            var size = MathF.Max(1f, MathF.Round(d.Size * (0.45f + 0.55f * t)));
            g.FillRectangle(_fxBrush, MathF.Round(d.X - size * 0.5f), MathF.Round(d.Y - size * 0.5f), size, size);
        }
    }

    private void SpawnSlimeSplat(int side, float x, float y)
    {
        var rnd = _fxRandom;
        var vertical = side <= 1;
        var spreadX = vertical ? 98f : 190f;
        var spreadY = vertical ? 172f : 84f;
        // Full client window: splats at the edges and corners are not clipped back to the content area.
        var left = 0f;
        var right = _logicalW;
        var top = 0f;
        var bottom = _logicalH;
        var count = 0;
        for (var i = 0; i < MaxSplatDrops; i++)
        {
            var u = (float)rnd.NextDouble();
            // Dense near the impact, thinning out toward the edges of the splat.
            var r = i < 34 ? u * 0.55f : 0.35f + u * 0.65f;
            var ang = (float)(rnd.NextDouble() * Math.Tau);
            var px = x + MathF.Cos(ang) * r * spreadX;
            var py = y + MathF.Sin(ang) * r * spreadY;
            // Gravity pulls the splat slightly down, like liquid clinging to a wall.
            py += (float)(rnd.NextDouble() * 26f);
            px = Math.Clamp(px, left, MathF.Max(left, right - 4f));
            py = Math.Clamp(py, top, MathF.Max(top, bottom - 4f));
            var size = i < 18
                ? 7f + (float)rnd.NextDouble() * 11f
                : 2.4f + (float)rnd.NextDouble() * 6.2f;
            var tail = i % 4 == 0 ? 10f + (float)rnd.NextDouble() * 36f : 0f;
            if (r > 0.8f)
                tail *= 0.35f;
            // Staggered burst: outer drops launch a touch later and fly for longer.
            var delay = i < 34 ? (float)rnd.NextDouble() * 0.05f : (float)rnd.NextDouble() * 0.17f;
            var fly = 0.18f + (float)rnd.NextDouble() * 0.26f;
            _splatDrops[count++] = new SplatDrop
            {
                X = MathF.Round(px),
                Y = MathF.Round(py),
                Size = size,
                Tail = tail,
                Delay = delay,
                FlyTime = fly,
                Tint = (byte)rnd.Next(0, 5),
                Drip = tail > 1f,
            };
        }
        _splatCount = count;
    }

    // Distance from (x, y) along a ray to the outer window edge; 0 when the ray cannot leave the window.
    private static float RayToWindowEdge(float x, float y, float dx, float dy, float right, float bottom)
    {
        var tx = dx > 0.0001f ? (right - x) / dx : dx < -0.0001f ? (0f - x) / dx : float.MaxValue;
        var ty = dy > 0.0001f ? (bottom - y) / dy : dy < -0.0001f ? (0f - y) / dy : float.MaxValue;
        var hit = MathF.Min(tx, ty);
        return hit > 1f && !float.IsInfinity(hit) ? hit : 0f;
    }

    // Shake burst decal: palette-tinted pixel drops thrown in every direction from the pet out to the window
    // edges, denser near the pet, most with downward drips so the whole area around it is slimed.
    private void SpawnSlimeBurstSplat(float x, float y)
    {
        var rnd = _fxRandom;
        var right = _logicalW;
        var bottom = _logicalH;
        if (right <= 10f || bottom <= 10f)
        {
            _splatCount = 0;
            return;
        }
        var count = 0;
        for (var i = 0; i < MaxSplatDrops; i++)
        {
            // Even angular spread so every direction around the pet gets hit, with a little jitter.
            var ang = i / (float)MaxSplatDrops * MathF.Tau + ((float)rnd.NextDouble() - 0.5f) * 0.34f;
            var dx = MathF.Cos(ang);
            var dy = MathF.Sin(ang);
            var edge = RayToWindowEdge(x, y, dx, dy, right, bottom);
            // Half the drops hug the pet, half splatter out toward the window edges.
            var reach = i % 2 == 0
                ? 0.06f + (float)rnd.NextDouble() * 0.34f
                : MathF.Pow((float)rnd.NextDouble(), 0.62f);
            var dist = edge * Math.Clamp(reach, 0f, 1f);
            var px = Math.Clamp(x + dx * dist, 0f, MathF.Max(0f, right - 4f));
            var py = Math.Clamp(y + dy * dist, 0f, MathF.Max(0f, bottom - 4f));
            var size = reach < 0.32f
                ? 6f + (float)rnd.NextDouble() * 12f
                : 2.2f + (float)rnd.NextDouble() * 5.6f;
            var tail = i % 3 != 0 ? 8f + (float)rnd.NextDouble() * 46f : 0f;
            var delay = (float)rnd.NextDouble() * 0.12f;
            var fly = 0.16f + (float)rnd.NextDouble() * 0.28f;
            _splatDrops[count++] = new SplatDrop
            {
                X = MathF.Round(px),
                Y = MathF.Round(py),
                Size = size,
                Tail = tail,
                Delay = delay,
                FlyTime = fly,
                Tint = (byte)rnd.Next(0, 5),
                Drip = tail > 1f,
            };
        }
        _splatCount = count;
    }

    // Shake burst spray: fill every droplet slot with pixel slime flying outward in all directions under gravity.
    private void SpawnSlimeBurstDrops(float x, float y)
    {
        var rnd = _fxRandom;
        for (var i = 0; i < MaxSlimeDrops; i++)
        {
            var ang = i / (float)MaxSlimeDrops * MathF.Tau + ((float)rnd.NextDouble() - 0.5f) * 0.3f;
            var speed = 180f + (float)rnd.NextDouble() * 720f;
            var life = 0.42f + (float)rnd.NextDouble() * 0.55f;
            SpawnSlimeDrop(
                x + MathF.Cos(ang) * (4f + (float)rnd.NextDouble() * 10f),
                y + MathF.Sin(ang) * (3f + (float)rnd.NextDouble() * 8f),
                MathF.Cos(ang) * speed,
                MathF.Sin(ang) * speed - 70f,
                2f + (float)rnd.NextDouble() * 5.5f,
                life,
                (byte)rnd.Next(0, 5));
        }
    }

    private void SpawnSlimeBurst(float x, float y)
    {
        var colorIdx = Math.Clamp(_app.Settings.SlimeColor, 0, 3);
        var pal = SlimePalettes[colorIdx];
        var rnd = _fxRandom;
        for (var i = 0; i < 48; i++)
        {
            var slot = -1;
            for (var tries = 0; tries < _sparks.Length; tries++)
            {
                var idx = (_sparkCursor + tries) % _sparks.Length;
                if (!_sparks[idx].Alive)
                {
                    slot = idx;
                    _sparkCursor = (idx + 1) % _sparks.Length;
                    break;
                }
            }
            if (slot < 0)
            {
                slot = _sparkCursor;
                _sparkCursor = (_sparkCursor + 1) % _sparks.Length;
            }
            var angle = i / 48f * MathF.Tau + (float)(rnd.NextDouble() * 0.12);
            var speed = 70f + (float)rnd.NextDouble() * 170f;
            var life = 0.5f + (float)rnd.NextDouble() * 0.5f;
            ref var s = ref _sparks[slot];
            s.X = x;
            s.Y = y;
            s.Vx = MathF.Cos(angle) * speed;
            s.Vy = MathF.Sin(angle) * speed - 26f;
            s.Life = life;
            s.MaxLife = life;
            s.Size = 2.4f + (float)rnd.NextDouble() * 2.6f;
            s.Kind = i % 2 == 0 ? (byte)4 : SeasonParticleKind;
            s.ColorIdx = i % 2 == 0 ? (byte)rnd.Next(0, 3) : (byte)rnd.Next(0, SeasonFxColors(SeasonParticleKind).Length);
            s.Alive = true;
        }
        // season burst: a wave of seasonal particles falls from the top edge
        for (var i = 0; i < 12; i++)
        {
            var px = (float)(rnd.NextDouble() * Math.Max(20f, _logicalW));
            var py = 2f + (float)rnd.NextDouble() * 6f;
            SpawnSparks(px, py, SeasonParticleKind, 1, 10f, 40f, 0.6f, 1.1f);
        }
    }

    private void ExplodeSlime(bool burst = false)
    {
        ExplodeSlimeCore(splat: false, burst: burst);
    }

    private void ExplodeSlimeCore(bool splat, bool burst = false)
    {
        if (!_slimeAlive)
            return;
        FxLog("explode");
        if (burst)
            FxLog("burst");
        _slimeAlive = false;
        _slimeThrown = false;
        _slimeDeadT = 0f;
        _slimeSplatActive = splat || burst;
        _splatBurst = burst;
        _petShake = 0f;
        _petLastClickAt = -10f;
        _slimeFallPending = false;
        _slimeGrowth = 0f;
        _petDragging = false;
        _petWarp = 0f;
        _petVelX = 0f;
        _petVelY = 0f;
        _slimeSettle = 0f;
        _slimeSettleVel = 0f;
        _slimeTrailAccum = 0f;
        if (Capture)
            Capture = false;
        // Every death (wall/floor impact, drop, burst, pop) regrows in the bottom-left tray.
        _slimeAtHome = false;
        if (!splat)
        {
            if (burst)
            {
                // Heavy shake: slime blasts outward from the pet and coats the whole area around it.
                _splatX = _slimeX;
                _splatY = _slimeY;
                _splatSide = 0;
                SpawnSlimeBurstSplat(_slimeX, _slimeY);
                SpawnSlimeBurstDrops(_slimeX, _slimeY);
            }
            else
            {
                _splatCount = 0;
            }
        }
        _app.Settings.SlimeExplosions = Math.Min(9999, _app.Settings.SlimeExplosions + 1);
        _app.SaveSettings();
        _seasonFlash = 1f;
        SpawnSlimeBurst(_slimeX, _slimeY);
        Invalidate();
    }

    // ---------- extras input ----------
    private bool TryBeginPetDrag(HitTarget? hit, PointF pt)
    {
        if (hit is null || hit.Id != "fx:pet")
            return false;
        if (!_app.Settings.SlimePet || !_extrasInteractive)
            return false;
        EnsureSlimePos(_logicalW > 10f ? _logicalW : ClientSize.Width / _dpi, _logicalH > 10f ? _logicalH : ClientSize.Height / _dpi);
        var now = (float)PaintClock.Elapsed.TotalSeconds;
        if (_slimeThrown)
        {
            // Second click of a fast double-click on a just-released slime pops it mid-air.
            if (_slimeAlive && now - _petLastClickAt < SlimeClickWindow)
                ExplodeSlime();
            return true;
        }
        if (!_slimeAlive)
            return true; // swallow clicks on the puddle
        _slimeFallPending = false;
        _slimeAtHome = false;
        _petDragging = true;
        Capture = true;
        _petGrabX = _slimeX - pt.X;
        _petGrabY = _slimeY - pt.Y;
        _petDragMoved = 0f;
        _petDownAt = now;
        _petVelX = 0f;
        _petVelY = 0f;
        _petRawVelX = 0f;
        _petRawVelY = 0f;
        _petLastDragAt = 0f;
        _petDragLastX = _slimeX;
        _petDragLastY = _slimeY;
        _petDragLastAt = now;
        _petWarp = 0.35f;
        _slimeSettle = 0f;
        _slimeSettleVel = 0f;
        if (_petDownAt - _petShakeAt > 1.4f)
            _petShake = 0f;
        _petShakeDir = 0;
        _petShakeAccum = 0f;
        _hot = "fx:pet";
        Invalidate();
        return true;
    }

    private void DragPet(PointF pt)
    {
        var w = _logicalW;
        var h = _logicalH;
        if (w <= 10f || h <= 10f)
            return;
        var nx = Math.Clamp(pt.X + _petGrabX, SidebarW + 34f, w - 34f);
        var ny = Math.Clamp(pt.Y + _petGrabY, TopH + 42f, h - StatusH - 26f);
        var now = (float)PaintClock.Elapsed.TotalSeconds;
        var dx = nx - _slimeX;
        var dy = ny - _slimeY;
        _petDragMoved += MathF.Abs(dx) + MathF.Abs(dy);
        // Pointer velocity drives both the throw and the warp intensity.
        var sampleDt = now - _petDragLastAt;
        if (sampleDt > 0.0005f && sampleDt < 0.2f)
        {
            var ivx = (nx - _petDragLastX) / sampleDt;
            var ivy = (ny - _petDragLastY) / sampleDt;
            _petRawVelX = ivx;
            _petRawVelY = ivy;
            var k = Math.Clamp(sampleDt * 32f, 0.25f, 1f);
            _petVelX += (ivx - _petVelX) * k;
            _petVelY += (ivy - _petVelY) * k;
            _petLastDragAt = now;
        }
        else if (sampleDt >= 0.2f)
        {
            _petVelX = 0f;
            _petVelY = 0f;
            _petRawVelX = 0f;
            _petRawVelY = 0f;
        }
        _petDragLastX = nx;
        _petDragLastY = ny;
        _petDragLastAt = now;
        _slimeX = nx;
        _slimeY = ny;
        _slimeNX = nx / w;
        _slimeNY = ny / h;
        if (MathF.Abs(dx) > 0.2f)
        {
            var dir = dx > 0f ? 1 : -1;
            if (_petShakeDir == 0)
            {
                _petShakeDir = dir;
                _petShakeAccum = MathF.Abs(dx);
            }
            else if (dir == _petShakeDir)
            {
                _petShakeAccum += MathF.Abs(dx);
            }
            else
            {
                if (_petShakeAccum >= SlimeShakeMinSweep)
                {
                    _petShake = Math.Min(SlimeShakeLimit, _petShake + 1f);
                    _petShakeAt = now;
                    _petWarp = Math.Max(_petWarp, 0.75f);
                    FxLog("shake:" + (int)MathF.Round(_petShake));
                    if (_petShake >= SlimeShakeLimit)
                    {
                        ExplodeSlime(burst: true);
                        return;
                    }
                }
                _petShakeDir = dir;
                _petShakeAccum = MathF.Abs(dx);
            }
        }
        Invalidate();
    }

    private void BeginSlimeFall()
    {
        _slimeFallPending = false;
        _slimeFallAt = 0f;
        _slimeThrown = true;
        _slimeVelX = 0f;
        _slimeVelY = 0f;
        _petWarp = 0.55f;
        _slimeTrailAccum = 0f;
        _slimeSettle = 0f;
        _slimeSettleVel = 0f;
        _petRawVelX = 0f;
        _petRawVelY = 0f;
        _petVelX = 0f;
        _petVelY = 0f;
        FxLog("drop");
        Invalidate();
    }

    private void EndPetDrag(bool allowThrow)
    {
        if (!_petDragging)
            return;
        _petDragging = false;
        if (Capture)
            Capture = false;
        var now = (float)PaintClock.Elapsed.TotalSeconds;
        // Capture loss / focus steal: immediate fall from the current spot, no launch logic.
        if (!allowThrow)
        {
            BeginSlimeFall();
            return;
        }
        // No-drag click: arm a short drop timer so a second click can still pop in place.
        if (_petDragMoved < 6f && now - _petDownAt < 0.4f)
        {
            if (now - _petLastClickAt < SlimeClickWindow)
            {
                _petShake = 0f;
                _slimeFallPending = false;
                _slimeFallAt = 0f;
                ExplodeSlime();
                return;
            }
            _petLastClickAt = now;
            _slimeFallPending = true;
            _slimeFallAt = now + SlimeClickFallDelay;
            _petWarp = 0f;
            _petVelX = 0f;
            _petVelY = 0f;
            _petRawVelX = 0f;
            _petRawVelY = 0f;
            _slimeSettle = 0f;
            _slimeSettleVel = 0f;
            Invalidate();
            return;
        }
        // Throw decision uses the raw pointer velocity from the last move right before mouse-up,
        // not the smoothed drag velocity, so a stale yank cannot fire after the hand has stopped.
        var sinceMove = now - _petLastDragAt;
        var relX = sinceMove <= SlimeThrowReleaseWindow ? _petRawVelX : 0f;
        var relY = sinceMove <= SlimeThrowReleaseWindow ? _petRawVelY : 0f;
        var speed = MathF.Sqrt(relX * relX + relY * relY);
        if (_petDragMoved >= SlimeThrowMinDrag && speed >= SlimeThrowSpeed)
        {
            // Raw release velocity sets the throw direction; a modest flick is lifted to the
            // minimum launch speed along that direction so it still crosses to a wall under gravity.
            var ux = relX / speed;
            var uy = relY / speed;
            var launch = Math.Clamp(speed * 1.2f, SlimeThrowMinLaunch, SlimeThrowMaxSpeed);
            _slimeFallPending = false;
            _slimeFallAt = 0f;
            _slimeThrown = true;
            _slimeVelX = Math.Clamp(ux * launch, -SlimeThrowMaxSpeed, SlimeThrowMaxSpeed);
            _slimeVelY = Math.Clamp(uy * launch, -SlimeThrowMaxSpeed, SlimeThrowMaxSpeed);
            _petWarp = 0.55f;
            _slimeTrailAccum = 0f;
            _slimeSettle = 0f;
            _slimeSettleVel = 0f;
            FxLog("throw");
            Invalidate();
            return;
        }
        // No soft placement: a real drag release without a flick drops straight down under gravity
        // and splats on the floor (or wall), then regrows in the tray.
        BeginSlimeFall();
    }

    // Called from Settings when the custom season picker changes; rebuilds particles/edges for the new palette.
    private void ApplySeasonMode(string mode)
    {
        var next = DetectSeason(mode);
        if (next == _season)
            return;
        _season = next;
        _particleKey = string.Empty;
        _edgeKey = string.Empty;
        _particleCount = 0;
        Array.Clear(_particles, 0, _particles.Length);
        _slimeSettle = 0f;
        _slimeSettleVel = 0f;
    }

    private void ExtrasSettingsChanged()
    {
        if (!_app.Settings.SlimePet)
        {
            var wasThrownOrDead = _slimeThrown || _slimeFallPending || !_slimeAlive;
            _petDragging = false;
            if (Capture)
                Capture = false;
            _petShake = 0f;
            _petShakeDir = 0;
            _petShakeAccum = 0f;
            _petLastClickAt = -10f;
            _slimeFallPending = false;
            _slimeFallAt = 0f;
            _petWarp = 0f;
            _petVelX = 0f;
            _petVelY = 0f;
            _slimeSettle = 0f;
            _slimeSettleVel = 0f;
            _slimeTrailAccum = 0f;
            Array.Clear(_slimeDrops, 0, _slimeDrops.Length);
            _slimeDropCursor = 0;
            _slimeThrown = false;
            _slimeSplatActive = false;
            _splatBurst = false;
            _splatCount = 0;
            if (wasThrownOrDead)
            {
                _slimeAlive = true;
                _slimeDeadT = 0f;
                PlaceSlimeHome();
            }
        }
        if (!_app.Settings.SeasonalFx)
        {
            _particleKey = string.Empty;
            _particleCount = 0;
            Array.Clear(_particles, 0, _particles.Length);
        }
        if (!_app.Settings.SeasonalFx && !_app.Settings.SlimePet)
        {
            Array.Clear(_sparks, 0, _sparks.Length);
            _seasonFlash = 0f;
        }
        _extraHits.Clear();
    }

    private void ExtrasOnResize()
    {
        _particleKey = string.Empty;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _edgeBmp?.Dispose();
            _edgeBmp = null;
            _fxBrush.Dispose();
        }
        base.Dispose(disposing);
    }
}
