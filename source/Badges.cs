using System.Drawing.Drawing2D;

namespace DDOLauncher;

/// <summary>A coloured mark in a list cell: a pill around the text, or just a dot in front of it.</summary>
readonly record struct Badge(string Text, int Group, bool Dot = false, string After = "");

/// <summary>Gives each server and account its own colour, so you can tell groups apart at a glance. The name is always there too.</summary>
static class Badges
{
    /// <summary>These keep a colour of their own; any other server gets one of the remaining colours, always the same one.</summary>
    static readonly string[] Known = { "Thrane", "Shadowdale", "Moonsea", "Cormyr", "Lamannia" };

    public static int ServerGroup(string server)
    {
        var name = GameLauncher.StripTag(server);
        int i = Array.FindIndex(Known, k => name.StartsWith(k, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) return i;
        // Not GetHashCode: that changes every time Hireling starts.
        int sum = 0;
        foreach (var c in name.ToUpperInvariant()) sum = (sum * 31 + c) & 0xFFFFFF;
        return Known.Length + sum % (Theme.Current.Groups.Length - Known.Length);
    }

    static Color Mix(Color a, Color b, float part) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * part), (int)(a.G + (b.G - a.G) * part), (int)(a.B + (b.B - a.B) * part));

    public static Color Ink(int group) => Theme.Current.Groups[group % Theme.Current.Groups.Length];
    public static Color Fill(int group) => Mix(Theme.Surface, Ink(group), 0.16f);

    const TextFormatFlags PillText = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
    public static int PillWidth(string text) => TextRenderer.MeasureText(text, Theme.Small, Size.Empty, PillText).Width + 20;

    /// <summary>A plain grey pill for a character's own tags.</summary>
    public static void Tag(Graphics g, string text, Rectangle r)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = Theme.Round(r, r.Height / 2f))
        using (var fill = new SolidBrush(Theme.FieldHover)) g.FillPath(fill, path);
        g.Restore(state);
        TextRenderer.DrawText(g, text, Theme.Small, new Rectangle(r.X + 8, r.Y, Math.Max(0, r.Width - 14), r.Height), Theme.Text,
            PillText | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
    }

    /// <summary>A list cell with tags as pills, then plain text for whatever room is left.</summary>
    public static void DrawTags(Graphics g, IEnumerable<string> tags, string after, Rectangle cell, Color text)
    {
        int h = Theme.Small.Height + 7, x = cell.X;
        foreach (var t in tags)
        {
            int w = PillWidth(t);
            if (x + w > cell.Right)
            {
                if (x > cell.X || cell.Width < 40) { TextRenderer.DrawText(g, "...", Theme.Body, new Rectangle(x, cell.Y, Math.Max(0, cell.Right - x), cell.Height), text, PillText | TextFormatFlags.VerticalCenter); return; }
                w = cell.Width;
            }
            Tag(g, t, new Rectangle(x, cell.Y + (cell.Height - h) / 2, w, h));
            x += w + 5;
        }
        if (after != "" && cell.Right - x > 20)
            TextRenderer.DrawText(g, after, Theme.Body, new Rectangle(x + 2, cell.Y, cell.Right - x - 2, cell.Height), text,
                PillText | TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }

    public static void Draw(Graphics g, Badge b, Rectangle cell, Color text)
    {
        const TextFormatFlags Flags = TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        var state = g.Save();
        g.SetClip(cell, CombineMode.Intersect);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (b.Dot)
        {
            int d = Theme.Body.Height / 2;
            using (var dot = new SolidBrush(Ink(b.Group))) g.FillEllipse(dot, cell.X + 2, cell.Y + (cell.Height - d) / 2f, d, d);
            int x = cell.X + d + 9;
            g.Restore(state);
            TextRenderer.DrawText(g, b.Text, Theme.Body, new Rectangle(x, cell.Y, Math.Max(0, cell.Right - x), cell.Height), text, Flags);
            return;
        }
        int h = Theme.Small.Height + 7, pad = 9;
        int w = Math.Min(TextRenderer.MeasureText(g, b.Text, Theme.Small, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width + pad * 2, cell.Width - 1);
        var pill = new Rectangle(cell.X, cell.Y + (cell.Height - h) / 2, Math.Max(0, w), h);
        using (var path = Theme.Round(pill, h / 2f))
        using (var fill = new SolidBrush(Fill(b.Group)))
        using (var edge = new Pen(Mix(Theme.Surface, Ink(b.Group), 0.5f)))
        { g.FillPath(fill, path); g.DrawPath(edge, path); }
        g.Restore(state);
        TextRenderer.DrawText(g, b.Text, Theme.Small, new Rectangle(pill.X + pad, pill.Y, Math.Max(0, pill.Width - pad * 2 + 2), pill.Height), Ink(b.Group), Flags);
        if (b.After != "")
            TextRenderer.DrawText(g, b.After, Theme.Body, new Rectangle(pill.Right + 7, cell.Y, Math.Max(0, cell.Right - pill.Right - 7), cell.Height), text, Flags);
    }
}
