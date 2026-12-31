using System.Drawing.Drawing2D;
using System.IO;

namespace Suspicion.Launcher;

// The rail's music key and the box it opens: local file, SoundCloud widget or Spotify embed/SDK, plus volume,
// start second, auto-start and Spotify account / Client ID rows.
internal sealed partial class ShellView
{
    private bool _musicOpen;
    private readonly List<HitTarget> _musicHits = [];
    private RectangleF _musicBoxRect;
    private RectangleF _musicSliderRect;
    private RectangleF _musicStartField;
    private RectangleF _musicUrlField;
    private RectangleF _musicClientIdField;
    private TextBox? _musicStartBox;
    private TextBox? _musicUrlBox;
    private TextBox? _musicClientIdBox;
    private bool _musicDragging;
    private string? _musicUrlSeededSource;
    private bool _musicStartSeeded;
    private bool _musicClientIdSeeded;
    private bool _musicClientExpanded;

    public bool MusicBoxOpen => _musicOpen;

    public bool MusicTextEditing =>
        _musicStartBox?.Focused == true || _musicUrlBox?.Focused == true || _musicClientIdBox?.Focused == true;

    public void CancelMusicFieldEdit()
    {
        if (_musicClientIdBox?.Focused == true)
            _musicClientIdBox.Text = _app.Settings.SpotifyClientId ?? string.Empty;
        else if (_musicUrlBox?.Focused == true)
            _musicUrlBox.Text = _app.Music.ExternalUrl ?? string.Empty;
        else if (_musicStartBox?.Focused == true)
            _musicStartBox.Text = MusicPlayer.Clock(_app.Music.StartSecond);
        Focus();
        Refresh();
    }

    internal Color MusicAccent() => _app.Settings.SeasonalFx ? Brand.SeasonAccent(_season) : Brand.Cyan;

    internal string MusicAccentHex()
    {
        var c = MusicAccent();
        return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    }

