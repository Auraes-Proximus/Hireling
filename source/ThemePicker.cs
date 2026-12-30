using System.Drawing.Drawing2D;

namespace DDOLauncher;

/// <summary>Row of small previews, one per colour theme. Click one (or use the arrow keys) to switch.</summary>
sealed class ThemePicker : FlowLayoutPanel
{
    bool _syncing;
    /// <summary>The user picked a theme (its Id).</summary>
    public event Action<string>? Picked;

    public ThemePicker()
    {
        AutoSize = true; WrapContents = true; Margin = Padding.Empty; MaximumSize = new Size(4 * (ThemeTile.TileWidth + 10), 0);
        foreach (var p in Palette.All)
        {
            var tile = new ThemeTile(p);
            tile.CheckedChanged += (_, _) => { if (tile.Checked && !_syncing) Picked?.Invoke(p.Id); };
            Controls.Add(tile);
        }
    }

    /// <summary>Marks a theme as the current one without raising Picked.</summary>
    public void Show(string id)
    {
        _syncing = true;
        try { foreach (ThemeTile t in Controls) t.Checked = t.Palette.Id == Palette.Find(id).Id; }
        finally { _syncing = false; }
    }
}

/// <summary>A tiny picture of Hireling in one theme. It's a radio button underneath, so the keyboard and screen readers work.</summary>
sealed class ThemeTile : RadioButton
{
    public const int TileWidth = 132;
    const int PictureHeight = 66;
    bool _hover;
    public Palette Palette { get; }

    public ThemeTile(Palette p)
    {
        Palette = p;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        AutoSize = false; Size = new Size(TileWidth, PictureHeight + 28); Margin = new Padding(3, 3, 7, 5);
        Cursor = Cursors.Hand; Font = Theme.Body;
        Text = p == Palette.All[0] ? p.Name + " (default)" : p.Name;
        AccessibleName = Text;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.ParentFill(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float k = Width / (float)TileWidth;   // drawn at 132 wide, scaled for high-DPI screens
        float picH = PictureHeight * k;
        var state = g.Save();
        g.ScaleTransform(k, k);

        void Fill(Color c, float x, float y, float w, float h, float radius)
        {
            using var b = new SolidBrush(c);
            using var path = Theme.Round(new RectangleF(x, y, w, h), radius);
            g.FillPath(b, path);
        }
        var p = Palette;
        Fill(p.Back, 2, 2, TileWidth - 4, PictureHeight - 4, 7);
        Fill(p.Accent, 10, 9, 34, 5, 2.5f);          // title
        Fill(p.Muted, 50, 10, 22, 3, 1.5f);          // tabs
        Fill(p.Muted, 78, 10, 22, 3, 1.5f);
        Fill(p.Surface, 9, 20, TileWidth - 18, 23, 4);   // list with a highlighted row
        Fill(p.Select, 12, 23, TileWidth - 24, 8, 2.5f);
        Fill(p.Text, 17, 25.5f, 40, 3, 1.5f);
        Fill(p.Muted, 17, 36, 54, 3, 1.5f);
        Fill(p.Primary, 9, 48, 40, 10, 4);           // main button and a plain one
        Fill(p.Field, 54, 48, 28, 10, 4);
        g.Restore(state);

        var ring = Checked ? Theme.Gold : Focused || _hover ? Theme.Muted : Theme.Border;
        using (var pen = new Pen(ring, Checked ? 2.5f : 1.2f))
        using (var path = Theme.Round(new RectangleF(1.5f, 1.5f, Width - 3.5f, picH - 3.5f), 8 * k))
            g.DrawPath(pen, path);
        if (Checked)
        {
            int d = (int)(18 * k);
            Theme.DrawCheck(g, new Rectangle(Width - d - (int)(7 * k), (int)(picH - d - 6 * k), d, d), true);
        }
        var name = new Rectangle(0, (int)picH, Width, Height - (int)picH);
        TextRenderer.DrawText(g, Text, Font, name, Checked ? Theme.Gold : Theme.Text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, name, Theme.Text, Theme.ParentFill(this));
    }
}
