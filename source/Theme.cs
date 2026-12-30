using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace DDOLauncher;

/// <summary>The look: colours of the chosen theme (see Palette.cs), fonts and shared drawing.</summary>
static class Theme
{
    /// <summary>The colours in use. Everything below reads from it, so painting code always gets the current theme.</summary>
    public static Palette Current { get; private set; } = Palette.All[0];

    public static Color Back => Current.Back;
    public static Color Surface => Current.Surface;     // cards
    public static Color Field => Current.Field;         // inputs, buttons
    public static Color FieldHover => Current.FieldHover;
    public static Color Border => Current.Border;
    public static Color Text => Current.Text;
    public static Color Muted => Current.Muted;
    public static Color Disabled => Current.Disabled;
    /// <summary>The accent. Gold in the default theme, blue, green and so on in others.</summary>
    public static Color Gold => Current.Accent;
    /// <summary>The main button. Crimson in the default theme.</summary>
    public static Color Crimson => Current.Primary;
    public static Color CrimsonHot => Current.PrimaryHot;
    public static Color RowAlt => Current.RowAlt;
    public static Color Select => Current.Select;
    public static Color LogBack => Current.LogBack;
    public static Color Good => Current.Good;
    public static Color Warn => Current.Warn;
    public static Color Bad => Current.Bad;
    public static Color Error => Current.Error;
    /// <summary>Accent and text for drawing over the game or the layout preview, which are dark in every theme.</summary>
    public static Color Glow => Current.Glow;
    public static readonly Color GlowText = Color.FromArgb(236, 234, 230);

    /// <summary>Switches theme, recolouring every open window straight away.</summary>
    public static void Use(string? id)
    {
        var next = Palette.Find(id);
        if (next == Current) return;
        var old = Current;
        var forms = Application.OpenForms.Cast<Form>().ToList();
        // Read all the colours first: a control with no colour of its own reports its parent's.
        var changes = new List<Action>();
        foreach (var f in forms) Recolor(f, old, next, changes);
        Current = next;
        foreach (var change in changes) change();
        foreach (var f in forms) { PaintTitleBar(f); f.Invalidate(true); }
    }

    /// <summary>The same role in the new theme, or null if the colour isn't one of the theme's.</summary>
    static Color? Swap(Color c, Palette a, Palette b)
    {
        int v = c.ToArgb();
        (Color From, Color To)[] roles =
        {
            (a.Back, b.Back), (a.Surface, b.Surface), (a.Field, b.Field), (a.LogBack, b.LogBack), (a.Border, b.Border),
            (a.Text, b.Text), (a.Muted, b.Muted), (a.Accent, b.Accent), (a.Good, b.Good), (a.Bad, b.Bad), (a.Error, b.Error),
        };
        foreach (var (from, to) in roles) if (from.ToArgb() == v) return to;
        return null;
    }

    static void Recolor(Control c, Palette a, Palette b, List<Action> changes)
    {
        if (c is Card card)
        {
            if (Swap(card.Fill, a, b) is { } fill) changes.Add(() => card.Fill = fill);
            if (Swap(card.Stroke, a, b) is { } stroke) changes.Add(() => card.Stroke = stroke);
        }
        else if (Swap(c.BackColor, a, b) is { } back) changes.Add(() => c.BackColor = back);
        if (Swap(c.ForeColor, a, b) is { } fore) changes.Add(() => c.ForeColor = fore);
        if (c is DarkComboBox combo) changes.Add(combo.StyleList);
        else if (c is TextBox { Multiline: true } or ListView or ListBox or ScrollableControl { AutoScroll: true })
            changes.Add(() => { if (c.IsHandleCreated) DarkScroll(c.Handle); });
        if (c.ContextMenuStrip is { } menu) RecolorMenu(menu, a, b, changes);
        foreach (Control child in c.Controls) Recolor(child, a, b, changes);
    }