    private void BuildMusicEditor()
    {
        _musicStartBox = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = Brand.Void,
            ForeColor = Brand.Text,
            MaxLength = 7,
            Visible = false,
            TextAlign = HorizontalAlignment.Left,
            Font = Typo.NewFont(11.5f),
        };
        _musicStartBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                CommitMusicStart();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                _musicStartBox.Text = MusicPlayer.Clock(_app.Music.StartSecond);
                Focus();
            }
        };
        _musicStartBox.LostFocus += (_, _) => CommitMusicStart();
        Controls.Add(_musicStartBox);

        _musicUrlBox = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = Brand.Void,
            ForeColor = Brand.Text,
            MaxLength = 512,
            Visible = false,
            TextAlign = HorizontalAlignment.Left,
            Font = Typo.NewFont(11.5f),
        };
        _musicUrlBox.PlaceholderText = "Paste a SoundCloud or Spotify link";
        _musicUrlBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                CommitMusicUrl();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                CancelMusicFieldEdit();
            }
        };
        _musicUrlBox.TextChanged += (_, _) => Invalidate();
        Controls.Add(_musicUrlBox);

        _musicClientIdBox = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = Brand.Void,
            ForeColor = Brand.Text,
            MaxLength = 64,
            Visible = false,
            TextAlign = HorizontalAlignment.Left,
            Font = Typo.NewFont(11.5f),
        };
        _musicClientIdBox.PlaceholderText = "Spotify Client ID";
        _musicClientIdBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                CommitMusicClientId();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                CancelMusicFieldEdit();
            }
        };
        Controls.Add(_musicClientIdBox);
    }

    private void CommitMusicClientId()
    {
        if (_musicClientIdBox is null)
            return;
        if (_app.Music.SaveSpotifyClientId(_musicClientIdBox.Text))
            _musicClientIdBox.Text = _app.Settings.SpotifyClientId ?? string.Empty;
        Refresh();
    }

    private void FocusMusicClientId()
    {
        FocusMusicField(_musicClientIdBox);
        _musicClientIdBox?.Select(_musicClientIdBox.TextLength, 0);
    }

    private void CommitMusicUrl()
    {
        if (_musicUrlBox is null)
            return;
        _app.Music.LoadExternal(_musicUrlBox.Text);
        if (!(_app.Music.StatusIsError && _app.Music.StatusText == MusicSources.RejectMessage))
            _musicUrlBox.Text = _app.Music.ExternalUrl ?? string.Empty;
        Refresh();
    }

    private void FocusMusicField(TextBox? box)
    {
        if (box is null)
            return;
        box.BringToFront();
        if (box.Focused)
            return;
        // A synthetic/background first click can land before the form is active; activate, then focus the field.
        _app.Activate();
        box.Focus();
    }

    private void CommitMusicStart()
    {
        if (_musicStartBox is null || !_musicStartBox.Visible)
            return;
        var music = _app.Music;
        var second = MusicPlayer.ParseClock(_musicStartBox.Text);
        if (second is null || !music.SetStart(second.Value))
        {
            _musicStartBox.Text = MusicPlayer.Clock(music.StartSecond);
            _app.Notify("Start time must be m:ss or seconds, before the end of the song.", 4);
            Refresh();
            return;
        }
        _musicStartBox.Text = MusicPlayer.Clock(music.StartSecond);
        _app.SaveSettings();
        Refresh();
    }

    private void SyncMusicBounds()
    {
        var music = _app.Music;
        if (_musicStartBox is not null)
            ShowMusicChild(_musicStartBox, _musicOpen && music.Source == MusicSourceKind.Local && music.HasSong && !music.Fixed && _musicStartField.Width > 10,
                _musicStartField, 8f, () => MusicPlayer.Clock(music.StartSecond), reseedUnfocused: true, ref _musicStartSeeded);
        if (_musicUrlBox is not null)
        {
            var showUrl = _musicOpen && music.Source != MusicSourceKind.Local && _musicUrlField.Width > 10;
            if (!showUrl)
            {
                _musicUrlSeededSource = null;
                _musicUrlBox.Visible = false;
            }
            else
            {
                var sourceKey = MusicSources.Key(music.Source);
                ShowMusicChild(_musicUrlBox, showUrl, _musicUrlField, 8f, () => music.ExternalUrl ?? string.Empty,
                    reseedUnfocused: false, ref _musicUrlSeededSource, sourceKey);
            }
        }
        if (_musicClientIdBox is not null)
        {
            var showClient = _musicOpen && music.Source == MusicSourceKind.Spotify && _musicClientIdField.Width > 10;
            if (!showClient)
            {
                _musicClientIdSeeded = false;
                _musicClientIdBox.Visible = false;
            }
            else
            {
                ShowMusicChild(_musicClientIdBox, showClient, _musicClientIdField, 8f,
                    () => _app.Settings.SpotifyClientId ?? string.Empty, reseedUnfocused: false, ref _musicClientIdSeeded);
            }
        }
    }

    private void ShowMusicChild(TextBox box, bool show, RectangleF field, float insetX, Func<string> refreshText, bool reseedUnfocused, ref bool seeded)
    {
        if (!show)
        {
            if (box.Visible)
                box.Visible = false;
            seeded = false;
            return;
        }
        if (field.Width <= 10f)
            return;
        var newlyShown = !box.Visible || !seeded;
        if (!box.Visible)
        {
            box.Visible = true;
            box.BringToFront();
        }
        if (newlyShown || reseedUnfocused && !box.Focused)
        {
            box.Text = refreshText();
            seeded = true;
        }
        PositionMusicChild(box, field, insetX);
    }

    private void ShowMusicChild(TextBox box, bool show, RectangleF field, float insetX, Func<string> refreshText, bool reseedUnfocused, ref string? seeded, string sourceKey)
    {
        if (!show)
        {
            if (box.Visible)
                box.Visible = false;
            seeded = null;
            return;
        }
        if (field.Width <= 10f)
            return;
        var newlyShown = !box.Visible;
        if (!box.Visible)
        {
            box.Visible = true;
            box.BringToFront();
        }
        // Seed on hidden->visible and on source change only (typed text survives the mouse-down repaint; §1.4).
        if (newlyShown || !string.Equals(seeded, sourceKey, StringComparison.Ordinal))
        {
            box.Text = refreshText();
            seeded = sourceKey;
        }
        PositionMusicChild(box, field, insetX);
    }

    private void PositionMusicChild(TextBox box, RectangleF field, float insetX)
    {
        var h = box.PreferredHeight;
        var bounds = new Rectangle(
            (int)Math.Round((field.X + insetX) * _dpi),
            (int)Math.Round((field.Y + (field.Height - h) / 2f) * _dpi),
            Math.Max(20, (int)Math.Round((field.Width - insetX * 2f) * _dpi)),
            h);
        if (box.Bounds != bounds)
            box.Bounds = bounds;
    }

    private void HideMusicEditors()
    {
        if (_musicStartBox is not null)
            _musicStartBox.Visible = false;
        if (_musicUrlBox is not null)
            _musicUrlBox.Visible = false;
        if (_musicClientIdBox is not null)
            _musicClientIdBox.Visible = false;
        _musicUrlSeededSource = null;
        _musicStartSeeded = false;
        _musicClientIdSeeded = false;
    }

    private void ToggleMusicBox()
    {
        _musicOpen = !_musicOpen;
        if (_musicOpen)
        {
            _app.Music.OnBoxOpened();
        }
        else
        {
            _musicClientExpanded = false;
            _musicHits.Clear();
            HideMusicEditors();
        }
        Refresh();
    }

    public void CloseMusicBox()
    {
        if (!_musicOpen)
            return;
        _musicOpen = false;
        _musicClientExpanded = false;
        _musicHits.Clear();
        HideMusicEditors();
        RebuildHits();
        Refresh();
    }

    private static RectangleF MusicToggleRect(float h)
    {
        var foot = new RectangleF(14, h - StatusH - 86, SidebarW - 28, 70);
        return new RectangleF(14, foot.Y - 44, SidebarW - 28, 36);
    }

    private void DrawMusicToggle(Graphics g, float h)
    {
        var music = _app.Music;
        var r = MusicToggleRect(h);
        var glow = Glow("music:key");
        var playing = music.IsPlaying;
        var hasSong = music.HasSong;
        if (_musicOpen || glow > 0.01f)
            Ui.FillRound(g, r, 10, Brand.Mix(Brand.Raised, Brand.Hover, Math.Max(glow * 0.8f, _musicOpen ? 0.35f : 0f)));
        if (_musicOpen)
            Ui.StrokeRound(g, r, 10, Brand.Alpha(Brand.Cyan, 0.32f), 1f);
        var tile = new RectangleF(r.X + 6, r.Y + 5, 26, 26);
        Ui.FillRound(g, tile, 8, Brand.Alpha(playing ? Brand.Cyan : Brand.Overlay, playing ? 0.16f : 0.55f));
        var iconColor = playing ? Brand.Cyan : Brand.Mix(Brand.Text3, Brand.Text, glow);
        Brand.DrawGlyph(g, "music", new RectangleF(tile.X + 5, tile.Y + 5, 16, 16), iconColor, 1.6f);
        if (playing)
        {
            // three quiet bars while the song plays
            var t = (float)PaintClock.Elapsed.TotalSeconds;
            for (var i = 0; i < 3; i++)
            {
                var level = 0.35f + 0.65f * Math.Abs(MathF.Sin(t * (3.2f + i * 0.9f) + i * 1.1f));
                var bh = 4f + 11f * level;
                Ui.FillRound(g, new RectangleF(r.Right - 28 + i * 6, r.Y + 25 - bh, 3.5f, bh), 1.5f, Brand.Cyan);
            }
        }
        else if (hasSong)
        {
            Ui.FillRound(g, new RectangleF(r.Right - 17, r.Y + 15, 6, 6), 3f, Brand.Alpha(Brand.Text3, 0.9f));
        }
        var bold = hasSong;
        var label = bold ? music.SongName ?? "Your music" : "Your music";
        var labelW = r.Width - 40 - (playing || hasSong ? 28 : 10);
        Typo.Draw(g, Fit(g, label, 11.5f, labelW, bold ? FontStyle.Bold : FontStyle.Regular),
            r.X + 38, r.Y + 9, Typo.Font(11.5f, bold ? FontStyle.Bold : FontStyle.Regular),
            playing ? Brand.Text : Brand.Text2, StringAlignment.Near, labelW);
        Hit("music:key", r, ToggleMusicBox);
    }

    private string MusicTrackSubtitle(LauncherMusic music)
    {
        if (music.HasSong)
            return music.SourceSubtitle;
        return music.Source == MusicSourceKind.Local
            ? "Pick an audio file to play while the launcher is open."
            : "Paste a SoundCloud or Spotify link to play.";
    }

    private void DrawMusicChip(Graphics g, RectangleF r, string label, string id, bool active, Color accent, Action onClick)
    {
        var glow = Glow(id);
        Ui.FillRound(g, r, 8, active
            ? Brand.Alpha(accent, 0.20f + 0.10f * glow)
            : Brand.Mix(Brand.Alpha(Brand.Overlay, 0.55f), Brand.Alpha(accent, 0.18f), Math.Min(1f, glow * 0.6f)));
        Ui.StrokeRound(g, r, 8, active ? Brand.Alpha(accent, 0.62f) : Brand.Mix(Brand.LineSoft, Brand.Alpha(accent, 0.45f), glow), active ? 1.2f : 1f);
        var style = active ? FontStyle.Bold : FontStyle.Regular;
        var fs = 10.5f;
        while (fs > 8.5f && Typo.Width(g, label, fs, style) > r.Width - 8)
            fs -= 0.5f;
        var font = Typo.Font(fs, style);
        Typo.Draw(g, label, r.X + 4, r.Y + (r.Height - font.GetHeight(g)) / 2f - 0.5f, font,
            active ? Brand.Text : Brand.Mix(Brand.Text2, Brand.Text, glow), StringAlignment.Center, r.Width - 8);
        Hit(id, r, onClick);
    }

    private void DrawMusicBox(Graphics g, float w, float h)
    {
        _musicSliderRect = RectangleF.Empty;
        _musicStartField = RectangleF.Empty;
        _musicUrlField = RectangleF.Empty;
        _musicClientIdField = RectangleF.Empty;
        if (!_musicOpen)
            return;
        var music = _app.Music;
        var source = music.Source;
        var online = source != MusicSourceKind.Local;
        var spotify = source == MusicSourceKind.Spotify;
        var accent = MusicAccent();
        var hasSong = music.HasTrack;
        var fixedSong = music.Fixed;
        var playing = music.IsPlaying;
        var loading = music.Loading;
        var canPlay = hasSong && !music.GameOpen;
        const float pw = 316f;
        const float px = 14f;
        var toggle = MusicToggleRect(h);
        var hasVolume = hasSong;
        var hasStart = !online && hasSong && !fixedSong;
        var hasAuto = hasSong;
        var hasActions = !fixedSong && (!online || hasSong);
        var hasStatus = !string.IsNullOrEmpty(music.StatusText);
        var hasSpotify = spotify;
        var spotifyState = music.SpotifyAccountState;
        var spotifySource = music.SpotifyClientSource;
        var showSpotifyCustom = spotify && SpotifyShowCustomField(spotifyState, spotifySource);
        var spotifyCardH = showSpotifyCustom ? 166f : 130f;
        var ph = 14f + 22f + 34f
               + (online ? 38f : 0f)
               + (hasSpotify ? spotifyCardH + 8f : 0f)
               + (hasStatus ? 24f : 0f)
               + 74f + 56f + 50f
               + (hasVolume ? 34f : 0f)
               + (hasStart ? 34f : 0f)
               + (hasAuto ? 36f : 0f)
               + (hasActions ? 42f : 0f)
               + 18f + 44f + 30f + 12f;
        var panel = new RectangleF(px, Math.Max(8f, toggle.Y - 8f - ph), pw, ph);
        _musicBoxRect = panel;

        using (var shadow = new SolidBrush(Color.FromArgb(110, 0, 0, 0)))
            Ui.FillRound(g, new RectangleF(panel.X + 3, panel.Y + 5, panel.Width, panel.Height), 16, shadow.Color);
        Ui.FillRound(g, panel, 16, Brand.Base);
        var savedClip = g.Save();
        try
        {
            using (var clip = Ui.Round(panel, 16))
                g.SetClip(clip);
            Ui.GradientFill(g, new RectangleF(panel.X, panel.Y, panel.Width, 130),
                [Brand.Alpha(accent, 0.10f), Brand.Alpha(Brand.Lavender, 0.03f), Brand.Alpha(accent, 0f)],
                [0f, 0.55f, 1f], 90f);
        }
        finally
        {
            g.Restore(savedClip);
        }
        Ui.StrokeRound(g, panel, 16, Brand.Alpha(accent, 0.28f), 1f);

        var savedSink = _sink;
        _sink = _musicHits;
        _hitOffset = PointF.Empty;
        // Swallow every pixel of the panel so blank padding never falls through to the sidebar or page beneath it.
        Hit("music:panel", panel, () => { }, hand: false);
        try
        {
            var x = panel.X + 18;
            var y = panel.Y + 14;

            // ---- header ----
            Brand.DrawGlyph(g, "music", new RectangleF(x, y + 1, 12, 12), accent, 1.7f);
            Typo.Tracked(g, "MUSIC", x + 18, y, 9.2f, Brand.Text3, 1.5f);
            var closeR = new RectangleF(panel.Right - 40, y - 6, 26, 26);
            var closeGlow = Glow("music:close");
            if (closeGlow > 0.01f)
                Ui.FillRound(g, closeR, 8, Brand.Alpha(Brand.Hover, closeGlow * 0.8f));
            Brand.DrawGlyph(g, "close", new RectangleF(closeR.X + 6, closeR.Y + 6, 14, 14), Brand.Mix(Brand.Text3, Brand.Text, closeGlow), 1.6f);
            Hit("music:close", closeR, CloseMusicBox);
            y += 22;

            // ---- source chips ----
            var chipDefs = new[] { (MusicSourceKind.Local, "Local"), (MusicSourceKind.SoundCloud, "SoundCloud"), (MusicSourceKind.Spotify, "Spotify") };
            for (var i = 0; i < chipDefs.Length; i++)
            {
                var kind = chipDefs[i].Item1;
                DrawMusicChip(g, new RectangleF(x + i * 95f, y, 89f, 26f), chipDefs[i].Item2, "music:src:" + MusicSources.Key(kind), source == kind, accent, () =>
                {
                    Focus();
                    if (_app.Music.Source != kind)
                        _musicClientExpanded = false;
                    _app.Music.SelectSource(kind);
                    Refresh();
                });
            }
            y += 34;

            // ---- URL row (online only) ----
            if (online)
            {
                var urlField = new RectangleF(x, y, 206, 30);
                _musicUrlField = urlField;
                var urlFocused = _musicUrlBox?.Focused == true;
                Ui.FillRound(g, urlField, 8, Brand.Void);
                Ui.StrokeRound(g, urlField, 8, urlFocused ? Brand.Alpha(accent, 0.66f) : Brand.Line, 1f);
                var urlText = _musicUrlBox?.Text ?? string.Empty;
                Hit("music:url", urlField, () =>
                {
                    FocusMusicField(_musicUrlBox);
                    _musicUrlBox?.Select(_musicUrlBox.TextLength, 0);
                    Refresh();
                });
                var hasUrlText = !string.IsNullOrWhiteSpace(urlText);
                Button(g, "music:url:load", new RectangleF(x + 214, y, 66, 30), "Load", "card", null, hasUrlText, CommitMusicUrl, 11.5f);
                y += 38;
            }

            // ---- Spotify account card: one-click Connect / Disconnect, optional own Client ID (§C2–§C5) ----
            if (hasSpotify)
            {
                DrawSpotifyAccountCard(g, new RectangleF(panel.X + 14f, y, 288f, spotifyCardH));
                y += spotifyCardH + 8f;
            }

            // ---- status row ----
            var statusText = music.StatusText;
            if (hasStatus && statusText is not null)
            {
                var statusR = new RectangleF(x, y, 280, 18);
                var statusColor = music.StatusIsError ? Brand.Amber : Brand.Text3;
                Hit("music:status", statusR, () => { }, hand: false);
                Typo.Draw(g, Fit(g, statusText, 9.6f, statusR.Width), statusR.X, statusR.Y + 2, Typo.Font(9.6f), statusColor, StringAlignment.Near, statusR.Width);
                y += 24;
            }

            // ---- track card: artwork, title, subtitle ----
            var card = new RectangleF(panel.X + 14, y, pw - 28, 64);
            Ui.FillRound(g, card, 12, Brand.Alpha(Brand.Void, 0.55f));
            Ui.StrokeRound(g, card, 12, Brand.Line, 1f);
            var art = new RectangleF(card.X + 10, card.Y + 10, 44, 44);
            if (hasSong)
            {
                Ui.FillRoundGradient(g, art, 11, accent, Brand.Lavender, 45f);
                Ui.StrokeRound(g, art, 11, Brand.Alpha(Color.White, 0.28f), 1f);
            }
            else
            {
                Ui.FillRound(g, art, 11, Brand.Alpha(Brand.Overlay, 0.9f));
                Ui.StrokeRound(g, art, 11, Brand.LineSoft, 1f);
            }
            Brand.DrawGlyph(g, "music", new RectangleF(art.X + 11, art.Y + 11, 22, 22), hasSong ? Brand.Ink : Brand.Text3, 1.7f);
            if (playing)
            {
                var pulse = 0.55f + 0.45f * (float)Math.Sin(PaintClock.Elapsed.TotalSeconds * 2.8);
                using var dot = new SolidBrush(Brand.Mix(Brand.Green, Color.White, pulse * 0.35f));
                g.FillEllipse(dot, art.Right - 8, art.Bottom - 8, 9, 9);
                using var ring = new Pen(Brand.Base, 1.6f);
                g.DrawEllipse(ring, art.Right - 8, art.Bottom - 8, 9, 9);
            }
            var tx = card.X + 64;
            var titleW = card.Right - tx - 10;
            var emptyTitle = online ? "No track linked" : "No song chosen";
            Typo.Draw(g, Fit(g, hasSong ? music.SongName ?? "Your music" : emptyTitle, 13f, titleW, FontStyle.Bold),
                tx, card.Y + 13, Typo.Font(13f, FontStyle.Bold), hasSong ? Brand.Text : Brand.Text2, StringAlignment.Near, titleW);
            Typo.Draw(g, Fit(g, MusicTrackSubtitle(music), 10f, titleW),
                tx, card.Y + 34, Typo.Font(10f), Brand.Text3, StringAlignment.Near, titleW);
            y += 64 + 10;

            // ---- waveform strip: state pill, duration / source, animated bars ----
            var wave = new RectangleF(panel.X + 14, y, pw - 28, 46);
            Ui.FillRound(g, wave, 10, Brand.Alpha(Brand.Void, 0.55f));
            Ui.StrokeRound(g, wave, 10, Brand.LineSoft, 1f);
            string stateText;
            Color stateColor;
            if (!hasSong) { stateText = "NO TRACK"; stateColor = Brand.Text3; }
            else if (loading) { stateText = "LOADING"; stateColor = Brand.Text2; }
            else if (playing) { stateText = "PLAYING"; stateColor = Brand.Green; }
            else if (music.GameOpen) { stateText = "HUSHED"; stateColor = Brand.Amber; }
            else if (music.StatusIsError) { stateText = "ERROR"; stateColor = Brand.Rose; }
            else { stateText = "PAUSED"; stateColor = Brand.Text3; }
            Ui.Pill(g, wave.X + 10, wave.Y + 7, stateText, stateColor, Brand.Alpha(stateColor, 0.12f), 8f, 7f, 16f, dot: hasSong);
            var sourceTag = source == MusicSourceKind.SoundCloud ? "SOUNDCLOUD" : source == MusicSourceKind.Spotify ? "SPOTIFY" : "LOCAL";
            var waveRight = music.DurationSeconds > 0
                ? Ui.FormatDuration(TimeSpan.FromSeconds(music.DurationSeconds))
                : hasSong ? sourceTag : string.Empty;
            if (waveRight.Length > 0)
                Typo.Tracked(g, waveRight, wave.X + 96, wave.Y + 9, 8f, Brand.Text3, 0.9f, FontStyle.Bold, StringAlignment.Far, wave.Width - 106f);
            DrawWaveform(g, new RectangleF(wave.X + 10, wave.Y + 23, wave.Width - 20, 17), playing, hasSong);
            if (canPlay)
                Hit("music:wave", wave, () =>
                {
                    if (_app.Music.GameOpen)
                        return;
                    _app.Music.Toggle();
                    Refresh();
                });
            y += 46 + 10;

            // ---- transport: prev (disabled: single track), play/pause, next (disabled) ----
            var ty = y;
            const float playSize = 42f;
            var cx = panel.X + pw / 2f;
            var playR = new RectangleF(cx - playSize / 2f, ty + 4, playSize, playSize);
            if (canPlay)
            {
                var pg = Glow("music:play");
                Ui.FillRound(g, new RectangleF(playR.X - 2, playR.Y + 1, playR.Width + 4, playR.Height + 4), (playSize + 4) / 2f, Brand.Alpha(accent, 0.16f + 0.14f * pg));
                Ui.FillRoundGradient(g, playR, playSize / 2f, Brand.Mix(Brand.SilverTop, Color.White, pg * 0.35f), Brand.Mix(Brand.SilverBot, Brand.Azure, pg * 0.35f), 90f);
                Brand.DrawGlyph(g, playing ? "pause" : "play", new RectangleF(playR.X + 11, playR.Y + 11, 20, 20), Brand.Ink, 1.8f);
                Hit("music:play", playR, () =>
                {
                    if (_app.Music.GameOpen)
                        return;
                    _app.Music.Toggle();
                    Refresh();
                });
            }
            else
            {
                Ui.FillRound(g, playR, playSize / 2f, Brand.Alpha(Brand.Overlay, 0.85f));
                Ui.StrokeRound(g, playR, playSize / 2f, Brand.LineSoft, 1f);
                Brand.DrawGlyph(g, playing ? "pause" : "play", new RectangleF(playR.X + 11, playR.Y + 11, 20, 20), Brand.Muted, 1.8f);
            }
            DrawTransportStep(g, new RectangleF(playR.X - 12 - 30, ty + 10, 30, 30), prev: true, enabled: false);
            DrawTransportStep(g, new RectangleF(playR.Right + 12, ty + 10, 30, 30), prev: false, enabled: false);
            Typo.Tracked(g, "TRACK", x, ty + 12, 8f, Brand.Text3, 1.1f);
            Typo.Draw(g, hasSong ? "1 / 1" : "0 / 0", x, ty + 25, Typo.Font(11f, FontStyle.Bold), hasSong ? Brand.Text2 : Brand.Text3);
            var dur = music.DurationSeconds > 0 ? Ui.FormatDuration(TimeSpan.FromSeconds(music.DurationSeconds)) : "--:--";
            Typo.Tracked(g, "LENGTH", panel.Right - 88, ty + 12, 8f, Brand.Text3, 1.1f, FontStyle.Bold, StringAlignment.Far, 70f);
            Typo.Draw(g, dur, panel.Right - 18, ty + 25, Typo.Font(11f, FontStyle.Bold), hasSong ? Brand.Text2 : Brand.Text3, StringAlignment.Far, 70f);
            y += 50;

            // ---- volume ----
            if (hasVolume)
            {
                var volFont = Typo.Font(11f);
                Typo.Draw(g, "Volume", x, y + 6, volFont, Brand.Text2);
                var minusR = new RectangleF(x + 52, y + 1, 24, 26);
                var track = new RectangleF(x + 82, y + 11, 108, 6);
                var plusR = new RectangleF(track.Right + 8, y + 1, 24, 26);
                StepButton(g, "music:voldown", minusR, "minus", () => ChangeMusicVolume(-5, save: true));
                StepButton(g, "music:volup", plusR, "plus", () => ChangeMusicVolume(5, save: true));
                _musicSliderRect = track;
                Ui.FillRound(g, track, 3, Brand.Void);
                Ui.StrokeRound(g, track, 3, Brand.LineSoft, 1f);
                var fill = Math.Clamp((float)music.Volume, 0f, 1f);
                if (fill > 0.005f)
                    Ui.FillRoundGradient(g, new RectangleF(track.X, track.Y, Math.Max(4f, track.Width * fill), track.Height), 3f, accent, Brand.Azure, 0f);
                var kx = track.X + track.Width * fill;
                using (var shadow = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
                    g.FillEllipse(shadow, kx - 7f, y + 6.5f, 15, 15);
                using (var knob = new SolidBrush(Brand.Text))
                    g.FillEllipse(knob, kx - 6f, y + 7f, 12, 12);
                Hit("music:volume", new RectangleF(track.X - 6, y + 1, track.Width + 12, 26), () => { });
                Typo.Draw(g, $"{music.VolumePercent}%", panel.Right - 18, y + 6, volFont, Brand.Text2, StringAlignment.Far, 46);
                y += 34;
            }

            // ---- start second (Local only, optional overlay TextBox) ----
            if (hasStart)
            {
                Typo.Draw(g, "Start at", x, y + 6, Typo.Font(11f), Brand.Text2);
                _musicStartField = new RectangleF(x + 62, y + 1, 72, 26);
                Ui.FillRound(g, _musicStartField, 8, Brand.Void);
                Ui.StrokeRound(g, _musicStartField, 8, Brand.Line, 1f);
                Typo.Draw(g, "m:ss or seconds", _musicStartField.Right + 8, y + 7, Typo.Font(10f), Brand.Text3);
                y += 34;
            }

            // ---- auto-start ----
            if (hasAuto)
            {
                ToggleRow(g, new RectangleF(x - 8, y, pw - 20, 36), "Auto-start", null, "music:auto", music.AutoStart,
                    () => { _app.Music.AutoStart = !_app.Music.AutoStart; _app.SaveSettings(); Refresh(); });
                y += 36;
            }

            // ---- actions ----
            if (hasActions)
            {
                if (online)
                {
                    Button(g, "music:remove", new RectangleF(x, y + 5, pw - 36, 32), "Clear link", "ghost", "trash", hasSong, () =>
                    {
                        Focus();
                        _app.Music.ClearExternal();
                        if (_musicUrlBox is not null)
                            _musicUrlBox.Text = string.Empty;
                        Refresh();
                    }, 11.5f);
                }
                else if (hasSong)
                {
                    Button(g, "music:choose", new RectangleF(x, y + 5, 140, 32), "Change song", "card", null, true, () => { _app.MusicChoose(); Refresh(); }, 11.5f);
                    Button(g, "music:remove", new RectangleF(x + 148, y + 5, pw - 36 - 148, 32), "Remove", "ghost", "trash", true, () => { _app.MusicRemove(); Refresh(); }, 11.5f);
                }
                else
                {
                    Button(g, "music:choose", new RectangleF(x, y + 4, pw - 36, 34), "Choose song", "primary", "folder", true, () => { _app.MusicChoose(); Refresh(); }, 12f);
                }
                y += 42;
            }

            // ---- playlist: the player holds one track at a time ----
            SectionTitle(g, x, y, "Playlist");
            y += 18;
            var row = new RectangleF(panel.X + 14, y, pw - 28, 40);
            if (hasSong)
            {
                var rowGlow = canPlay ? Glow("music:track") : 0f;
                Ui.FillRound(g, row, 10, Brand.Alpha(Brand.Overlay, 0.4f + 0.25f * rowGlow));
                Ui.StrokeRound(g, row, 10, Brand.Mix(Brand.LineSoft, Brand.Alpha(accent, 0.45f), rowGlow), 1f);
                var badge = new RectangleF(row.X + 8, row.Y + 8, 24, 24);
                Ui.FillRound(g, badge, 7, Brand.Alpha(playing ? accent : Brand.Overlay, playing ? 0.16f : 0.7f));
                Brand.DrawGlyph(g, playing ? "pause" : "play", new RectangleF(badge.X + 5, badge.Y + 5, 14, 14), playing ? accent : Brand.Text2, 1.6f);
                var pl = playing ? "NOW" : canPlay ? "READY" : "PAUSED";
                var pc = playing ? Brand.Green : canPlay ? accent : Brand.Text3;
                var pwPill = Ui.PillWidth(g, pl, 8f, 7f);
                Ui.Pill(g, row.Right - 8 - pwPill, row.Y + 10, pl, pc, Brand.Alpha(pc, 0.12f), 8f, 7f, 20f);
                var rx = row.X + 40;
                var rw = row.Right - 8 - pwPill - 8 - rx;
                Typo.Draw(g, Fit(g, music.SongName ?? "Your music", 11.5f, rw, FontStyle.Bold), rx, row.Y + 6, Typo.Font(11.5f, FontStyle.Bold), Brand.Text, StringAlignment.Near, rw);
                Typo.Draw(g, Fit(g, "1 track  ·  " + MusicTrackSubtitle(music), 9.6f, rw), rx, row.Y + 22, Typo.Font(9.6f), Brand.Text3, StringAlignment.Near, rw);
                if (canPlay)
                    Hit("music:track", row, () =>
                    {
                        if (_app.Music.GameOpen)
                            return;
                        _app.Music.Toggle();
                        Refresh();
                    });
            }
            else
            {
                using var pen = new Pen(Brand.Alpha(Brand.LineSoft, 0.9f), 1f) { DashStyle = DashStyle.Dash, DashPattern = [4f, 4f] };
                using (var path = Ui.Round(row, 10))
                    g.DrawPath(pen, path);
                Brand.DrawGlyph(g, "music", new RectangleF(row.X + 12, row.Y + 13, 14, 14), Brand.Muted, 1.6f);
                Typo.Draw(g, online ? "Paste a link above and press Load." : "Nothing queued yet - choose a song above.", row.X + 34, row.Y + 13, Typo.Font(10.5f), Brand.Text3);
            }
            y += 44;

            var blurb = online
                ? "Streams inside the music box while the launcher is open and pauses when the game starts. One track at a time."
                : "Plays while the launcher is open and hushes when the game starts. One track at a time - a copy is kept so it still plays if the original moves.";
            Paragraph(g, blurb, x, y + 2, pw - 36, 9.6f, Brand.Text3, 2, 2.5f);
        }
        finally
        {
            _sink = savedSink;
        }
    }

    private bool SpotifyShowCustomField(SpotifyAccountState state, EffectiveClientSource source)
    {
        if (state == SpotifyAccountState.NoClientId || source == EffectiveClientSource.None)
            return true;
        return source switch
        {
            // env off/none/0 disables built-in: the custom field stays editable so an ID can be saved or cleared (§C7).
            EffectiveClientSource.EnvOff => true,
            EffectiveClientSource.BuiltIn or EffectiveClientSource.SettingsCustom => _musicClientExpanded,
            // EnvCustom pins a custom ID: no field, no toggle.
            _ => false,
        };
    }

    private void DrawSpotifyAccountCard(Graphics g, RectangleF a)
    {
        var music = _app.Music;
        var accent = MusicAccent();
        var state = music.SpotifyAccountState;
        var source = music.SpotifyClientSource;
        var effective = music.SpotifyClientId;
        var showCustom = SpotifyShowCustomField(state, source);
        Ui.FillRound(g, a, 12, Brand.Alpha(Brand.Void, 0.55f));
        Ui.StrokeRound(g, a, 12, Brand.Line, 1f);
        var ix = a.X + 10f;
        var iw = a.Width - 20f;
        Typo.Tracked(g, "SPOTIFY ACCOUNT", ix, a.Y + 10, 9.2f, Brand.Text3, 1.4f);
        var (pillText, pillColor, pillDot) = state switch
        {
            SpotifyAccountState.NoClientId => ("NO CLIENT ID", Brand.Amber, false),
            SpotifyAccountState.Ready => ("READY", Brand.Cyan, false),
            SpotifyAccountState.Connecting => ("CONNECTING", Brand.Cyan, true),
            SpotifyAccountState.Limited => ("LIMITED", Brand.Amber, true),
            _ => ("CONNECTED", Brand.Green, true),
        };
        var pillW = Ui.PillWidth(g, pillText, 8f, 7f, pillDot);
        Ui.Pill(g, ix + iw - pillW, a.Y + 8, pillText, pillColor, Brand.Alpha(pillColor, 0.12f), 8f, 7f, 16f, pillDot);

        var action = new RectangleF(ix, a.Y + 32, iw, 30);
        switch (state)
        {
            case SpotifyAccountState.Ready:
                Button(g, "music:spotify:connect", action, "Connect Spotify", "primary", null, true, () => _app.Music.ConnectSpotify(), 11.5f);
                break;
            case SpotifyAccountState.Connecting:
                Button(g, "music:spotify:connect", action, "Connecting...", "primary", null, false, null, 11.5f);
                break;
            case SpotifyAccountState.Connected:
                var name = music.SpotifyDisplayName is { Length: > 0 } n ? n : "Spotify";
                var disconnectLabel = Fit(g, "Connected · " + name + "  —  Disconnect", 11.5f, 252f);
                Button(g, "music:spotify:disconnect", action, disconnectLabel, "card", null, true, () => _app.Music.DisconnectSpotify(), 11.5f);
                break;
            case SpotifyAccountState.Limited:
                Button(g, "music:spotify:disconnect", action, "Limited  —  Disconnect", "card", null, true, () => _app.Music.DisconnectSpotify(), 11.5f);
                break;
            default:
                Button(g, "music:spotify:connect", action, "Connect Spotify", "primary", null, false, null, 11.5f);
                break;
        }

        if (showCustom)
        {
            _musicClientIdField = new RectangleF(ix, a.Y + 68, 200, 30);
            var idFocused = _musicClientIdBox?.Focused == true;
            Ui.FillRound(g, _musicClientIdField, 8, Brand.Void);
            Ui.StrokeRound(g, _musicClientIdField, 8, idFocused ? Brand.Alpha(accent, 0.66f) : Brand.Line, 1f);
            Hit("music:spotify:clientid", _musicClientIdField, () =>
            {
                FocusMusicClientId();
                Refresh();
            });
            Button(g, "music:spotify:clientid:save", new RectangleF(ix + 206, a.Y + 68, 62, 30), "Save", "card", null, true, CommitMusicClientId, 11.5f);
        }

        var yHelp = showCustom ? a.Y + 106 : a.Y + 70;
        DrawSpotifyAccountHelp(g, ix, yHelp, iw, state, effective, music.SpotifyDisplayName);

        // Toggle link hidden while env pins the ID (EnvCustom/EnvOff) or with no effective ID (NoClientId).
        if (source is EffectiveClientSource.BuiltIn or EffectiveClientSource.SettingsCustom)
        {
            var yLink = yHelp + 38;
            var linkRect = new RectangleF(ix, yLink, iw, 14);
            string linkText;
            Action onClick;
            if (source == EffectiveClientSource.SettingsCustom)
            {
                linkText = "Use built-in one-click ID";
                onClick = () =>
                {
                    _app.Music.SaveSpotifyClientId(null);
                    _musicClientExpanded = false;
                    Refresh();
                };
            }
            else if (_musicClientExpanded)
            {
                linkText = "Hide Client ID";
                onClick = () =>
                {
                    _musicClientExpanded = false;
                    Focus();
                    Refresh();
                };
            }
            else
            {
                linkText = "Use your own Client ID";
                onClick = () =>
                {
                    _musicClientExpanded = true;
                    Refresh();
                };
            }
            var linkGlow = Glow("music:spotify:custom:toggle");
            var linkColor = Brand.Mix(Brand.Text2, accent, linkGlow * 0.85f);
            Typo.Draw(g, linkText, linkRect.X, linkRect.Y, Typo.Font(9.2f, FontStyle.Bold), linkColor);
            Hit("music:spotify:custom:toggle", linkRect, onClick);
        }
    }

    private void DrawSpotifyAccountHelp(Graphics g, float x, float y, float maxW, SpotifyAccountState state, string? effective, string? displayName)
    {
        var lines = SpotifyAccountHelp(state, effective, displayName).Split('\n');
        var font = Typo.Font(9.2f);
        var lh = font.GetHeight(g) + 2f;
        for (var i = 0; i < lines.Length && i < 3; i++)
            Typo.Draw(g, Fit(g, lines[i], 9.2f, maxW), x, y + i * lh, font, Brand.Text3, StringAlignment.Near, maxW);
    }

    private static string SpotifyAccountHelp(SpotifyAccountState state, string? effective, string? displayName)
    {
        var builtIn = effective is not null && SpotifyAuth.IsBuiltInClientId(effective);
        return state switch
        {
            SpotifyAccountState.NoClientId =>
                "Built-in one-click sign-in is off.\nPaste your own Spotify Client ID above,\nSave, then Connect.",
            SpotifyAccountState.Connecting =>
                "Waiting for Spotify sign-in in your browser...\nFinish in the opened tab; the card updates\nwhen you return.",
            SpotifyAccountState.Connected =>
                "Signed in as " + (displayName is { Length: > 0 } n ? n : "Spotify") + ". Plays through the in-app\nSpotify SDK when Premium; free accounts\nget 30-second previews.",
            SpotifyAccountState.Limited => builtIn
                ? "Spotify limited the built-in Client ID for\nin-app playback. Paste your own Client ID\nto use the Web Playback SDK; embed still plays."
                : "Spotify is rate-limiting this Client ID.\nWait a moment or use your own Client ID;\nembed previews still play.",
            _ => builtIn
                ? "One-click sign-in uses Spotify's public\ndesktop Client ID. Add your own ID for\nfull in-app playback."
                : "Signs in with your own Spotify Client ID.\nDashboard redirect: 127.0.0.1:8000/callback\n(127.0.0.1 literal, no trailing slash).",
        };
    }

    private static void DrawWaveform(Graphics g, RectangleF area, bool playing, bool hasSong)
    {
        const int bars = 42;
        const float gap = 2.4f;
        var barW = Math.Max(1.5f, (area.Width - gap * (bars - 1)) / bars);
        var t = (float)PaintClock.Elapsed.TotalSeconds;
        for (var i = 0; i < bars; i++)
        {
            var f = i / (float)(bars - 1);
            float level;
            if (!hasSong)
            {
                level = 0.10f + 0.06f * Math.Abs(MathF.Sin(i * 0.9f));
            }
            else
            {
                var baseLevel = 0.22f + 0.78f * Math.Abs(MathF.Sin(i * 0.62f + 0.8f) * MathF.Cos(i * 0.27f + 1.3f));
                baseLevel = Math.Clamp(baseLevel, 0.12f, 1f);
                level = playing
                    ? baseLevel * (0.55f + 0.45f * Math.Abs(MathF.Sin(t * (3.6f + (i % 5) * 0.45f) + i * 0.85f)))
                    : baseLevel * 0.55f;
            }
            var bh = Math.Max(2f, area.Height * level);
            var x = area.X + i * (barW + gap);
            var color = hasSong ? Brand.Mix(Brand.Cyan, Brand.Lavender, f) : Brand.Muted;
            color = Brand.Alpha(color, !hasSong ? 0.5f : playing ? 0.95f : 0.5f);
            Ui.FillRound(g, new RectangleF(x, area.Bottom - bh, barW, bh), 1.2f, color);
        }
    }

    private static void DrawTransportStep(Graphics g, RectangleF r, bool prev, bool enabled)
    {
        Ui.FillRound(g, r, r.Width / 2f, Brand.Alpha(Brand.Overlay, enabled ? 0.85f : 0.4f));
        Ui.StrokeRound(g, r, r.Width / 2f, Brand.LineSoft, 1f);
        var color = Brand.Mix(Brand.Muted, Brand.Text2, enabled ? 0.6f : 0f);
        var cx = r.X + r.Width / 2f;
        var cy = r.Y + r.Height / 2f;
        var dir = prev ? -1f : 1f;
        using var pen = new Pen(color, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var fill = new SolidBrush(color);
        var tri = new PointF[]
        {
            new(cx + dir * 5f, cy),
            new(cx - dir * 3f, cy - 4.5f),
            new(cx - dir * 3f, cy + 4.5f),
        };
        g.FillPolygon(fill, tri);
        var barX = cx + dir * 6f;
        g.DrawLine(pen, barX, cy - 4.5f, barX, cy + 4.5f);
    }

    private void StepButton(Graphics g, string id, RectangleF r, string glyph, Action onClick)
    {
        var glow = Glow(id);
        Ui.FillRound(g, r, 7, Brand.Mix(Brand.Raised, Brand.Hover, glow));
        Ui.StrokeRound(g, r, 7, Brand.Mix(Brand.Line, Brand.Alpha(Brand.Cyan, 0.55f), glow), 1f);
        Brand.DrawGlyph(g, glyph, new RectangleF(r.X + 6, r.Y + 6, 12, 12), Brand.Mix(Brand.Text2, Brand.Text, glow), 1.8f);
        Hit(id, r, onClick);
    }

    private void ChangeMusicVolume(int deltaPercent, bool save)
    {
        var music = _app.Music;
        var next = Math.Clamp(music.VolumePercent + deltaPercent, 0, 100);
        music.VolumePercent = next;
        if (save)
        {
            _app.SaveSettings();
            Refresh();
        }
        else
        {
            Invalidate();
        }
    }

    private void MusicSliderTo(PointF pt)
    {
        if (_musicSliderRect.Width <= 1f)
            return;
        var t = Math.Clamp((pt.X - _musicSliderRect.X) / _musicSliderRect.Width, 0f, 1f);
        _app.Music.VolumePercent = (int)Math.Round(t * 100d);
        Invalidate();
    }
}
