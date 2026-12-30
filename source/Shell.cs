using System.Drawing.Drawing2D;

namespace DDOLauncher;

/// <summary>The lantern and the name at the top of the sidebar. Just the lantern when the sidebar is narrow.</summary>
sealed class BrandMark : Control
{
    bool _compact;
    public bool Compact { get => _compact; set { if (_compact != value) { _compact = value; Invalidate(); } } }

    public BrandMark()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Top; TabStop = false; AccessibleName = "Hireling";
        Height = Theme.Title.Height + 30;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.ParentFill(this));
        int size = Theme.Title.Height + 18;
        Theme.DrawLantern(g, new RectangleF(_compact ? (Width - size) / 2f : -2, (Height - size) / 2f - 5, size, size));
        if (_compact) return;
        TextRenderer.DrawText(g, "Hireling", Theme.Title, new Rectangle(size - 4, -5, Width - size + 4, Height), Theme.Gold,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
    }
}

/// <summary>A tab's name, with a short explanation under it that wraps to fit.</summary>
sealed class PageHeader : Control
{
    readonly string _hint;
    const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;

    public PageHeader(string title, string hint = "")
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        Text = title; _hint = hint; Dock = DockStyle.Top; TabStop = false;
        AccessibleName = title; AccessibleDescription = hint;
        Height = Needed();
    }

    int TextWidth => Math.Max(80, Math.Min(Width - 6, Theme.Body.Height * 48));

    int Needed() => Theme.PageTitle.Height + 12 +
        (_hint == "" ? 0 : TextRenderer.MeasureText(_hint, Theme.Body, new Size(TextWidth, 0), Wrap).Height + 8);

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        int h = Needed();
        if (Height != h) Height = h;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.ParentFill(this));
        int t = Theme.PageTitle.Height;
        TextRenderer.DrawText(g, Text, Theme.PageTitle, new Rectangle(3, 2, Width - 3, t + 4), Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        if (_hint != "") TextRenderer.DrawText(g, _hint, Theme.Body, new Rectangle(3, t + 9, TextWidth, Height), Theme.Muted, Wrap);
    }
}

/// <summary>Clickable line that opens or folds away part of a window. The summary says what's inside while it's folded.</summary>
sealed class FoldHeader : Control
{
    bool _open, _hover;
    string _summary = "";
    public string Summary { get => _summary; set { if (_summary != value) { _summary = value; Tell(); Invalidate(); } } }
    public bool Open { get => _open; set { if (_open != value) { _open = value; Tell(); Invalidate(); Toggled?.Invoke(value); } } }
    public event Action<bool>? Toggled;

    public FoldHeader(string title)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Text = title; Font = Theme.BodyBold; Dock = DockStyle.Fill; Cursor = Cursors.Hand; TabStop = true;
        Height = Font.Height + 18; Margin = new Padding(0, 6, 0, 2);
        AccessibleRole = AccessibleRole.OutlineButton;
        Tell();
    }

    void Tell() => AccessibleName = $"{Text}, {(_open ? "open" : "closed")}{(_open || _summary == "" ? "" : ": " + _summary)}";

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnClick(EventArgs e) { Focus(); Open = !Open; base.OnClick(e); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space) { Open = !Open; e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.ParentFill(this));
        using (var line = new Pen(Theme.Border)) g.DrawLine(line, 3, 0, Width - 3, 0);
        var row = new Rectangle(0, 2, Width, Height - 2);
        TextRenderer.DrawText(g, _open ? Icons.ChevronDown : Icons.ChevronRight, Icons.Font(8f), new Rectangle(3, 2, 16, row.Height), _hover ? Theme.Text : Theme.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(24, 2, Width - 24, row.Height), Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        int x = 24 + TextRenderer.MeasureText(Text, Font).Width + 8;
        if (!_open && _summary != "")
            TextRenderer.DrawText(g, _summary, Theme.Body, new Rectangle(x, 2, Math.Max(0, Width - x - 4), row.Height), Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, new Rectangle(1, 4, Width - 2, Height - 6), Theme.Text, Theme.Back);
    }
}

/// <summary>What the details panel shows about one character.</summary>
sealed record CharacterDetails(string Name, string Server, string Account, int AccountGroup, IReadOnlyList<string> Tags, bool InGame, bool AccountBusy,
    IReadOnlyList<(string Raid, string Left, bool Done)> Timers, string Window, string Notes)
{
    /// <summary>Everything in one string, to see whether anything changed.</summary>
    public string Key => string.Join("\u001f", Tags.Concat(Timers.Select(t => $"{t.Raid}\u001e{t.Left}")).Concat(new[] { Name, Server, Account, AccountGroup.ToString(), InGame.ToString(), AccountBusy.ToString(), Window, Notes }));
}

/// <summary>The card on the right of the Party tab: every raid timer, the window spot and the notes of the highlighted character. Scrolls when it's a lot.</summary>
sealed class DetailsPanel : Card
{
    readonly DetailsFacts _facts = new() { Dock = DockStyle.Top };
    readonly Panel _scroll = new() { Dock = DockStyle.Fill, AutoScroll = true };
    readonly FlowLayoutPanel _buttons = new() { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = false, Padding = new Padding(0, 10, 0, 0) };
    string _key = "\0", _who = "";

