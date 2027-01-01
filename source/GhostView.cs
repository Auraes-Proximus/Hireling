using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace DDOLauncher;

/// <summary>
/// Ghost view: a see-through window at in-game size that shows a layout's windows and hotbars as outlines you can
/// drag, resize and nudge, over a running DDO window, a monitor or a screenshot. It never touches the game itself:
/// it's an ordinary window on top, and the result is saved to a normal .layout file.
/// </summary>
sealed class GhostForm : Form
{
    DdoLayout _layout;
    Size _screen;                       // the layout's screen size in pixels
    Image? _shot;
    bool _showAll, _clickThrough;
    LayoutElement? _sel, _hover;
    enum DragMode { None, Move, Resize }
    DragMode _drag;
    Point _dragFrom;
    RectangleF _dragStartPx;
    readonly List<float> _guideX = new(), _guideY = new();
    readonly Stack<List<(System.Xml.Linq.XElement El, string Id, float X, float Y, float W, float H)>> _undo = new();
    readonly GhostToolbar _bar;
    const int Handle_ = 12;

    /// <summary>Raised after any move, resize or undo.</summary>
    public event Action? Changed;
    public bool Dirty { get; private set; }
    public Size ScreenSize => _screen;

    public GhostForm(DdoLayout layout, Size screen, bool showAll, Action save, Action<Size> useSize)
    {
        _layout = layout; _screen = screen; _showAll = showAll;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(10, 12, 16);
        DoubleBuffered = true;
        KeyPreview = true;
        Text = "Hireling ghost view";
        Opacity = 0.75;
        Cursor = Cursors.Default;
        _bar = new GhostToolbar(this, save, useSize);
        _bar.SetShowAllBox(showAll);
        Shown += (_, _) => { _bar.Show(this); _bar.PlaceDefault(); };
    }

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80; /* WS_EX_TOOLWINDOW: not in Alt+Tab */ return cp; }
    }

    // ---------- Setup from the toolbar ----------

    public void SetLayout(DdoLayout layout, Size screen)
    {
        _layout = layout; _shown = null; _screen = screen; _sel = _hover = null; _multi.Clear(); _undo.Clear(); Dirty = false;
        _bar.UpdateInfo();
        Invalidate();
    }

    public void SetShowAll(bool on) { _showAll = on; _shown = null; if (!on) { _multi.RemoveWhere(x => !IsShownEl(new LayoutElement(x))); if (_sel != null && !_multi.Contains(_sel.El)) _sel = Selected().FirstOrDefault(); } Invalidate(); }

    public void SetBackgroundImage(Image? img) { _shot?.Dispose(); _shot = img; Invalidate(); }
    public Image? Screenshot => _shot;

    public void SetClickThrough(bool on)
    {
        _clickThrough = on;
        if (on && Opacity >= 1) Opacity = 0.99;   // click-through needs a layered window
        if (!IsHandleCreated) return;
        int ex = GetWindowLong(Handle, -20);
        ex = on ? ex | 0x20 | 0x80000 : ex & ~0x20;   // WS_EX_TRANSPARENT (| WS_EX_LAYERED)
        SetWindowLong(Handle, -20, ex);
        if (on) { _hover = null; Invalidate(); }
    }

    public void SetOpacity(double o) { Opacity = _clickThrough ? Math.Min(o, 0.99) : o; }

    /// <summary>Covers <paramref name="area"/> (a game window's inside) exactly, or centres the layout on a monitor.</summary>
    public void PlaceOver(Rectangle area, bool exact)
    {
        Rectangle r;
        if (exact) r = area;
        else if (_screen.Width <= area.Width && _screen.Height <= area.Height)
            r = new Rectangle(area.X + (area.Width - _screen.Width) / 2, area.Y + (area.Height - _screen.Height) / 2, _screen.Width, _screen.Height);
        else
        {
            float k = Math.Min((float)area.Width / _screen.Width, (float)area.Height / _screen.Height);
            int w = (int)(_screen.Width * k), h = (int)(_screen.Height * k);
            r = new Rectangle(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h);
        }
        Bounds = r;
        Invalidate();
    }

    // ---------- Geometry ----------

    float Sx => ClientSize.Width / (float)_screen.Width;
    float Sy => ClientSize.Height / (float)_screen.Height;

    RectangleF Px(LayoutElement e) => new(e.X * _screen.Width, e.Y * _screen.Height, e.W * _screen.Width, e.H * _screen.Height);
    void SetPx(LayoutElement e, RectangleF r)
    {
        // A second version of the same display (see SharedSpots) goes along with it.
        var old = Px(e);
        foreach (var t in Shared().Where(p => p.Value.El == e.El).Select(p => new LayoutElement(p.Key)).ToList())
        {
            bool sameTop = Math.Abs(t.Y - e.Y) < 0.002f;
            t.X += (r.X + r.Width / 2 - old.X - old.Width / 2) / _screen.Width;
            t.Y += (sameTop ? r.Top - old.Top : r.Bottom - old.Bottom) / _screen.Height;
        }
        e.X = r.X / _screen.Width; e.Y = r.Y / _screen.Height;
        e.W = r.Width / _screen.Width; e.H = r.Height / _screen.Height;
    }
    RectangleF Disp(RectangleF px) => new(px.X * Sx, px.Y * Sy, px.Width * Sx, px.Height * Sy);

    bool IsShownEl(LayoutElement e) => e.W > 0 && e.H > 0 && (e.IsHotbar || _showAll || DdoLayout.IsHud(e.Id));
    // Asked for on every mouse move and repaint, so it's kept until the layout, "show every window" or an undo changes it.
    // Moving and resizing don't: each item reads its position straight from the layout.
    List<LayoutElement>? _shown;
    List<LayoutElement> Shown_()
    {
        if (_shown != null) return _shown;
        _shared = null;
        return _shown = _layout.Elements.Where(e => IsShownEl(e) && !Shared().ContainsKey(e.El)).ToList();
    }
    Dictionary<System.Xml.Linq.XElement, LayoutElement>? _shared;
    Dictionary<System.Xml.Linq.XElement, LayoutElement> Shared() => _shared ??= _layout.SharedSpots();

    LayoutElement? HitTest(Point p) =>
        Shown_().Where(e => Disp(Px(e)).Contains(p)).OrderBy(e => e.IsHotbar ? 0 : 1).ThenBy(e => e.W * e.H).FirstOrDefault();

    RectangleF HandleRect(LayoutElement e)
    {
        var d = Disp(Px(e));
        return new RectangleF(d.Right - Handle_, d.Bottom - Handle_, Handle_, Handle_);
    }

    // ---------- Undo ----------

    void Snapshot()
    {
        _undo.Push(_layout.Elements.Select(e => (e.El, e.Id, e.X, e.Y, e.W, e.H)).ToList());
        if (_undo.Count > 300) { var keep = _undo.Take(200).Reverse().ToList(); _undo.Clear(); foreach (var s in keep) _undo.Push(s); }
    }

    public bool CanUndo => _undo.Count > 0;

    public void Undo()
    {
        if (_undo.Count == 0) return;
        foreach (var (el, id, x, y, w, h) in _undo.Pop())
        {
            var e = new LayoutElement(el);
            el.SetAttributeValue("ID", id);   // turning a bar changes its ID
            e.X = x; e.Y = y; e.W = w; e.H = h;
        }
        _shown = null;
        Dirty = true; Changed?.Invoke(); _bar.UpdateInfo(); Invalidate();
    }

    // ---------- Selection ----------

    readonly HashSet<System.Xml.Linq.XElement> _multi = new();
    Rectangle? _band;                       // rubber-band selection box (display coords)
    Point _bandFrom;
    Dictionary<System.Xml.Linq.XElement, RectangleF> _groupStart = new();
    int _grid;                              // grid size in layout pixels, 0 = off

    bool IsSelected(LayoutElement e) => _multi.Contains(e.El);
    List<LayoutElement> Selected() => Shown_().Where(IsSelected).ToList();

    void SelectOnly(LayoutElement? e)
    {
        _multi.Clear(); _sel = e;
        if (e != null) _multi.Add(e.El);
    }

    public int SelectedCount => _multi.Count;
    public void SetGrid(int px) { _grid = Math.Max(0, px); Invalidate(); }

    // ---------- Mouse and keys ----------

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        bool ctrl = (ModifierKeys & Keys.Control) != 0;
        _drag = DragMode.None;
        if (!ctrl && _multi.Count == 1 && _sel != null && !_sel.IsHotbar && HandleRect(_sel).Contains(e.Location)) _drag = DragMode.Resize;
        else
        {
            var hit = HitTest(e.Location);
            if (hit == null)
            {
                if (!ctrl) SelectOnly(null);
                _band = new Rectangle(e.Location, Size.Empty); _bandFrom = e.Location;
                Capture = true;
            }
            else if (ctrl)
            {
                if (!_multi.Remove(hit.El)) { _multi.Add(hit.El); _sel = hit; }
                else if (_sel?.El == hit.El) _sel = Selected().FirstOrDefault();
            }
            else
            {
                if (!IsSelected(hit)) SelectOnly(hit); else _sel = hit;
                _drag = DragMode.Move;
            }
        }
        if (_drag != DragMode.None && _sel != null)
        {
            Snapshot();
            _dragFrom = e.Location;
            _dragStartPx = Px(_sel);
            _groupStart = Selected().ToDictionary(x => x.El, Px);
            Capture = true;
        }
        _bar.UpdateInfo();
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_band != null)
        {
            _band = Rectangle.FromLTRB(Math.Min(_bandFrom.X, e.X), Math.Min(_bandFrom.Y, e.Y), Math.Max(_bandFrom.X, e.X), Math.Max(_bandFrom.Y, e.Y));
            Invalidate();
            return;
        }
        if (_drag != DragMode.None && _sel != null)
        {
            float dx = (e.X - _dragFrom.X) / Sx, dy = (e.Y - _dragFrom.Y) / Sy;
            bool snap = (ModifierKeys & Keys.Alt) == 0;
            _guideX.Clear(); _guideY.Clear();
            if (_drag == DragMode.Move)
            {
                // Move the whole selection as one block, snapping the block's edges.
                var box = Union(_groupStart.Values);
                var r = box; r.X += dx; r.Y += dy;
                if (snap) r = _grid > 0 ? SnapToGrid(r) : SnapMove(r);
                r.X = Math.Clamp(r.X, 0, Math.Max(0, _screen.Width - r.Width));
                r.Y = Math.Clamp(r.Y, 0, Math.Max(0, _screen.Height - r.Height));
                float mx = MathF.Round(r.X - box.X), my = MathF.Round(r.Y - box.Y);
                foreach (var x in Selected())
                    if (_groupStart.TryGetValue(x.El, out var s)) SetPx(x, new RectangleF(MathF.Round(s.X + mx), MathF.Round(s.Y + my), s.Width, s.Height));
            }
            else
            {
                var r = _dragStartPx;
                r.Width = Math.Max(20, r.Width + dx); r.Height = Math.Max(12, r.Height + dy);
                if (snap)
                {
                    if (_grid > 0) { r.Width = Math.Max(_grid, MathF.Round((r.X + r.Width) / _grid) * _grid - r.X); r.Height = Math.Max(_grid, MathF.Round((r.Y + r.Height) / _grid) * _grid - r.Y); }
                    else r = SnapResize(r);
                }
                r.Width = Math.Min(r.Width, _screen.Width - r.X); r.Height = Math.Min(r.Height, _screen.Height - r.Y);
                SetPx(_sel, new RectangleF(MathF.Round(r.X), MathF.Round(r.Y), MathF.Round(r.Width), MathF.Round(r.Height)));
            }
            Dirty = true;
            _bar.UpdateInfo();
            Invalidate();
            return;
        }
        var over = HitTest(e.Location);
        Cursor = _multi.Count == 1 && _sel != null && !_sel.IsHotbar && HandleRect(_sel).Contains(e.Location) ? Cursors.SizeNWSE : over != null ? Cursors.SizeAll : Cursors.Default;
        if (over?.El != _hover?.El) { _hover = over; Invalidate(); }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_band is { } band)
        {
            _band = null; Capture = false;
            if (band.Width > 3 || band.Height > 3)
                foreach (var x in Shown_().Where(x => Rectangle.Round(Disp(Px(x))).IntersectsWith(band)))
                    if (_multi.Add(x.El)) _sel ??= x;
            _bar.UpdateInfo(); Invalidate();
            return;
        }
        if (_drag != DragMode.None) { _drag = DragMode.None; Capture = false; _guideX.Clear(); _guideY.Clear(); Changed?.Invoke(); Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hover != null) { _hover = null; Invalidate(); } }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) { if (_multi.Count > 0) { SelectOnly(null); _bar.UpdateInfo(); Invalidate(); } else Close(); return; }
        if (e.Control && e.KeyCode == Keys.Z) { Undo(); return; }
        if (e.Control && e.KeyCode == Keys.A) { foreach (var x in Shown_()) { _multi.Add(x.El); _sel ??= x; } _bar.UpdateInfo(); Invalidate(); return; }
        if (_multi.Count == 0) return;
        if (e.KeyCode == Keys.R && !e.Control && !e.Alt) { TurnSelected(); e.Handled = true; return; }
        int step = e.Shift ? 10 : _grid > 0 ? _grid : 1;
        (int dx, int dy) = e.KeyCode switch { Keys.Left => (-step, 0), Keys.Right => (step, 0), Keys.Up => (0, -step), Keys.Down => (0, step), _ => (0, 0) };
        if (dx == 0 && dy == 0) return;
        Snapshot();
        var sel = Selected();
        var box = Union(sel.Select(Px));
        float mx = Math.Clamp(box.X + dx, 0, Math.Max(0, _screen.Width - box.Width)) - box.X;
        float my = Math.Clamp(box.Y + dy, 0, Math.Max(0, _screen.Height - box.Height)) - box.Y;
        foreach (var x in sel) { var r = Px(x); r.X += mx; r.Y += my; SetPx(x, r); }
        Dirty = true; Changed?.Invoke(); _bar.UpdateInfo(); Invalidate();
        e.Handled = true;
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if ((keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down)
        {
            OnKeyDown(new KeyEventArgs(keyData));
            return true;
        }
        return base.ProcessDialogKey(keyData);
    }

    // ---------- Line up and spread out ----------

    public enum Align { Left, CenterX, Right, Top, CenterY, Bottom, ScreenCenterX, ScreenCenterY }

    /// <summary>Lines the selected windows up with each other (or with the middle of the screen).</summary>
    public void AlignSelected(Align how)
    {
        var sel = Selected();
        if (sel.Count == 0 || (sel.Count == 1 && how is not (Align.ScreenCenterX or Align.ScreenCenterY))) return;
        Snapshot();
        var box = Union(sel.Select(Px));
        foreach (var x in sel)
        {
            var r = Px(x);
            switch (how)
            {
                case Align.Left: r.X = box.Left; break;
                case Align.Right: r.X = box.Right - r.Width; break;
                case Align.CenterX: r.X = box.X + (box.Width - r.Width) / 2; break;
                case Align.Top: r.Y = box.Top; break;
                case Align.Bottom: r.Y = box.Bottom - r.Height; break;
                case Align.CenterY: r.Y = box.Y + (box.Height - r.Height) / 2; break;
                case Align.ScreenCenterX: r.X = (_screen.Width - box.Width) / 2f + (r.X - box.X); break;
                case Align.ScreenCenterY: r.Y = (_screen.Height - box.Height) / 2f + (r.Y - box.Y); break;
            }
            SetPx(x, new RectangleF(MathF.Round(r.X), MathF.Round(r.Y), r.Width, r.Height));
        }
        Dirty = true; Changed?.Invoke(); _bar.UpdateInfo(); Invalidate();
    }

    public bool CanTurn => Selected().Any(x => x.CanTurn);

    /// <summary>Turns the selected hotbars: flat ones upright, or upright ones flat. One bar turns around its middle;
    /// several end up side by side (upright) or stacked (flat), starting at the bottom left of where they were.</summary>
    public void TurnSelected()
    {
        var bars = Selected().Where(x => x.CanTurn).OrderBy(x => x.BarNumber).ToList();
        if (bars.Count == 0) return;
        Snapshot();
        bool upright = !(_sel is { CanTurn: true } s ? s : bars[0]).IsVertical;
        bars.RemoveAll(x => x.IsVertical == upright);
        var size = upright ? DdoLayout.UprightBarPx : DdoLayout.BarPx;
        const int gap = 2;
        var box = Union(bars.Select(Px));
        float total = bars.Count * (upright ? size.Width : size.Height) + (bars.Count - 1) * gap;
        float w = upright ? total : size.Width, h = upright ? size.Height : total;
        float left = bars.Count == 1 ? box.X + (box.Width - w) / 2 : box.X, top = bars.Count == 1 ? box.Y + (box.Height - h) / 2 : box.Bottom - h;
        left = MathF.Round(Math.Clamp(left, 0, Math.Max(0, _screen.Width - w)));
        top = MathF.Round(Math.Clamp(top, 0, Math.Max(0, _screen.Height - h)));
        for (int i = 0; i < bars.Count; i++)
        {
            bars[i].SetUpright(upright);
            SetPx(bars[i], upright
                ? new RectangleF(left + i * (size.Width + gap), top, size.Width, size.Height)
                : new RectangleF(left, top + (bars.Count - 1 - i) * (size.Height + gap), size.Width, size.Height));   // lowest number at the bottom, like the rest
        }
        _shown = null;
        Dirty = true; Changed?.Invoke(); _bar.UpdateInfo(); Invalidate();
    }

    /// <summary>Spaces three or more selected windows evenly, across or down, keeping the outer two where they are.</summary>
    public void DistributeSelected(bool across)
    {
        var sel = Selected().OrderBy(x => across ? Px(x).X : Px(x).Y).ToList();
        if (sel.Count < 3) return;
        Snapshot();
        var rects = sel.Select(Px).ToList();
        float start = across ? rects[0].Left : rects[0].Top;
        float end = across ? rects[^1].Right : rects[^1].Bottom;
        float total = rects.Sum(r => across ? r.Width : r.Height);
        float gap = (end - start - total) / (sel.Count - 1);
        float pos = start;
        for (int i = 0; i < sel.Count; i++)
        {
            var r = rects[i];
            if (across) r.X = MathF.Round(pos); else r.Y = MathF.Round(pos);
            SetPx(sel[i], r);
            pos += (across ? r.Width : r.Height) + gap;
        }
        Dirty = true; Changed?.Invoke(); _bar.UpdateInfo(); Invalidate();
    }

    static RectangleF Union(IEnumerable<RectangleF> rs)
    {
        RectangleF? u = null;
        foreach (var r in rs) u = u is { } a ? RectangleF.Union(a, r) : r;
        return u ?? RectangleF.Empty;
    }

    RectangleF SnapToGrid(RectangleF r)
    {
        r.X = MathF.Round(r.X / _grid) * _grid;
        r.Y = MathF.Round(r.Y / _grid) * _grid;
        // Let things hug the right and bottom edges too.
        if (Math.Abs(_screen.Width - (r.X + r.Width)) < _grid) r.X = _screen.Width - r.Width;
        if (Math.Abs(_screen.Height - (r.Y + r.Height)) < _grid) r.Y = _screen.Height - r.Height;
        return r;
    }

    // ---------- Snapping ----------

    float SnapDist => 8 / Math.Min(Sx, Sy);

    (List<float> xs, List<float> ys) Edges()
    {
        var xs = new List<float> { 0, _screen.Width, _screen.Width / 2f };
        var ys = new List<float> { 0, _screen.Height, _screen.Height / 2f };
        foreach (var o in Shown_())
        {
            if (_multi.Contains(o.El)) continue;
            var p = Px(o);
            xs.Add(p.Left); xs.Add(p.Right);
            ys.Add(p.Top); ys.Add(p.Bottom);
        }
        return (xs, ys);
    }

    static float? Closest(IEnumerable<float> targets, float v, float max)
    {
        float? best = null; float bd = max;
        foreach (var t in targets) { var d = Math.Abs(t - v); if (d <= bd) { bd = d; best = t; } }
        return best;
    }

    RectangleF SnapMove(RectangleF r)
    {
        var (xs, ys) = Edges();
        float lim = SnapDist;
        // Try the left edge, right edge and centre; take whichever is closest.
        float? bestDx = null;
        foreach (var (edge, t) in new[] { (r.Left, Closest(xs, r.Left, lim)), (r.Right, Closest(xs, r.Right, lim)), (r.Left + r.Width / 2, Closest(xs, r.Left + r.Width / 2, lim)) })
            if (t is { } tv && (bestDx == null || Math.Abs(tv - edge) < Math.Abs(bestDx.Value))) { bestDx = tv - edge; }
        if (bestDx is { } ddx) { r.X += ddx; AddGuides(_guideX, r.Left, r.Right, r.Left + r.Width / 2, xs); }
        float? bestDy = null;
        foreach (var (edge, t) in new[] { (r.Top, Closest(ys, r.Top, lim)), (r.Bottom, Closest(ys, r.Bottom, lim)), (r.Top + r.Height / 2, Closest(ys, r.Top + r.Height / 2, lim)) })
            if (t is { } tv && (bestDy == null || Math.Abs(tv - edge) < Math.Abs(bestDy.Value))) { bestDy = tv - edge; }
        if (bestDy is { } ddy) { r.Y += ddy; AddGuides(_guideY, r.Top, r.Bottom, r.Top + r.Height / 2, ys); }
        return r;
    }

    RectangleF SnapResize(RectangleF r)
    {
        var (xs, ys) = Edges();
        if (Closest(xs, r.Right, SnapDist) is { } x) { r.Width = x - r.X; _guideX.Add(x); }
        if (Closest(ys, r.Bottom, SnapDist) is { } y) { r.Height = y - r.Y; _guideY.Add(y); }
        return r;
    }

    static void AddGuides(List<float> into, float a, float b, float c, List<float> targets)
    {
        foreach (var v in new[] { a, b, c })
            if (targets.Any(t => Math.Abs(t - v) < 0.5f)) into.Add(v);
    }

    // ---------- Painting ----------

    Font? _font, _barFont;
    float _fontPt;

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _font?.Dispose(); _barFont?.Dispose(); _font = _barFont = null; }
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (_shot != null) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(_shot, ClientRectangle); }
        else g.Clear(BackColor);

        // Faint centre lines help line things up with your character.
        using (var centre = new Pen(Color.FromArgb(60, Theme.Muted)) { DashStyle = DashStyle.Dash })
        {
            g.DrawLine(centre, ClientSize.Width / 2f, 0, ClientSize.Width / 2f, ClientSize.Height);
            g.DrawLine(centre, 0, ClientSize.Height / 2f, ClientSize.Width, ClientSize.Height / 2f);
        }

        if (_grid > 0)
        {
            using var gp = new Pen(Color.FromArgb(35, 200, 200, 220));
            for (float x = _grid; x < _screen.Width; x += _grid) g.DrawLine(gp, x * Sx, 0, x * Sx, ClientSize.Height);
            for (float y = _grid; y < _screen.Height; y += _grid) g.DrawLine(gp, 0, y * Sy, ClientSize.Width, y * Sy);
        }
        var list = Shown_();
        float fontPt = Math.Clamp(9f * Math.Min(Sx, Sy) / 0.75f, 7f, 10f);
        if (_font == null || _barFont == null || _fontPt != fontPt)
        {
            _font?.Dispose(); _barFont?.Dispose();
            _font = new Font(Theme.Body.FontFamily, fontPt);
            _barFont = new Font(Theme.BodyBold.FontFamily, fontPt, FontStyle.Bold);
            _fontPt = fontPt;
        }
        foreach (var el in list.Where(x => !x.IsHotbar)) DrawWindow(g, el, _font);
        foreach (var el in list.Where(x => x.IsHotbar)) DrawBar(g, el, _barFont);

        // Snap guides.
        using (var guide = new Pen(Color.FromArgb(220, 95, 180, 255), 1f))
        {
            foreach (var x in _guideX) g.DrawLine(guide, x * Sx, 0, x * Sx, ClientSize.Height);
            foreach (var y in _guideY) g.DrawLine(guide, 0, y * Sy, ClientSize.Width, y * Sy);
        }

        if (_multi.Count > 1)
            using (var pen = new Pen(Theme.Glow, 2))
                foreach (var x in Selected()) { var r = Disp(Px(x)); g.DrawRectangle(pen, r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2); }
        else if (_sel != null && IsShownEl(_sel)) DrawSelection(g, _sel);
        if (_band is { } band)
        {
            using var bf = new SolidBrush(Color.FromArgb(40, 95, 180, 255));
            using var bp = new Pen(Color.FromArgb(200, 95, 180, 255)) { DashStyle = DashStyle.Dash };
            g.FillRectangle(bf, band); g.DrawRectangle(bp, band);
        }

        using var frame = new Pen(Color.FromArgb(200, Theme.Glow), 2);
        g.DrawRectangle(frame, 1, 1, ClientSize.Width - 2, ClientSize.Height - 2);
    }

    void DrawWindow(Graphics g, LayoutElement el, Font font)
    {
        var r = Disp(Px(el));
        bool hot = (_hover != null && el.El == _hover.El) || _multi.Contains(el.El);
        using var fill = new SolidBrush(Color.FromArgb(hot ? 110 : 75, 90, 110, 140));
        using var pen = new Pen(hot ? Theme.GlowText : Color.FromArgb(200, 150, 170, 200));
        g.FillRectangle(fill, r); g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
        if (r.Width > 30 && r.Height > 12)
            TextRenderer.DrawText(g, DdoLayout.Friendly(el.Id), font, Rectangle.Round(r), Theme.GlowText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
    }

    void DrawBar(Graphics g, LayoutElement el, Font font)
    {
        var r = Disp(Px(el));
        bool hot = (_hover != null && el.El == _hover.El) || _multi.Contains(el.El);
        using var fill = new SolidBrush(Color.FromArgb(hot ? 210 : (el.Id == "ShortcutsBar" ? 180 : 140), Theme.Glow));
        g.FillRectangle(fill, r);
        using var slot = new Pen(Color.FromArgb(110, 20, 20, 20));
        if (r.Height > r.Width * 2) { if (r.Height > 40) for (int i = 1; i < 10; i++) { var y = r.Y + r.Height * i / 10; g.DrawLine(slot, r.X + 2, y, r.Right - 2, y); } }
        else if (r.Width > 40) for (int i = 1; i < 10; i++) { var x = r.X + r.Width * i / 10; g.DrawLine(slot, x, r.Y + 2, x, r.Bottom - 2); }
        using var edge = new Pen(Color.FromArgb(hot ? 255 : 160, 60, 45, 10));
        g.DrawRectangle(edge, r.X, r.Y, r.Width, r.Height);
        if (r.Height >= 8)
            TextRenderer.DrawText(g, el.BarLabel, font, Rectangle.Round(r), Color.FromArgb(25, 20, 10),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    void DrawSelection(Graphics g, LayoutElement el)
    {
        var px = Px(el);
        var r = Disp(px);
        using (var pen = new Pen(Theme.Glow, 2)) g.DrawRectangle(pen, r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2);
        if (!el.IsHotbar)
        {
            using var b = new SolidBrush(Theme.Glow);
            g.FillRectangle(b, HandleRect(el));
        }
        var text = $"{DdoLayout.Friendly(el.Id)}   x {px.X:0}  y {px.Y:0}   {px.Width:0} × {px.Height:0}";
        var size = TextRenderer.MeasureText(text, Theme.Small);
        var tag = new RectangleF(r.X, r.Y - size.Height - 10, size.Width + 16, size.Height + 6);
        if (tag.Y < 4) tag.Y = r.Bottom + 4;
        if (tag.Right > ClientSize.Width - 4) tag.X = ClientSize.Width - 4 - tag.Width;
        using (var path = Theme.Round(tag, 5))
        using (var b = new SolidBrush(Color.FromArgb(235, Theme.Surface)))
        using (var p = new Pen(Theme.Gold))
        { g.FillPath(b, path); g.DrawPath(p, path); }
        TextRenderer.DrawText(g, text, Theme.Small, Rectangle.Round(tag), Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    public string SelectionText()
    {
        if (_multi.Count > 1) return $"{_multi.Count} selected. Drag any of them to move them together, or line them up with the buttons.";
        if (_sel == null) return "Click a window or hotbar to select it. Ctrl+click or drag a box to pick several.";
        var p = Px(_sel);
        return $"{DdoLayout.Friendly(_sel.Id)}: x {p.X:0}, y {p.Y:0}, {p.Width:0} × {p.Height:0}" + (_sel.CanTurn ? "  Press R to turn it; turn it in DDO too, as loading a layout doesn't." : _sel.IsHotbar ? "  (DDO sets hotbar size)" : "");
    }

    protected override void OnFormClosed(FormClosedEventArgs e) { base.OnFormClosed(e); _shot?.Dispose(); _shot = null; }

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int index, int value);
}

/// <summary>Small floating toolbar for the ghost view. Drag it by its title.</summary>
sealed class GhostToolbar : Form
{
    readonly GhostForm _ghost;
    readonly Action<Size> _useSize;
    readonly DarkComboBox _place = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    readonly DarkComboBox _background = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    readonly DarkComboBox _opacity = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90 };
    readonly DarkCheckBox _showAll = new() { Text = "Show every window" };
    readonly DarkCheckBox _clickThrough = new() { Text = "Click-through" };
    readonly RoundButton _undo, _turn;
    readonly Label _info = new() { AutoSize = true, Tag = "muted", Margin = new Padding(3, 8, 3, 2) };
    readonly Label _warn = new() { AutoSize = true, Margin = new Padding(3, 8, 6, 2), ForeColor = Theme.Gold };
    readonly RoundButton _fit;
    readonly DarkComboBox _grid = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90 };
    static readonly int[] Grids = { 0, 8, 16, 32, 64 };
    readonly ToolTip _tips = new() { InitialDelay = 300 };
    List<(string Label, Rectangle Area, bool Game)> _targets = new();
    Point _dragAt; bool _dragging;
    static readonly double[] Opacities = { 0.3, 0.45, 0.6, 0.75, 0.9, 1.0 };

    public GhostToolbar(GhostForm ghost, Action save, Action<Size> useSize)
    {
        _ghost = ghost; _useSize = useSize;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(14, 8, 14, 10);
        BackColor = Theme.Surface;
        KeyPreview = true;

        var title = new Label { Text = "Ghost view", AutoSize = true, Tag = "heading", Margin = new Padding(3, 8, 16, 2), Cursor = Cursors.SizeAll };
        var hint = new Label { Text = "drag here to move", AutoSize = true, Tag = "muted", Font = Theme.Note, Margin = new Padding(0, 11, 12, 2), Cursor = Cursors.SizeAll };
        foreach (var c in new Control[] { title, hint }) { c.MouseDown += StartDrag; c.MouseMove += DoDrag; c.MouseUp += (_, _) => _dragging = false; }

        var row1 = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        row1.Controls.Add(title); row1.Controls.Add(hint);
        row1.Controls.Add(new Label { Text = "Place over", AutoSize = true, Margin = new Padding(3, 8, 4, 2) });
        row1.Controls.Add(_place);
        row1.Controls.Add(new Label { Text = "Background", AutoSize = true, Margin = new Padding(12, 8, 4, 2) });
        row1.Controls.Add(_background);
        row1.Controls.Add(new Label { Text = "Opacity", AutoSize = true, Margin = new Padding(12, 8, 4, 2) });
        row1.Controls.Add(_opacity);

        var row2 = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        row2.Controls.Add(_showAll); row2.Controls.Add(_clickThrough);
        _undo = Ui.IconBtn("\uE7A7", "Undo (Ctrl+Z)", (_, _) => { _ghost.Undo(); });
        row2.Controls.Add(_undo);
        row2.Controls.Add(Ui.Btn("Refresh windows", (_, _) => FillTargets(), glyph: Icons.Refresh, quiet: true));
        row2.Controls.Add(Ui.Btn("Save to DDO", (_, _) => save(), primary: true, glyph: Icons.Save));
        row2.Controls.Add(Ui.Btn("Close", (_, _) => _ghost.Close(), glyph: Icons.Close, quiet: true));

        _fit = Ui.Btn("", (_, _) => { if (CurrentTarget is { Game: true } t) _useSize(t.Area.Size); }, glyph: Icons.Screen);
        var row3 = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        row3.Controls.Add(_warn); row3.Controls.Add(_fit); row3.Controls.Add(_info);

        // Line up / spread out the selected windows, and the optional grid.
        var row4 = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        row4.Controls.Add(new Label { Text = "Line up", AutoSize = true, Margin = new Padding(3, 8, 4, 2) });
        RoundButton Small(string text, string tip, Action a)
        {
            var b = Ui.Btn(text, (_, _) => a(), quiet: true);
            b.Padding = new Padding(8, 2, 8, 2); b.MinimumSize = new Size(0, 30); b.Margin = new Padding(2, 3, 2, 3);
            _tips.SetToolTip(b, tip);
            return b;
        }
        row4.Controls.Add(Small("Left", "Line up the left edges", () => _ghost.AlignSelected(GhostForm.Align.Left)));
        row4.Controls.Add(Small("Centre", "Line up the middles (left to right)", () => _ghost.AlignSelected(GhostForm.Align.CenterX)));
        row4.Controls.Add(Small("Right", "Line up the right edges", () => _ghost.AlignSelected(GhostForm.Align.Right)));
        row4.Controls.Add(Small("Top", "Line up the top edges", () => _ghost.AlignSelected(GhostForm.Align.Top)));
        row4.Controls.Add(Small("Middle", "Line up the middles (top to bottom)", () => _ghost.AlignSelected(GhostForm.Align.CenterY)));
        row4.Controls.Add(Small("Bottom", "Line up the bottom edges", () => _ghost.AlignSelected(GhostForm.Align.Bottom)));
        row4.Controls.Add(Small("Centre on screen", "Move the selection to the middle of the screen, left to right", () => _ghost.AlignSelected(GhostForm.Align.ScreenCenterX)));
        row4.Controls.Add(Small("Space across", "Even gaps left to right (3 or more selected)", () => _ghost.DistributeSelected(true)));
        row4.Controls.Add(Small("Space down", "Even gaps top to bottom (3 or more selected)", () => _ghost.DistributeSelected(false)));
        row4.Controls.Add(_turn = Small("Turn bar", "Make the selected hotbars upright, or flat again (R)", () => _ghost.TurnSelected()));
        row4.Controls.Add(new Label { Text = "Grid", AutoSize = true, Margin = new Padding(12, 8, 4, 2) });
        row4.Controls.Add(_grid);

        var help = new Label
        {
            AutoSize = true, Tag = "muted", Font = Theme.Note, Margin = new Padding(3, 2, 3, 0),
            Text = "Drag to move · corner square resizes · Ctrl+click or drag a box to pick several · Ctrl+A all · arrows nudge (Shift = 10) · R turns a hotbar · Alt = no snapping · Ctrl+Z undo · Esc closes",
        };

        var stack = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
        stack.Controls.Add(row1); stack.Controls.Add(row2); stack.Controls.Add(row4); stack.Controls.Add(row3); stack.Controls.Add(help);
        Controls.Add(stack);
        Theme.Apply(this);
        BackColor = Theme.Surface;
        _warn.ForeColor = Theme.Gold;

        _background.Items.AddRange(new object[] { "See-through", "Screenshot..." });
        _background.SelectedIndex = 0;
        foreach (var o in Opacities) _opacity.Items.Add($"{o * 100:0}%");
        _opacity.SelectedIndex = 3;   // 75%
        foreach (var gsz in Grids) _grid.Items.Add(gsz == 0 ? "Off" : $"{gsz} px");
        _grid.SelectedIndex = 0;
        _grid.SelectedIndexChanged += (_, _) => _ghost.SetGrid(Grids[Math.Max(0, _grid.SelectedIndex)]);
        FillTargets();

        _place.SelectedIndexChanged += (_, _) => { PlaceGhost(); };
        _opacity.SelectedIndexChanged += (_, _) => _ghost.SetOpacity(Opacities[Math.Max(0, _opacity.SelectedIndex)]);
        _background.SelectedIndexChanged += (_, _) => PickBackground();
        _showAll.CheckedChanged += (_, _) => _ghost.SetShowAll(_showAll.Checked);
        _clickThrough.CheckedChanged += (_, _) => _ghost.SetClickThrough(_clickThrough.Checked);
        _ghost.Changed += UpdateInfo;
        KeyDown += (_, e) => { if (e.Control && e.KeyCode == Keys.Z) { _ghost.Undo(); e.Handled = true; } else if (e.KeyData == Keys.R && ActiveControl is not ComboBox) { _ghost.TurnSelected(); e.Handled = true; } };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tips.Dispose();
        base.Dispose(disposing);
    }

    public void SetShowAllBox(bool on) => _showAll.Checked = on;

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80; return cp; }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var p = new Pen(Theme.Gold);
        e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }

    void StartDrag(object? s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _dragging = true; _dragAt = e.Location; } }
    void DoDrag(object? s, MouseEventArgs e)
    {
        if (!_dragging) return;
        Location = new Point(Location.X + e.X - _dragAt.X, Location.Y + e.Y - _dragAt.Y);
    }

    (string Label, Rectangle Area, bool Game)? CurrentTarget =>
        _place.SelectedIndex >= 0 && _place.SelectedIndex < _targets.Count ? _targets[_place.SelectedIndex] : null;

    /// <summary>Lists running DDO windows first, then monitors; picks the best match for the layout's size.</summary>
    public void FillTargets()
    {
        var keep = CurrentTarget?.Label;
        _targets = new();
        foreach (var (t, a) in WindowTools.GameAreas())
            _targets.Add(($"DDO window: {t} ({a.Width}x{a.Height})", a, true));
        var mons = Placement.Monitors();
        for (int i = 0; i < mons.Length; i++)
            _targets.Add(($"Monitor {i + 1} ({mons[i].Bounds.Width}x{mons[i].Bounds.Height})", mons[i].Bounds, false));
        _place.Items.Clear();
        foreach (var t in _targets) _place.Items.Add(t.Label);
        var size = _ghost.ScreenSize;
        int idx = keep == null ? -1 : _targets.FindIndex(t => t.Label == keep);
        if (idx < 0) idx = _targets.FindIndex(t => t.Game && t.Area.Size == size);
        if (idx < 0) idx = _targets.FindIndex(t => t.Game);
        if (idx < 0) idx = _targets.FindIndex(t => !t.Game && t.Area.Size == size);
        if (idx < 0) idx = _targets.FindIndex(t => !t.Game && t.Area.Contains(Screen.PrimaryScreen!.Bounds.Location));
        _place.SelectedIndex = Math.Max(0, Math.Min(idx, _targets.Count - 1));
        PlaceGhost();
    }

    void PlaceGhost()
    {
        if (CurrentTarget is not { } t) return;
        _ghost.PlaceOver(t.Area, t.Game);
        UpdateInfo();
    }

    /// <summary>Puts the toolbar near the top middle of the ghost, inside the screen.</summary>
    public void PlaceDefault()
    {
        var g = _ghost.Bounds;
        var scr = Screen.FromRectangle(g).WorkingArea;
        int x = Math.Clamp(g.X + (g.Width - Width) / 2, scr.X, Math.Max(scr.X, scr.Right - Width));
        int y = Math.Clamp(g.Y + 40, scr.Y, Math.Max(scr.Y, scr.Bottom - Height));
        Location = new Point(x, y);
    }

    void PickBackground()
    {
        if (_background.SelectedIndex == 0)
        {
            _ghost.SetBackgroundImage(null);
            _opacity.SelectedIndex = 3;   // 75%
            return;
        }
        var docs = DdoLayout.DocumentsPath;
        using var d = new OpenFileDialog
        {
            Title = "Pick a DDO screenshot", Filter = "Pictures (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp|All files|*.*",
            InitialDirectory = Directory.Exists(docs) ? docs : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        // The ghost is always on top; step it aside so the file picker isn't hidden.
        _ghost.TopMost = false; TopMost = false;
        try
        {
            if (d.ShowDialog(this) != DialogResult.OK) { if (_ghost.Screenshot == null) _background.SelectedIndex = 0; return; }
            var bytes = File.ReadAllBytes(d.FileName);
            using var ms = new MemoryStream(bytes);
            using var img = Image.FromStream(ms);
            _ghost.SetBackgroundImage(new Bitmap(img));
            _opacity.SelectedIndex = Opacities.Length - 1;
            UpdateInfo();
        }
        catch (Exception ex)
        {
            Msg.Show(this, $"Couldn't open that picture: {ex.Message}", "Ghost view", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _background.SelectedIndex = 0;
        }
        finally { _ghost.TopMost = true; TopMost = true; }
    }

    public void UpdateInfo()
    {
        if (IsDisposed) return;
        _undo.Enabled = _ghost.CanUndo;
        _turn.Enabled = _ghost.CanTurn;
        var size = _ghost.ScreenSize;
        var parts = new List<string> { $"Layout for {size.Width}x{size.Height}." };
        if (_ghost.Screenshot is { } img && img.Size != size) parts.Add($"Screenshot is {img.Width}x{img.Height}, stretched to fit.");
        parts.Add(_ghost.SelectionText());
        _info.Text = string.Join("  ", parts);
        if (CurrentTarget is { Game: true } t && t.Area.Size != size)
        {
            _warn.Text = $"This game window is {t.Area.Width}x{t.Area.Height}.";
            _fit.Text = $"Make the layout {t.Area.Width}x{t.Area.Height}";
            _warn.Visible = _fit.Visible = true;
        }
        else _warn.Visible = _fit.Visible = false;
    }
}