    static void RecolorMenu(ToolStrip menu, Palette a, Palette b, List<Action> changes)
    {
        if (Swap(menu.BackColor, a, b) is { } back) changes.Add(() => menu.BackColor = back);
        if (Swap(menu.ForeColor, a, b) is { } fore) changes.Add(() => menu.ForeColor = fore);
        foreach (ToolStripItem item in menu.Items)
        {
            if (Swap(item.ForeColor, a, b) is { } text) changes.Add(() => item.ForeColor = text);
            if (item is ToolStripDropDownItem { HasDropDownItems: true } sub) RecolorMenu(sub.DropDown, a, b, changes);
        }
    }

    public static readonly Font Body = new("Segoe UI", 9.75f);
    public static readonly Font BodyBold = new("Segoe UI Semibold", 9.75f);
    public static readonly Font Heading = new("Segoe UI Semibold", 10.5f);
    public static readonly Font Small = new("Segoe UI Semibold", 8.25f);
    public static readonly Font Title = new("Georgia", 15.5f, FontStyle.Bold);
    public static readonly Font PageTitle = new("Segoe UI Semibold", 14f);
    /// <summary>Explanations under a setting. Regular weight: whole sentences in Small look heavy.</summary>
    public static readonly Font Note = new("Segoe UI", 9f);
    public static readonly Font Big = new("Segoe UI Semibold", 11.5f);
    public static readonly Font Mono = new("Consolas", 9f);

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 1) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    /// <summary>Recursively styles standard controls; custom controls paint themselves.</summary>
    public static void Apply(Control root)
    {
        switch (root)
        {
            case Form f: f.BackColor = Back; f.ForeColor = Text; f.Font = Body; break;
            case TextBox t: t.BackColor = Field; t.ForeColor = Text; t.BorderStyle = BorderStyle.None; if (t.Multiline) DarkScroll(t); break;
            case ComboBox c: c.BackColor = Field; c.ForeColor = Text; c.FlatStyle = FlatStyle.Flat; break;
            case NumericUpDown n: n.BackColor = Field; n.ForeColor = Text; n.BorderStyle = BorderStyle.None; break;
            case ListView lv: lv.BackColor = Surface; lv.ForeColor = Text; lv.BorderStyle = BorderStyle.None; DarkScroll(lv); break;
            case ListBox lb: lb.BackColor = Surface; lb.ForeColor = Text; DarkScroll(lb); StyleListBox(lb); break;
            case Label l when l.Tag as string == "muted": l.ForeColor = Muted; break;
            case Label l when l.Tag as string == "heading": l.ForeColor = Text; l.Font = Heading; break;
            case Label l: l.ForeColor = Text; break;
        }
        if (root is ScrollableControl { AutoScroll: true }) DarkScroll(root);
        foreach (Control c in root.Controls) Apply(c);
    }

    /// <summary>Rows in the theme's colours instead of Windows' blue highlight.</summary>
    static void StyleListBox(ListBox lb)
    {
        if (lb.DrawMode != DrawMode.Normal) return;
        lb.DrawMode = DrawMode.OwnerDrawFixed;
        lb.ItemHeight = Body.Height + 9;
        lb.DrawItem += (_, e) =>
        {
            using (var bg = new SolidBrush(Surface)) e.Graphics.FillRectangle(bg, e.Bounds);
            if (e.Index < 0) return;
            if ((e.State & DrawItemState.Selected) != 0)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var row = e.Bounds; row.Inflate(-1, -1);
                using var sel = new SolidBrush(Select);
                using var path = Round(row, 5);
                e.Graphics.FillPath(sel, path);
            }
            var r = e.Bounds; r.Inflate(-7, 0);
            TextRenderer.DrawText(e.Graphics, lb.GetItemText(lb.Items[e.Index]), Body, r, Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
    }

    /// <summary>The colour behind a control: the nearest card's fill or solid parent background.</summary>
    public static Color ParentFill(Control c)
    {
        for (var p = c.Parent; p != null; p = p.Parent)
        {
            if (p is Card card) return card.Fill;
            if (p.BackColor.A == 255) return p.BackColor;
        }
        return Back;
    }

    /// <summary>Scrollbars to match the theme (Windows 10 1809+ and Windows 11); harmless elsewhere.</summary>
    public static void DarkScroll(Control c)
    {
        if (c.IsHandleCreated) DarkScroll(c.Handle);
        c.HandleCreated += (_, _) => DarkScroll(c.Handle);
    }

    public static void DarkScroll(IntPtr hwnd)
    {
        if (!DarkSupported) return;
        try { AllowDarkModeForWindow(hwnd, !Current.Light); SetWindowTheme(hwnd, Current.Light ? "Explorer" : "DarkMode_Explorer", null); } catch { }
    }

    static bool DarkSupported => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763);

    /// <summary>Lets native parts (scrollbars, dropdown lists) use Windows' dark style. Call once at startup.</summary>
    public static void EnableDarkMode()
    {
        if (!DarkSupported) return;
        try { SetPreferredAppMode(1); } catch { }   // 1 = allow dark
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string? app, string? idList);
    [DllImport("uxtheme.dll", EntryPoint = "#133")] static extern bool AllowDarkModeForWindow(IntPtr hwnd, bool allow);
    [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int SetPreferredAppMode(int mode);

    public static void DarkTitleBar(Form f)
    {
        f.HandleCreated += (_, _) => PaintTitleBar(f);
    }

    static void PaintTitleBar(Form f)
    {
        if (!f.IsHandleCreated || f.FormBorderStyle == FormBorderStyle.None) return;
        try
        {
            int on = Current.Light ? 0 : 1;
            DwmSetWindowAttribute(f.Handle, 20, ref on, sizeof(int));          // dark mode
            int round = 2;
            DwmSetWindowAttribute(f.Handle, 33, ref round, sizeof(int));       // rounded corners (Win11)
            int caption = ColorTranslator.ToWin32(Back);
            DwmSetWindowAttribute(f.Handle, 35, ref caption, sizeof(int));     // caption colour (Win11)
            int border = ColorTranslator.ToWin32(Border);
            DwmSetWindowAttribute(f.Handle, 34, ref border, sizeof(int));      // border colour (Win11)
        }
        catch { }
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>The lantern icon, read from the exe's own resources (not the Windows icon cache, which can show an old icon).</summary>
    public static Icon? AppIcon()
    {
        try
        {
            using var st = typeof(Theme).Assembly.GetManifestResourceStream("app.ico");
            return st is null ? Icon.ExtractAssociatedIcon(Environment.ProcessPath!) : new Icon(st);
        }
        catch { return null; }
    }

    /// <summary>The Hireling logo: a black-iron lantern with a blue arcane flame (drawn on a 120x120 grid).</summary>
    public static void DrawLantern(Graphics g, RectangleF r)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var state = g.Save();
        float k = Math.Min(r.Width, r.Height) / 120f;
        g.TranslateTransform(r.X + (r.Width - 120 * k) / 2, r.Y + (r.Height - 120 * k) / 2);
        g.ScaleTransform(k, k);
        var iron = Color.FromArgb(107, 111, 122);
        using (var glowPath = new GraphicsPath())
        {
            glowPath.AddEllipse(12, 14, 96, 96);
            using var glow = new PathGradientBrush(glowPath)
            {
                CenterColor = Color.FromArgb(140, 61, 139, 255),
                SurroundColors = new[] { Color.FromArgb(0, 61, 139, 255) },
                CenterPoint = new PointF(60, 62),
            };
            g.FillPath(glow, glowPath);
        }
        using (var handle = new Pen(iron, 4)) g.DrawArc(handle, 48, 14, 24, 24, 180, 180);
        using var ironBrush = new SolidBrush(iron);
        using (var cap = Round(new RectangleF(40, 30, 40, 8), 3)) g.FillPath(ironBrush, cap);
        var body = new[] { new PointF(42, 38), new PointF(78, 38), new PointF(74, 84), new PointF(46, 84) };
        using (var glass = new SolidBrush(Color.FromArgb(19, 34, 53))) g.FillPolygon(glass, body);
        using (var flame = new SolidBrush(Color.FromArgb(95, 180, 255))) g.FillEllipse(flame, 51, 48, 18, 28);
        using (var core = new SolidBrush(Color.FromArgb(228, 244, 255))) g.FillEllipse(core, 56, 59, 8, 14);
        using (var bar = new Pen(Color.FromArgb(140, iron), 1.5f)) { g.DrawLine(bar, 51, 38, 53, 84); g.DrawLine(bar, 69, 38, 67, 84); }
        using (var frame = new Pen(iron, 3) { LineJoin = LineJoin.Round }) g.DrawPolygon(frame, body);
        using (var foot = Round(new RectangleF(38, 84, 44, 8), 3)) g.FillPath(ironBrush, foot);
        g.Restore(state);
    }

    /// <summary>Owner-draw a ListView: clean headers, thin lines between rows, tinted selection, rounded checkboxes.</summary>
    /// <param name="badge">Cells that get a coloured badge or dot instead of plain text.</param>
    /// <param name="paint">Draws a cell itself and returns true, or returns false to leave it to us.</param>
    /// <param name="fitLast">Share the list's width between its columns. Off when the page lays its columns out itself.</param>
    public static void StyleListView(ListView lv, Func<ListViewItem, int, Badge?>? badge = null, Func<Graphics, ListViewItem, int, Rectangle, Color, bool>? paint = null, bool fitLast = true)
    {
        lv.OwnerDraw = true;
        lv.DrawColumnHeader += (_, e) =>
        {
            using var bg = new SolidBrush(Surface);
            e.Graphics.FillRectangle(bg, e.Bounds);
            using var line = new Pen(Border);
            e.Graphics.DrawLine(line, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            var r = e.Bounds; r.Inflate(-8, 0);
            if (r.Width <= 0) return;   // a hidden column
            if (e.ColumnIndex == 0 && lv.CheckBoxes) r = new Rectangle(r.X + 24, r.Y, r.Width - 24, r.Height);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text, Small, r, Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        };
        lv.DrawItem += (_, e) => e.DrawDefault = false;
        lv.DrawSubItem += (_, e) =>
        {
            if (e.Item == null || e.SubItem == null || e.Bounds.Width <= 0) return;
            var g = e.Graphics;
            var selected = e.Item.Selected;
            using (var bg = new SolidBrush(Surface)) g.FillRectangle(bg, e.Bounds);
            using (var line = new Pen(Field)) g.DrawLine(line, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            if (selected)
            {
                // one rounded highlight across the whole row, clipped to this cell
                var row = e.Item.Bounds; row.Inflate(-3, -2);
                var state = g.Save();
                g.SetClip(e.Bounds);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var sel = new SolidBrush(Select);
                using var path = Round(row, 6);
                g.FillPath(sel, path);
                g.Restore(state);
            }
            var r = e.Bounds;
            if (e.ColumnIndex == 0 && lv.CheckBoxes)
            {
                var box = new Rectangle(r.X + 8, r.Y + (r.Height - 16) / 2, 16, 16);
                DrawCheck(g, box, e.Item.Checked);
                r = new Rectangle(box.Right + 8, r.Y, r.Width - (box.Right + 8 - r.X), r.Height);
            }
            else r.Inflate(-8, 0);
            if (badge?.Invoke(e.Item, e.ColumnIndex) is { } mark) { Badges.Draw(g, mark, r, selected ? Text : Muted); return; }
            if (paint?.Invoke(g, e.Item, e.ColumnIndex, r, selected ? Text : Muted) == true) return;
            var text = e.SubItem.Text;
            var color = e.ColumnIndex == 0 ? Text : (text.StartsWith('●') ? Good : (selected ? Text : Muted));
            TextRenderer.DrawText(g, text, e.ColumnIndex == 0 ? BodyBold : Body, r, color,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        };
        lv.ItemChecked += (_, e) => lv.Invalidate(e.Item.Bounds);
        lv.SelectedIndexChanged += (_, _) => lv.Invalidate();

        // Columns share the list's width in the proportions they were given, or that you drag them to.
        int[] share = Array.Empty<int>(); bool fitting = false;
        void Fit()
        {
            int n = lv.Columns.Count, w = lv.ClientSize.Width;
            if (n == 0 || w < 50 || fitting) return;
            if (share.Length != n) share = lv.Columns.Cast<ColumnHeader>().Select(c => Math.Max(1, c.Width)).ToArray();
            fitting = true;
            long sum = share.Sum(); int left = w;
            for (int i = 0; i < n; i++)
            {
                int cw = i == n - 1 ? left : (int)(w * (long)share[i] / sum);
                left -= cw;
                if (lv.Columns[i].Width != cw) lv.Columns[i].Width = cw;
            }
            fitting = false;
        }
        if (fitLast)
        {
            lv.Resize += (_, _) => Fit();
            lv.HandleCreated += (_, _) => Fit();
            lv.ColumnWidthChanged += (_, e) =>
            {
                if (fitting || !lv.IsHandleCreated || e.ColumnIndex >= lv.Columns.Count - 1) return;
                share = Array.Empty<int>();
                // Dragging one column only takes from, or gives to, the last one.
                fitting = true;
                int others = lv.Columns.Cast<ColumnHeader>().Take(lv.Columns.Count - 1).Sum(c => c.Width);
                lv.Columns[lv.Columns.Count - 1].Width = Math.Max(60, lv.ClientSize.Width - others);
                fitting = false;
            };
        }
        typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(lv, true);
        var rows = new ImageList { ImageSize = new Size(1, 34) }; // taller rows
        lv.SmallImageList = rows;
        lv.Disposed += (_, _) => rows.Dispose();
    }

    public static void DrawCheck(Graphics g, Rectangle box, bool on)
    {
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Round(box, 4);
        using (var fill = new SolidBrush(on ? Gold : Field)) g.FillPath(fill, path);
        using (var p = new Pen(on ? Gold : Border, 1.2f)) g.DrawPath(p, path);
        if (on)
        {
            using var tick = new Pen(Current.OnAccent, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            float s = box.Width / 16f;
            g.DrawLines(tick, new[] { new PointF(box.X + 4 * s, box.Y + 8.5f * s), new PointF(box.X + 7 * s, box.Y + 11.5f * s), new PointF(box.X + 12.5f * s, box.Y + 5 * s) });
        }
        g.SmoothingMode = old;
    }
}

/// <summary>
/// ListView whose checkbox area (left edge of each row) is handled by us: one click = one toggle,
/// no accidental double-click launches, no selection change. The native hit area didn't line up
/// with the drawn box, which made ticking unreliable.
/// </summary>
sealed class PartyListView : HintListView
{
    public const int CheckZone = 34;
    const int WM_LBUTTONDOWN = 0x0201, WM_LBUTTONDBLCLK = 0x0203;

    protected override void WndProc(ref Message m)
    {
        if (CheckBoxes && (m.Msg == WM_LBUTTONDOWN || m.Msg == WM_LBUTTONDBLCLK))
        {
            long lp = m.LParam.ToInt64();
            var pt = new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF));
            var item = GetItemAt(pt.X, pt.Y);
            if (item != null && pt.X - item.Bounds.Left < CheckZone)
            {
                item.Checked = !item.Checked;
                Focus();
                return; // swallow: no native toggle, no selection, no double-click
            }
        }
        base.WndProc(ref m);
    }
}

/// <summary>Rounded, flat button. Primary = crimson call to action; Quiet = outline for lesser actions; IsTab = navigation pill; IsSide = a line in the sidebar.
/// Glyph adds an icon from the Windows icon font; with no Text it becomes a square icon button.</summary>
sealed class RoundButton : Button
{
    bool _hover, _down;
    string? _glyph;
    public bool Primary { get; set; }
    public bool Quiet { get; set; }
    public bool Active { get; set; }
    public bool IsTab { get; set; }
    public bool IsSide { get; set; }
    /// <summary>A small arrow at the right: pressing it opens a menu.</summary>
    public bool DropArrow { get; set; }
    public string? Glyph { get => _glyph; set { _glyph = value; Invalidate(); } }

    Font GlyphFont => Icons.Font(Font.SizeInPoints * 0.95f);
    int GlyphWidth => Glyph == null ? 0 : TextRenderer.MeasureText(Glyph, GlyphFont, Size.Empty, TextFormatFlags.NoPadding).Width;

    public override Size GetPreferredSize(Size proposedSize) => SizeFor(Text, MinimumSize);

    /// <summary>How big the button would be with this text, without changing it.</summary>
    public Size SizeFor(string text, Size minimum)
    {
        var t = string.IsNullOrEmpty(text) ? Size.Empty : TextRenderer.MeasureText(text, Font);
        int gw = GlyphWidth;
        int w = Padding.Horizontal + t.Width + gw + (gw > 0 && t.Width > 0 ? 8 : 0) + (DropArrow ? ArrowWidth : 0);
        int h = Math.Max(t.Height, Font.Height) + Padding.Vertical;
        if (t.Width == 0) w = Math.Max(h, minimum.Height);
        return new Size(Math.Max(w, minimum.Width), Math.Max(h, minimum.Height));
    }

    int ArrowWidth => Font.Height;

    public RoundButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        Padding = new Padding(14, 4, 14, 4);
        Margin = new Padding(3);
        AutoSize = true;
        MinimumSize = new Size(0, 34);
        Font = Theme.Body;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    void PaintSide(Graphics g)
    {
        var r = new RectangleF(0.5f, 2.5f, Width - 1.5f, Height - 5.5f);
        var fill = Active ? Theme.Field : _hover ? Theme.Surface : Color.Transparent;
        using (var path = Theme.Round(r, 8))
        {
            if (fill.A > 0) { using var b = new SolidBrush(fill); g.FillPath(b, path); }
            if (Focused && ShowFocusCues) { using var p = new Pen(Theme.Gold); g.DrawPath(p, path); }
        }
        var ink = Active || _hover ? Theme.Text : Theme.Muted;
        bool bare = string.IsNullOrEmpty(Text);
        int gw = GlyphWidth, x = bare ? (Width - gw) / 2 : 12;
        TextRenderer.DrawText(g, Glyph, GlyphFont, new Rectangle(x, 0, gw + 2, Height), Active ? Theme.Gold : ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        if (!bare)
            TextRenderer.DrawText(g, Text, Font, new Rectangle(12 + Font.Height + 9, 0, Width - 12 - Font.Height - 9, Height), ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }

    static Color ParentBack(Control c)
    {
        for (var p = c.Parent; p != null; p = p.Parent)
        {
            if (p is Card card) return card.Fill;
            if (p.BackColor.A == 255) return p.BackColor;
        }
        return Theme.Back;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(ParentBack(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (IsSide) { PaintSide(g); return; }
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Color fill, border, text;
        if (Primary)
        {
            fill = !Enabled ? Theme.Current.PrimaryOff : _down ? Theme.Crimson : _hover ? Theme.CrimsonHot : Theme.Crimson;
            border = Color.Transparent;
            text = Enabled ? Color.White : Theme.Muted;
        }
        else if (IsTab)
        {
            fill = Active ? Theme.Field : _hover ? Theme.Surface : Color.Transparent;
            border = Color.Transparent;
            text = Active || _hover ? Theme.Text : Theme.Muted;
        }
        else if (Quiet)
        {
            fill = !Enabled ? Color.Transparent : _down ? Theme.Field : _hover ? Theme.Surface : Color.Transparent;
            border = Enabled ? (_hover ? Theme.Muted : Theme.Border) : Theme.Surface;
            text = !Enabled ? Theme.Disabled : _hover ? Theme.Text : Theme.Muted;
        }
        else
        {
            fill = !Enabled ? Theme.Surface : _down ? Theme.Border : _hover ? Theme.FieldHover : Theme.Field;
            border = Enabled ? Theme.Border : Theme.Surface;
            text = Enabled ? Theme.Text : Theme.Disabled;
        }
        using (var path = Theme.Round(r, 8))
        {
            if (fill.A > 0) { using var b = new SolidBrush(fill); g.FillPath(b, path); }
            if (Focused && ShowFocusCues) border = Primary ? Theme.Text : Theme.Gold;
            if (border.A > 0) { using var p = new Pen(border); g.DrawPath(p, path); }
        }
        if (DropArrow)
            TextRenderer.DrawText(g, Icons.ChevronDown, Icons.Font(Font.SizeInPoints * 0.75f), new Rectangle(Width - Padding.Right - ArrowWidth + 4, 0, ArrowWidth, Height), text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        int room = Width - (DropArrow ? ArrowWidth : 0);
        if (IsTab && Active)
        {
            using var gold = new SolidBrush(Theme.Gold);
            using var bar = Theme.Round(new RectangleF(Width / 2f - 14, Height - 5, 28, 3), 1.5f);
            g.FillPath(gold, bar);
        }
        if (Glyph == null)
        {
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, room, Height), text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            return;
        }
        int tw = string.IsNullOrEmpty(Text) ? 0 : TextRenderer.MeasureText(Text, Font).Width;
        int gw = GlyphWidth, gap = tw > 0 ? 8 : 0;
        int x = (room - (gw + gap + tw)) / 2;
        var glyphColor = !Primary && Enabled && Active ? Theme.Gold : text;
        TextRenderer.DrawText(g, Glyph, GlyphFont, new Rectangle(x, 0, gw + 2, Height - (IsTab ? 2 : 0)), glyphColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        if (tw > 0)
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x + gw + gap, 0, tw + 4, Height), text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }
}

/// <summary>Rounded surface that hosts content (lists, input fields).</summary>
class Card : Panel
{
    public int Radius { get; set; } = 10;
    Color _fill = Theme.Surface;
    /// <summary>Card colour; also its BackColor, so labels and panels inside blend in.</summary>
    public Color Fill { get => _fill; set { _fill = value; BackColor = value; Invalidate(); } }
    public Color Stroke { get; set; } = Theme.Border;

    public Card()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Padding = new Padding(6);
        BackColor = _fill;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Color outside = Theme.Back;
        for (var p = Parent; p != null; p = p.Parent)
        {
            if (p is Card c) { outside = c.Fill; break; }
            if (p.BackColor.A == 255) { outside = p.BackColor; break; }
        }
        g.Clear(outside);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Radius);
        using (var b = new SolidBrush(Fill)) g.FillPath(b, path);
        using (var pen = new Pen(Stroke)) g.DrawPath(pen, path);
    }

    /// <summary>Wraps a borderless TextBox/NumericUpDown in a rounded input well.</summary>
    public static Card Field(Control inner, int width = 0)
    {
        var c = new Card { Fill = Theme.Field, Radius = 7, Padding = new Padding(9, 7, 9, 4), Height = Theme.Body.Height + 15, Margin = new Padding(3) };
        if (width > 0) c.Width = width; else c.Dock = DockStyle.Fill;
        inner.Dock = DockStyle.Fill;
        inner.Margin = Padding.Empty;
        if (inner is TextBox { Multiline: false } t) t.AutoSize = false;   // the whole well, so tails of letters like g aren't cut off
        c.Controls.Add(inner);
        inner.GotFocus += (_, _) => { c.Stroke = Theme.Gold; c.Invalidate(); };
        inner.LostFocus += (_, _) => { c.Stroke = Theme.Border; c.Invalidate(); };
        c.Click += (_, _) => inner.Focus();
        return c;
    }
}

/// <summary>Checkbox with a rounded gold box.</summary>
sealed class DarkCheckBox : CheckBox
{
    public DarkCheckBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        AutoSize = false; Height = 30; Cursor = Cursors.Hand; Font = Theme.Body;
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Width = TextRenderer.MeasureText(Text, Font).Width + 36;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Color outside = Theme.Back;
        for (var p = Parent; p != null; p = p.Parent)
        {
            if (p is Card c) { outside = c.Fill; break; }
            if (p.BackColor.A == 255) { outside = p.BackColor; break; }
        }
        e.Graphics.Clear(outside);
        Theme.DrawCheck(e.Graphics, new Rectangle(2, (Height - 18) / 2, 18, 18), Checked);
        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(30, 0, Width - 30, Height), Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }
}

/// <summary>Theme colours for context menus.</summary>
sealed class DarkMenuColors : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => Theme.Surface;
    public override Color ImageMarginGradientBegin => Theme.Surface;
    public override Color ImageMarginGradientMiddle => Theme.Surface;
    public override Color ImageMarginGradientEnd => Theme.Surface;
    public override Color MenuBorder => Theme.Border;
    public override Color MenuItemBorder => Theme.Select;
    public override Color MenuItemSelected => Theme.Select;
    public override Color SeparatorDark => Theme.Border;
    public override Color SeparatorLight => Theme.Surface;
}

/// <summary>A server's state, as a line in the sidebar (or only its light when that's narrow): green = up, amber = queue/full, red = down, grey = closed/unknown.</summary>
sealed class ServerLight : Control
{
    readonly ToolTip _tip = new() { InitialDelay = 200, AutoPopDelay = 20000 };
    Func<Color> _dot = () => Theme.Muted;   // looked up when painting, so it follows the theme
    string _label = "Checking...";
    string _prefix = "";

    public string Label => _label;

    /// <summary>Set for secondary lights (e.g. "Lamannia"); their click only re-checks.</summary>
    public string Prefix { get => _prefix; set { _prefix = value; SetLabel(value + ": checking..."); } }
    string ClickHint => _prefix == "" ? "Click to pick which server to show, or to check now." : "Click to check again.";

    public ServerLight()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand; Font = Theme.Body; Dock = DockStyle.Top; Height = Font.Height + 12;
        SetLabel("Checking servers...");
        _tip.SetToolTip(this, ClickHint);
    }

    void SetLabel(string text)
    {
        _label = text;
        AccessibleName = text;
        Invalidate();
    }

    public void SetChecking() { _dot = () => Theme.Muted; SetLabel(_prefix == "" ? "Checking..." : _prefix + ": checking..."); }

    public void SetUnknown(string why)
    {
        if (InvokeRequired) { BeginInvoke(() => SetUnknown(why)); return; }
        _dot = () => Theme.Muted; SetLabel(why); _tip.SetToolTip(this, why + "\n" + ClickHint);
    }

    public void SetHealth(WorldHealth? main, IEnumerable<WorldHealth> all)
    {
        if (InvokeRequired) { BeginInvoke(() => SetHealth(main, all)); return; }
        static (Func<Color>, string) Look(WorldHealth h) => h.State switch
        {
            WorldState.Up => (() => Theme.Good, "online"),
            WorldState.Busy => (() => Theme.Warn, h.Queue > 0 ? $"queue {h.Queue}" : "busy"),
            WorldState.Locked => (() => Theme.Muted, "closed"),
            _ => (() => Theme.Bad, "offline"),
        };
        if (main == null) { SetUnknown("No servers found"); return; }
        var (c, word) = Look(main);
        _dot = c; SetLabel($"{main.Name}: {word}");
        var lines = all.Select(h => $"{h.Name}: {Look(h).Item2}");
        _tip.SetToolTip(this, string.Join("\n", lines) + $"\n\nChecked {DateTime.Now:t}. " + ClickHint);
        Invalidate();
    }

    bool _compact, _hover;
    public bool Compact { get => _compact; set { if (_compact != value) { _compact = value; Invalidate(); } } }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        const TextFormatFlags Line = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        var g = e.Graphics;
        g.Clear(Theme.ParentFill(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (_hover)
        {
            using var b = new SolidBrush(Theme.Surface);
            using var path = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 7);
            g.FillPath(b, path);
        }
        var dot = new RectangleF(_compact ? Width / 2f - 5 : 14, Height / 2f - 5, 10, 10);
        using (var glow = new SolidBrush(Color.FromArgb(60, _dot()))) g.FillEllipse(glow, RectangleF.Inflate(dot, 3, 3));
        using (var b = new SolidBrush(_dot())) g.FillEllipse(b, dot);
        if (_compact) return;
        // "Shadowdale: online" becomes the name on the left and its state on the right.
        int cut = _label.IndexOf(": ", StringComparison.Ordinal), x = 12 + Font.Height + 9, right = Width - 10;
        if (cut > 0)
        {
            var state = _label[(cut + 2)..];
            int w = TextRenderer.MeasureText(state, Font, Size.Empty, Line & ~TextFormatFlags.EndEllipsis).Width + 2;
            TextRenderer.DrawText(g, state, Font, new Rectangle(right - w, 0, w, Height), Theme.Muted, Line);
            right -= w + 6;
        }
        TextRenderer.DrawText(g, cut > 0 ? _label[..cut] : _label, Font, new Rectangle(x, 0, Math.Max(0, right - x), Height), Theme.Text, Line);
    }
}
