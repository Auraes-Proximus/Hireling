using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace DDOLauncher;

/// <summary>Glyphs from the icon font built into Windows (Segoe Fluent Icons on Windows 11, Segoe MDL2 Assets on Windows 10).</summary>
static class Icons
{
    public static readonly string Family =
        FontFamily.Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
    static readonly Dictionary<float, Font> Fonts = new();
    public static Font Font(float size)
    {
        if (!Fonts.TryGetValue(size, out var f)) Fonts[size] = f = new Font(Family, size);
        return f;
    }

    public const string Play = "\uE768", Stop = "\uE71A", Add = "\uE710", Edit = "\uE70F", Delete = "\uE74D",
        Up = "\uE74A", Down = "\uE74B", Save = "\uE74E", Copy = "\uE8C8", Folder = "\uE8B7", Import = "\uE8B5",
        Export = "\uEDE1", Download = "\uE896", Pin = "\uE718", Close = "\uE8BB", Refresh = "\uE72C", Search = "\uE721",
        Settings = "\uE713", Help = "\uE897", Party = "\uE902", Account = "\uE77B", Screen = "\uE7F4",
        Keyboard = "\uE765", Lock = "\uE72E", Info = "\uE946", ChevronDown = "\uE70D", ChevronRight = "\uE76C",
        Game = "\uE7FC", Rocket = "\uE7C1", Shield = "\uEA18", Data = "\uE8F1";
}

/// <summary>Dropdown drawn to match the rounded input wells: charcoal box, gold focus ring, dark list.</summary>
sealed class DarkComboBox : ComboBox
{
    const int WM_PAINT = 0x000F;
    bool _hover;

