namespace Suspicion.Launcher;

/// <summary>Real text inputs placed on top of the custom-drawn surface: the TOML editor and the callsign field.</summary>
internal sealed partial class ShellView
{
    private TextBox? _editor;
    private TextBox? _nameBox;
    private bool _editorOpen;
    private bool _nameOpen;
    private bool _nameCommit;
    private RectangleF _editorRect;
    private RectangleF _nameRect;
    private string _editorStatus = string.Empty;

    public bool EditorOpen => _editorOpen;

    internal void CloseEditorIfOpen()
    {
        if (_editorOpen)
            CloseEditor(discard: true);
    }
    private bool _editorStatusGood = true;

    private void BuildEditor()
    {
        _editor = new TextBox
        {
            Multiline = true,
            WordWrap = false,
            ScrollBars = ScrollBars.Vertical,
            AcceptsReturn = true,
            AcceptsTab = true,
            BorderStyle = BorderStyle.None,
            BackColor = Color.FromArgb(0x0A, 0x10, 0x1A),
            ForeColor = Brand.Text2,
            Font = Typo.NewFont(9.75f),
            Visible = false,
            MaxLength = 0,
        };
        Controls.Add(_editor);

        _nameBox = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = Color.FromArgb(0x0D, 0x14, 0x20),
            ForeColor = Brand.Text,
            Font = Typo.NewFont(11f),
            MaxLength = 24,
            Visible = false,
        };
        _nameBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                _nameCommit = true;
                CommitName();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                _nameOpen = false;
                _nameCommit = false;
                SyncEditorBounds();
                Refresh();
            }
        };
        _nameBox.Leave += (_, _) =>
        {
            if (_nameOpen && !_nameCommit)
                CommitName();
            _nameCommit = false;
        };
        Controls.Add(_nameBox);
    }

    private Rectangle ToPixels(RectangleF r) => new(
        (int)Math.Round(r.X * _dpi), (int)Math.Round(r.Y * _dpi),
        Math.Max(1, (int)Math.Round(r.Width * _dpi)), Math.Max(1, (int)Math.Round(r.Height * _dpi)));

    private void SyncEditorBounds()
    {
        if (_editor is null || _nameBox is null)
            return;
        var showEditor = _editorOpen && _editorRect.Width > 20 && _editorRect.Height > 20;
        if (_editor.Visible != showEditor)
            _editor.Visible = showEditor;
        if (showEditor)
        {
            var b = ToPixels(_editorRect);
            if (_editor.Bounds != b)
                _editor.Bounds = b;
        }
        var showName = _nameOpen && _nameRect.Width > 20 && _nameRect.Height > 10;
        if (_nameBox.Visible != showName)
            _nameBox.Visible = showName;
        if (showName)
        {
            var b = ToPixels(_nameRect);
            if (_nameBox.Bounds != b)
                _nameBox.Bounds = b;
        }
        SyncOptionSearchBounds();
    }

    internal void OpenEditor()
    {
        if (_editor is null)
            return;
        _editor.Text = _app.EffectiveToml.Replace("\r\n", "\n", StringComparison.Ordinal);
        _editorOpen = true;
        _editorStatus = "Editing " + (_app.CustomActive ? "config\\custom.toml" : "the " + _app.CurrentPreset.Id + " preset as a new custom profile") + ".";
        _editorStatusGood = true;
        _app.ClearEditorMessage();
        _pageT = 1f;
        Refresh();
        BeginInvoke(() =>
        {
            SyncEditorBounds();
            _editor.Focus();
            _editor.SelectionStart = 0;
            _editor.SelectionLength = 0;
            _editor.ScrollToCaret();
        });
    }

    internal void CloseEditor(bool discard)
    {
        _editorOpen = false;
        _editorRect = RectangleF.Empty;
        _editorStatus = string.Empty;
        SyncEditorBounds();
        if (discard)
            _app.ClearEditorMessage();
        Refresh();
    }

    private void ApplyEditor()
    {
        if (_editor is null)
            return;
        var (ok, message) = _app.ApplyTomlText(_editor.Text);
        _editorStatus = message;
        _editorStatusGood = ok;
        Refresh();
    }

    internal void OpenNameEditor()
    {
        if (_nameBox is null)
            return;
        _nameBox.Text = _app.Settings.Callsign;
        _nameOpen = true;
        _nameCommit = false;
        Refresh();
        BeginInvoke(() =>
        {
            SyncEditorBounds();
            _nameBox.Focus();
            _nameBox.SelectAll();
        });
    }

    private void CommitName()
    {
        if (_nameBox is null || !_nameOpen)
            return;
        _nameOpen = false;
        _nameCommit = false;
        _app.SetCallsign(_nameBox.Text);
        SyncEditorBounds();
        Refresh();
    }

    private void DrawTomlEditor(Graphics g, RectangleF c)
    {
        var header = new RectangleF(c.X, c.Y, c.Width, 40);
        Typo.Draw(g, "Custom profile editor", header.X + 2, header.Y + 4, Typo.Font(16f, FontStyle.Bold), Brand.Text);
        Typo.Tracked(g, "CONFIG\\CUSTOM.TOML  ·  ENGINE TOML SUBSET", header.X + 232, header.Y + 12, 8.8f, Brand.Text3, 1.2f);

        var bw = 132f;
        var bx = header.Right - bw;
        Button(g, "editor:close", new RectangleF(bx, header.Y, bw, 34), "Close", "outline", "close", true, () => CloseEditor(discard: true));
        bx -= bw + 10;
        Button(g, "editor:reload", new RectangleF(bx, header.Y, bw, 34), "Revert", "outline", "refresh", true, () =>
        {
            if (_editor is not null)
                _editor.Text = _app.EffectiveToml.Replace("\r\n", "\n", StringComparison.Ordinal);
            _editorStatus = "Reloaded the active profile from disk.";
            _editorStatusGood = true;
            Refresh();
        });
        bx -= bw + 10 + 12;
        Button(g, "editor:apply", new RectangleF(bx, header.Y, bw + 12, 34), "Save & apply", "primary", "save", true, ApplyEditor, 11.5f);

        var card = new RectangleF(c.X, c.Y + 52, c.Width, c.Height - 52 - 30);
        Ui.Card(g, card);
        _editorRect = new RectangleF(card.X + 16, card.Y + 14, card.Width - 32 - 14, card.Height - 28);

        var msg = string.IsNullOrEmpty(_app.EditorMessage) ? _editorStatus : _app.EditorMessage;
        var good = string.IsNullOrEmpty(_app.EditorMessage) ? _editorStatusGood : _editorStatusGood && !_app.EditorMessage.StartsWith("Not saved", StringComparison.Ordinal);
        if (!string.IsNullOrEmpty(msg))
        {
            var color = good ? Brand.Green : Brand.Rose;
            Brand.DrawGlyph(g, good ? "check" : "close", new RectangleF(c.X + 2, c.Bottom - 21, 15, 15), color, 1.6f);
            Typo.Draw(g, msg, c.X + 24, c.Bottom - 23, Typo.Font(11f), color, StringAlignment.Near, c.Width - 26);
        }
    }
}
