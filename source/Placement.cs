namespace DDOLauncher;

/// <summary>Turns a character's window-position choice into a screen rectangle.</summary>
static class Placement
{
    /// <summary>Monitors left to right (then top to bottom), so "Monitor 1" is the leftmost.</summary>
    public static Screen[] Monitors() =>
        Screen.AllScreens.OrderBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y).ToArray();

    public static string MonitorLabel(int i, Screen s) =>
        $"Monitor {i + 1}{(s.Primary ? " (main)" : "")}  {s.Bounds.Width}x{s.Bounds.Height}";

    public static readonly (PlacementKind Kind, string Label)[] Kinds =
    {
        (PlacementKind.None, "Don't move it"),
        (PlacementKind.Full, "Fill the monitor"),
        (PlacementKind.LeftHalf, "Left half"),
        (PlacementKind.RightHalf, "Right half"),
        (PlacementKind.TopLeft, "Top-left quarter"),
        (PlacementKind.TopRight, "Top-right quarter"),
        (PlacementKind.BottomLeft, "Bottom-left quarter"),
        (PlacementKind.BottomRight, "Bottom-right quarter"),
        (PlacementKind.Custom, "Exact spot (remembered)"),
    };

    public static Rectangle? Target(CharacterEntry ch) => Target(ch.Placement, ch.Monitor, new Rectangle(ch.X, ch.Y, ch.W, ch.H));

    public static Rectangle? Target(PlacementKind kind, int monitor, Rectangle custom)
    {
        if (kind == PlacementKind.None) return null;
        if (kind == PlacementKind.Custom) return custom.Width >= 200 && custom.Height >= 150 ? OnScreen(custom, Monitors()) : null;
        var mons = Monitors();
        if (mons.Length == 0) return null;
        var wa = mons[Math.Clamp(monitor, 0, mons.Length - 1)].WorkingArea;
        int hw = wa.Width / 2, hh = wa.Height / 2;
        return kind switch
        {
            PlacementKind.Full => wa,
            PlacementKind.LeftHalf => new Rectangle(wa.X, wa.Y, hw, wa.Height),
            PlacementKind.RightHalf => new Rectangle(wa.X + hw, wa.Y, wa.Width - hw, wa.Height),
            PlacementKind.TopLeft => new Rectangle(wa.X, wa.Y, hw, hh),
            PlacementKind.TopRight => new Rectangle(wa.X + hw, wa.Y, wa.Width - hw, hh),
            PlacementKind.BottomLeft => new Rectangle(wa.X, wa.Y + hh, hw, wa.Height - hh),
            PlacementKind.BottomRight => new Rectangle(wa.X + hw, wa.Y + hh, wa.Width - hw, wa.Height - hh),
            _ => null,
        };
    }

    /// <summary>A remembered spot whose monitor is gone moves onto the main one, shrunk if it has to be. Anything you could still grab stays put.</summary>
    static Rectangle OnScreen(Rectangle r, Screen[] mons)
    {
        foreach (var m in mons)
        {
            var seen = Rectangle.Intersect(r, m.WorkingArea);
            if (seen.Width >= 100 && seen.Height >= 50) return r;
        }
        if ((mons.FirstOrDefault(m => m.Primary) ?? mons.FirstOrDefault()) is not { } main) return r;
        var wa = main.WorkingArea;
        int w = Math.Min(r.Width, wa.Width), h = Math.Min(r.Height, wa.Height);
        return new Rectangle(Math.Clamp(r.X, wa.X, wa.Right - w), Math.Clamp(r.Y, wa.Y, wa.Bottom - h), w, h);
    }

    static bool Near(Rectangle a, Rectangle b) =>
        Math.Abs(a.X - b.X) <= 3 && Math.Abs(a.Y - b.Y) <= 3 && Math.Abs(a.Width - b.Width) <= 3 && Math.Abs(a.Height - b.Height) <= 3;

    /// <summary>The monitor (0 = first, left to right) this rectangle covers completely, taskbar included, or -1.</summary>
    public static int WholeMonitor(Rectangle r) => Array.FindIndex(Monitors(), m => Near(r, m.Bounds));

    /// <summary>
    /// A window that covers a whole monitor is a fullscreen one. Kept as "windowed, at 0,0 3440x1440" it would come back with a title bar,
    /// under the taskbar, at a slightly wrong resolution. Up to 0.22.1 "Remember window spots" saved it that way; this puts it right.
    /// </summary>
    public static bool FixFullscreen(WindowSpot s)
    {
        if (s.DisplayMode == DisplayMode.FullScreen || s.Placement != PlacementKind.Custom) return false;
        int i = WholeMonitor(new Rectangle(s.X, s.Y, s.W, s.H));
        if (i < 0) return false;
        s.DisplayMode = DisplayMode.FullScreenWindowed; s.Placement = PlacementKind.Full; s.Monitor = i;
        return true;
    }

    public static string Describe(CharacterEntry ch)
    {
        if (ch.Placement == PlacementKind.None) return "";
        if (ch.Placement == PlacementKind.Custom) return $"at {ch.X},{ch.Y} {ch.W}x{ch.H}";
        var label = Kinds.First(k => k.Kind == ch.Placement).Label.ToLowerInvariant();
        return Monitors().Length > 1 ? $"{label}, monitor {ch.Monitor + 1}" : label;
    }
}

/// <summary>Little map of the monitors with the chosen window spot highlighted.</summary>
sealed class PlacementPreview : Control
{
    public Rectangle? Target { get; set; }

    public PlacementPreview()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = 110;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Back);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var mons = Placement.Monitors();
        if (mons.Length == 0) return;
        var all = mons.Select(m => m.Bounds).Aggregate(Rectangle.Union);
        float scale = Math.Min((Width - 8f) / all.Width, (Height - 8f) / all.Height);
        float ox = (Width - all.Width * scale) / 2, oy = (Height - all.Height * scale) / 2;
        RectangleF Map(Rectangle r) => new(ox + (r.X - all.X) * scale, oy + (r.Y - all.Y) * scale, r.Width * scale, r.Height * scale);
        for (int i = 0; i < mons.Length; i++)
        {
            var r = Map(mons[i].Bounds); r.Inflate(-2, -2);
            using var path = Theme.Round(r, 5);
            using var fill = new SolidBrush(Theme.Field);
            using var pen = new Pen(Theme.Border);
            g.FillPath(fill, path); g.DrawPath(pen, path);
            TextRenderer.DrawText(g, (i + 1).ToString(), Theme.Small, Rectangle.Round(r), Theme.Muted, TextFormatFlags.Left | TextFormatFlags.Top);
        }
        if (Target is { } t)
        {
            var r = Map(t); r.Inflate(-3, -3);
            using var path = Theme.Round(r, 4);
            using var fill = new SolidBrush(Color.FromArgb(90, Theme.Gold));
            using var pen = new Pen(Theme.Gold, 1.5f);
            g.FillPath(fill, path); g.DrawPath(pen, path);
        }
    }
}