    public DarkComboBox()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        FlatStyle = FlatStyle.Flat;
        BackColor = Theme.Field; ForeColor = Theme.Text; Font = Theme.Body;
        ItemHeight = Math.Max(24, Font.Height + 9);
        Margin = new Padding(3);
    }

    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); ItemHeight = Math.Max(24, Font.Height + 9); }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        StyleList();
    }

    /// <summary>Gives the drop-down part scrollbars that match the theme.</summary>
    public void StyleList()
    {
        if (!IsHandleCreated) return;
        try
        {
            var info = new COMBOBOXINFO { cbSize = Marshal.SizeOf<COMBOBOXINFO>() };
            if (GetComboBoxInfo(Handle, ref info) && info.hwndList != IntPtr.Zero) Theme.DarkScroll(info.hwndList);
        }
        catch { }
    }

    /// <summary>Pick-only dropdowns: typing opens the list and jumps to the best match for everything
    /// typed so far (a pause of a second and a half starts a new search). Nothing typed becomes the value.</summary>
    public bool JumpAsYouType { get; set; }
    string _search = "";
    DateTime _lastKey;

    /// <summary>What has been typed in the current search, for showing to the user.</summary>
    public string SearchText => _search;
    public event EventHandler? SearchChanged;

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        if (JumpAsYouType && DropDownStyle == ComboBoxStyle.DropDownList && (!char.IsControl(e.KeyChar) || e.KeyChar == '\b'))
        {
            e.Handled = true;   // stop Windows' own first-letter search
            if ((DateTime.Now - _lastKey).TotalSeconds > 1.5) _search = "";
            _lastKey = DateTime.Now;
            if (e.KeyChar == '\b') { if (_search.Length > 0) _search = _search[..^1]; }
            else _search += e.KeyChar;
            SearchChanged?.Invoke(this, EventArgs.Empty);
            var idx = BestMatch(_search);
            if (idx < 0) return;
            if (!DroppedDown) { DroppedDown = true; Cursor.Current = Cursors.Default; }
            SelectedIndex = idx;
            return;
        }
        base.OnKeyPress(e);
    }

    protected override void OnLostFocus(EventArgs e) { _search = ""; SearchChanged?.Invoke(this, EventArgs.Empty); Invalidate(); base.OnLostFocus(e); }

    /// <summary>Starts with what you typed, then ignoring a leading "The"/"A", then any word, then anywhere.</summary>
    public int BestMatch(string typed)
    {
        var t = typed.Trim();
        if (t == "") return -1;
        var names = Items.Cast<object>().Select(o => GetItemText(o) ?? "").ToList();
        static string Bare(string s) =>
            s.StartsWith("The ", StringComparison.OrdinalIgnoreCase) ? s[4..] :
            s.StartsWith("A ", StringComparison.OrdinalIgnoreCase) ? s[2..] : s;
        Func<string, bool>[] tests =
        {
            n => n.StartsWith(t, StringComparison.OrdinalIgnoreCase),
            n => Bare(n).StartsWith(t, StringComparison.OrdinalIgnoreCase),
            n => n.Split(' ', '-', '(').Any(w => w.StartsWith(t, StringComparison.OrdinalIgnoreCase)) && n.Contains(t, StringComparison.OrdinalIgnoreCase),
            n => n.Contains(t, StringComparison.OrdinalIgnoreCase),
        };
        foreach (var test in tests)
        {
            var i = names.FindIndex(n => test(n));
            if (i >= 0) return i;
        }
        return -1;
    }


    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnDropDown(EventArgs e) { Invalidate(); base.OnDropDown(e); }
    protected override void OnDropDownClosed(EventArgs e) { Invalidate(); base.OnDropDownClosed(e); }
    protected override void OnSelectedIndexChanged(EventArgs e) { Invalidate(); base.OnSelectedIndexChanged(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        var g = e.Graphics;
        bool edit = (e.State & DrawItemState.ComboBoxEdit) != 0;
        bool sel = !edit && (e.State & DrawItemState.Selected) != 0;
        using (var b = new SolidBrush(edit ? Theme.Field : sel ? Theme.Select : Theme.Surface)) g.FillRectangle(b, e.Bounds);
        if (e.Index < 0) return;
        var r = e.Bounds; r.Inflate(-8, 0);
        TextRenderer.DrawText(g, GetItemText(Items[e.Index]), Font, r, sel ? Theme.Gold : Theme.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_PAINT && DropDownStyle == ComboBoxStyle.DropDownList)
        {
            // Draw the closed box ourselves (no native flicker underneath).
            var ps = new PAINTSTRUCT();
            var hdc = BeginPaint(Handle, ref ps);
            try
            {
                using var g = Graphics.FromHdc(hdc);
                using var buf = BufferedGraphicsManager.Current.Allocate(g, ClientRectangle);
                PaintBox(buf.Graphics, null);
                buf.Render(g);
            }
            finally { EndPaint(Handle, ref ps); }
            return;
        }
        base.WndProc(ref m);
        if (m.Msg == WM_PAINT && DropDownStyle == ComboBoxStyle.DropDown)
        {
            try
            {
                var info = new COMBOBOXINFO { cbSize = Marshal.SizeOf<COMBOBOXINFO>() };
                GetComboBoxInfo(Handle, ref info);
                using var g = Graphics.FromHwnd(Handle);
                PaintBox(g, Rectangle.FromLTRB(info.rcItem.L, info.rcItem.T, info.rcItem.R, info.rcItem.B));
            }
            catch { }
        }
    }

    /// <summary>Paints the rounded box, chevron and (for drop-down lists) the chosen text. <paramref name="editArea"/> is left alone.</summary>
    void PaintBox(Graphics g, Rectangle? editArea)
    {
        if (editArea is { } ea) g.ExcludeClip(ea);
        g.Clear(Theme.ParentFill(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        var stroke = !Enabled ? Theme.Surface : Focused || DroppedDown ? Theme.Gold : _hover ? Theme.Muted : Theme.Border;
        using (var path = Theme.Round(r, 7))
        using (var b = new SolidBrush(Enabled ? Theme.Field : Theme.Surface))
        using (var p = new Pen(stroke))
        { g.FillPath(b, path); g.DrawPath(p, path); }
        int btn = Math.Max(22, Height - 6);
        var chevron = new Rectangle(Width - btn - 2, 0, btn, Height);
        TextRenderer.DrawText(g, Icons.ChevronDown, Icons.Font(8f), chevron, Enabled ? Theme.Muted : Theme.Border,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        if (editArea == null)
        {
            var text = SelectedIndex >= 0 ? GetItemText(SelectedItem) : Text;
            TextRenderer.DrawText(g, text, Font, new Rectangle(10, 0, Width - btn - 14, Height), Enabled ? Theme.Text : Theme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)]
    struct COMBOBOXINFO { public int cbSize; public RECT rcItem; public RECT rcButton; public int stateButton; public IntPtr hwndCombo; public IntPtr hwndItem; public IntPtr hwndList; }
    [StructLayout(LayoutKind.Sequential)]
    struct PAINTSTRUCT
    {
        public IntPtr hdc; public bool fErase; public RECT rcPaint; public bool fRestore; public bool fIncUpdate;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] rgbReserved;
    }
    [DllImport("user32.dll")] static extern bool GetComboBoxInfo(IntPtr hwnd, ref COMBOBOXINFO info);
    [DllImport("user32.dll")] static extern IntPtr BeginPaint(IntPtr hwnd, ref PAINTSTRUCT ps);
    [DllImport("user32.dll")] static extern bool EndPaint(IntPtr hwnd, ref PAINTSTRUCT ps);
}

/// <summary>ListView that shows a friendly message (and a faint icon) when it has no rows.</summary>
class HintListView : ListView
{
    const int WM_PAINT = 0x000F;
    public string EmptyText { get; set; } = "";
    public string EmptyGlyph { get; set; } = "";

    public HintListView() { Resize += (_, _) => { if (Items.Count == 0) Invalidate(); }; }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg != WM_PAINT || Items.Count > 0 || EmptyText == "") return;
        using var g = Graphics.FromHwnd(Handle);
        int top = 34;
        var area = new Rectangle(20, top, Math.Max(0, ClientSize.Width - 40), Math.Max(0, ClientSize.Height - top - 10));
        using (var b = new SolidBrush(BackColor)) g.FillRectangle(b, area);
        int glyphH = EmptyGlyph == "" ? 0 : 44;
        var textSize = TextRenderer.MeasureText(EmptyText, Theme.Body, new Size(area.Width, 0), TextFormatFlags.WordBreak);
        int y = area.Y + Math.Max(0, (area.Height - glyphH - textSize.Height) / 2);
        if (glyphH > 0)
            TextRenderer.DrawText(g, EmptyGlyph, Icons.Font(24f), new Rectangle(area.X, y, area.Width, glyphH), Theme.Border,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, EmptyText, Theme.Body, new Rectangle(area.X, y + glyphH, area.Width, textSize.Height + 4), Theme.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);
    }
}

/// <summary>Slim bar along the bottom of the window: what's happening on the left, games running and version on the right.</summary>
sealed class AppStatusBar : Control
{
    string _message = "", _right = "";
    public string Message { get => _message; set { if (_message != value) { _message = value; Invalidate(); } } }
    string _idle = "Ready";
    /// <summary>Shown (muted) when nothing is happening.</summary>
    public string IdleText { get => _idle; set { if (_idle != value) { _idle = value; Invalidate(); } } }
    public string RightText { get => _right; set { if (_right != value) { _right = value; Invalidate(); } } }

    public AppStatusBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Bottom; Font = Theme.Body;
        Height = Font.Height + 14;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Surface);
        using (var line = new Pen(Theme.Border)) g.DrawLine(line, 0, 0, Width, 0);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool busy = _message != "";
        var dot = new RectangleF(14, Height / 2f - 4, 8, 8);
        using (var glow = new SolidBrush(Color.FromArgb(55, busy ? Theme.Warn : Theme.Good))) g.FillEllipse(glow, RectangleF.Inflate(dot, 3, 3));
        using (var b = new SolidBrush(busy ? Theme.Warn : Theme.Good)) g.FillEllipse(b, dot);
        var rightW = TextRenderer.MeasureText(_right, Font).Width + 16;
        TextRenderer.DrawText(g, busy ? _message : _idle, Font, new Rectangle(30, 0, Math.Max(0, Width - 30 - rightW), Height),
            busy ? Theme.Text : Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, _right, Font, new Rectangle(Width - rightW - 6, 0, rightW, Height), Theme.Muted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
    }
}