    public DetailsPanel(params Control[] buttons)
    {
        Padding = new Padding(16, 14, 8, 12);
        _buttons.Controls.AddRange(buttons);
        if (buttons.Length > 0) buttons[0].Margin = new Padding(0, 3, 3, 3);   // lines up with the text above
        _scroll.Controls.Add(_facts);
        Controls.Add(_scroll);
        Controls.Add(_buttons);
        Display(null, "");
    }

    /// <param name="id">Whose details these are: someone else's start at the top again, but a ticking clock doesn't move what you're reading.</param>
    public void Display(CharacterDetails? d, string id)
    {
        var key = id + (d?.Key ?? "");
        if (key == _key) return;
        _key = key;
        if (id != _who) { _who = id; _scroll.AutoScrollPosition = Point.Empty; }
        _facts.Details = d;
        _buttons.Visible = d != null;
    }
}

/// <summary>The drawn part of the details panel. Measuring and drawing share one routine, so the height always fits.</summary>
sealed class DetailsFacts : Control
{
    CharacterDetails? _d;
    public CharacterDetails? Details
    {
        get => _d;
        set
        {
            _d = value;
            AccessibleName = value == null ? "Character details" : $"Details for {value.Name}";
            AccessibleDescription = value == null ? "" : string.Join(". ", new[] { value.Server, value.Account, string.Join(", ", value.Tags), value.InGame ? "In game" : "",
                string.Join(", ", value.Timers.Select(t => $"{t.Raid}: {t.Left}")), value.Window, value.Notes }.Where(s => s != ""));
            Fit(); Invalidate();
        }
    }

    public DetailsFacts()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
    }

    void Fit() { int h = Lay(null); if (h != Height) Height = h; }
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Fit(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.ParentFill(this));
        Lay(e.Graphics);
    }

    int Lay(Graphics? g)
    {
        const TextFormatFlags Line = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        int w = Math.Max(60, Width - 4), row = Theme.Body.Height + 7, y = 0;

        void Text(string s, Font f, Color c, int x, int width, int h)
        {
            if (g != null) TextRenderer.DrawText(g, s, f, new Rectangle(x, y, Math.Max(0, width), h), c, Line);
        }
        void Rule()
        {
            y += 9;
            if (g != null) { using var p = new Pen(Theme.Border); g.DrawLine(p, 0, y, w, y); }
            y += 9;
        }
        void Heading(string s) { Text(s, Theme.Body, Theme.Muted, 0, w, row); y += row; }
        int Paragraph(string s, Color c)
        {
            int h = TextRenderer.MeasureText(s, Theme.Body, new Size(w, 0), Wrap).Height;
            if (g != null) TextRenderer.DrawText(g, s, Theme.Body, new Rectangle(0, y, w, h + 2), c, Wrap);
            return h;
        }

        if (_d is not { } d)
        {
            Text("Character details", Theme.Heading, Theme.Text, 0, w, Theme.Heading.Height + 4); y += Theme.Heading.Height + 10;
            y += Paragraph("Click a character to see their timers, window spot and notes here.", Theme.Muted);
            return y + 4;
        }

        Text(d.Name, Theme.PageTitle, Theme.Text, 0, w, Theme.PageTitle.Height + 2); y += Theme.PageTitle.Height + 6;
        // Server and account, in the same colours as in the list.
        int h = Theme.Small.Height + 8, x = 0;
        if (d.Server != "")
        {
            int pw = Math.Min(w, Badges.PillWidth(d.Server));
            if (g != null) Badges.Draw(g, new Badge(d.Server, Badges.ServerGroup(d.Server)), new Rectangle(0, y, pw + 1, h), Theme.Muted);
            x = pw + 10;
        }
        if (g != null && w - x > 30) Badges.Draw(g, new Badge(d.Account, Math.Max(0, d.AccountGroup), Dot: true), new Rectangle(x, y, w - x, h), Theme.Muted);
        y += h;
        if (d.Tags.Count > 0)
        {
            y += 8; x = 0;
            foreach (var tag in d.Tags)
            {
                int tw = Math.Min(w, Badges.PillWidth(tag));
                if (x > 0 && x + tw > w) { x = 0; y += h + 4; }
                if (g != null) Badges.Tag(g, tag, new Rectangle(x, y, tw, h));
                x += tw + 5;
            }
            y += h;
        }
        Rule();
        if (d.InGame) { Text("● In game", Theme.BodyBold, Theme.Good, 0, w, row); y += row; }
        else if (d.AccountBusy) { Text("Account busy with another character", Theme.Body, Theme.Muted, 0, w, row); y += row; }
        Heading(d.Timers.Count > 1 ? $"Raid timers ({d.Timers.Count})" : "Raid timers");
        if (d.Timers.Count == 0) { Text("None running", Theme.Body, Theme.Text, 0, w, row); y += row; }
        foreach (var t in d.Timers)
        {
            int lw = TextRenderer.MeasureText(t.Left, Theme.BodyBold, Size.Empty, TextFormatFlags.NoPadding).Width + 4;
            Text(t.Raid, Theme.Body, Theme.Text, 0, w - lw - 8, row);
            Text(t.Left, Theme.BodyBold, t.Done ? Theme.Good : Theme.Text, w - lw, lw, row);
            y += row;
        }
        Rule();
        Heading("Window");
        y += Paragraph(d.Window == "" ? "Wherever the game opens it" : d.Window, Theme.Text) + 3;
        if (d.Notes != "") { Rule(); Heading("Notes"); y += Paragraph(d.Notes, Theme.Text); }
        return y + 2;
    }
}