/// <summary>Thin gold rule that fades out at both ends; sits under the header.</summary>
sealed class HeaderRule : Control
{
    public HeaderRule()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Top; Height = 6;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Back);
        if (Width < 4) return;
        var r = new Rectangle(0, 2, Width, 1);
        using var brush = new LinearGradientBrush(new Rectangle(0, 0, Width, 4), Color.Transparent, Color.Transparent, LinearGradientMode.Horizontal)
        {
            InterpolationColors = new ColorBlend
            {
                Colors = new[] { Color.FromArgb(0, Theme.Gold), Color.FromArgb(200, Theme.Gold), Color.FromArgb(70, Theme.Gold), Color.FromArgb(0, Theme.Gold) },
                Positions = new[] { 0f, 0.12f, 0.6f, 1f },
            },
        };
        g.FillRectangle(brush, r);
    }
}

/// <summary>Gold section title with an icon, used at the top of a card.</summary>
sealed class SectionTitle : Control
{
    readonly string _glyph;
    public SectionTitle(string title, string glyph = "")
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Text = title; _glyph = glyph; Font = Theme.Heading;
        Dock = DockStyle.Top; Height = Font.Height + 16;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.ParentFill(this));
        int x = 0;
        if (_glyph != "")
        {
            TextRenderer.DrawText(g, _glyph, Icons.Font(11f), new Rectangle(0, 0, 22, Height - 6), Theme.Gold,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            x = 28;
        }
        TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, Width - x, Height - 6), Theme.Gold, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        using var line = new Pen(Color.FromArgb(120, Theme.Border));
        g.DrawLine(line, 0, Height - 2, Width, Height - 2);
    }
}

/// <summary>Keyboard shortcut drawn as little keycaps: [Ctrl] + [Tab].</summary>
sealed class KeyCaps : Control
{
    readonly string[] _keys;
    const int Gap = 18, CapPad = 18;

    public KeyCaps(string combo)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        _keys = combo.Split('+');
        Font = Theme.Small;
        Height = Font.Height + 16;
        Width = _keys.Sum(k => TextRenderer.MeasureText(k, Font).Width + CapPad) + Gap * (_keys.Length - 1) + 2;
        Margin = new Padding(3, 4, 16, 4);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.ParentFill(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float x = 0.5f;
        float h = Height - 4;
        for (int i = 0; i < _keys.Length; i++)
        {
            float w = TextRenderer.MeasureText(_keys[i], Font).Width + CapPad;
            using (var under = Theme.Round(new RectangleF(x, 3, w, h), 5))
            using (var b = new SolidBrush(Theme.Back)) g.FillPath(b, under);
            using (var cap = Theme.Round(new RectangleF(x, 0.5f, w, h), 5))
            using (var b = new SolidBrush(Theme.Field))
            using (var p = new Pen(Theme.Border))
            { g.FillPath(b, cap); g.DrawPath(p, cap); }
            TextRenderer.DrawText(g, _keys[i], Font, new Rectangle((int)x, 0, (int)w, (int)h), Theme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            x += w;
            if (i < _keys.Length - 1)
            {
                TextRenderer.DrawText(g, "+", Font, new Rectangle((int)x, 0, Gap, (int)h), Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                x += Gap;
            }
        }
    }
}

/// <summary>Clickable header for the Adventure log: click to hide or show the log.</summary>
sealed class LogHeader : Control
{
    bool _hover, _collapsed;
    public bool Collapsed { get => _collapsed; set { _collapsed = value; Invalidate(); } }

    public LogHeader()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Top; Font = Theme.Heading; Height = Font.Height + 14; Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Back);
        TextRenderer.DrawText(g, _collapsed ? Icons.ChevronRight : Icons.ChevronDown, Icons.Font(8f), new Rectangle(14, 0, 16, Height),
            _hover ? Theme.Gold : Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, "Adventure log", Font, new Rectangle(34, 0, Width - 34, Height), Theme.Gold, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        var hint = _collapsed ? "Show" : "Hide";
        TextRenderer.DrawText(g, hint, Theme.Small, new Rectangle(0, 0, Width - 16, Height), _hover ? Theme.Text : Theme.Muted,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
    }
}
