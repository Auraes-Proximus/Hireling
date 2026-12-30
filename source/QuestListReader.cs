using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace DDOLauncher;

/// <summary>A raid timer read from the game's own /quest list. Sure = the raid's name and every number were read cleanly.</summary>
sealed record QuestTimer(string Raid, TimeSpan Left, bool Sure);

/// <summary>
/// Optional, off by default. Reads the "... can be replayed in 2 days 5 hours 12 minutes 50 seconds." lines that typing /quest puts in the chat window.
/// It takes one picture of the game window when you ask, like a screenshot, and reads the text on this PC. It doesn't read the game's memory or type anything.
/// </summary>
static class QuestListReader
{
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    /// <summary>A picture of the game window, or null when Windows can't give one (minimized or exclusive full screen).</summary>
    public static Bitmap? Capture(IntPtr window)
    {
        if (IsIconic(window) || !GetClientRect(window, out var c) || c.Right < 320 || c.Bottom < 200) return null;
        var bmp = new Bitmap(c.Right, c.Bottom, PixelFormat.Format32bppArgb);
        bool ok;
        using (var g = Graphics.FromImage(bmp))
        {
            var dc = g.GetHdc();
            // Asks for the window itself, so other windows on top (Hireling, for one) don't get in the way.
            try { ok = PrintWindow(window, dc, 1 | 2 /* client area, as drawn by the graphics card */); }
            finally { g.ReleaseHdc(dc); }
        }
        if (ok && !Blank(bmp)) return bmp;
        bmp.Dispose();
        return null;
    }

    static bool Blank(Bitmap b)
    {
        var first = b.GetPixel(b.Width / 2, b.Height / 2).ToArgb() & 0xFFFFFF;
        for (int y = 5; y < b.Height; y += b.Height / 24)
            for (int x = 5; x < b.Width; x += b.Width / 24)
                if ((b.GetPixel(x, y).ToArgb() & 0xFFFFFF) != first) return false;
        return true;
    }

    public static List<QuestTimer> Read(Bitmap picture, CancellationToken ct)
    {
        // Twice the size reads small chat text better, as long as Windows' size limit allows it.
        int scale = picture.Width <= 2600 && picture.Height <= 2600 ? 2 : 1;
        using var big = Enlarge(picture, scale);
        var plain = Parse(Paragraphs(WindowsOcr.Read(big, ct)));
        // Again with everything but bright text wiped out, for chat windows you can see the game through.
        KeepBrightText(big);
        return Combine(Parse(Paragraphs(WindowsOcr.Read(big, ct))), plain);
    }

    /// <summary>Two readings of the same picture. If they disagree about a raid, it isn't sure.</summary>
    internal static List<QuestTimer> Combine(List<QuestTimer> a, List<QuestTimer> b)
    {
        var both = new List<QuestTimer>();
        foreach (var t in a.Concat(b).GroupBy(t => t.Raid, StringComparer.OrdinalIgnoreCase))
        {
            var best = t.OrderByDescending(x => x.Sure).First();
            both.Add(t.Any(x => !Agrees(x, best)) ? best with { Sure = false } : best);
        }
        // A reading that only missed the seconds at the end still backs up the rest.
        static bool Agrees(QuestTimer x, QuestTimer best) =>
            x.Left == best.Left || !x.Sure && x.Left.Seconds == 0 && best.Left > x.Left && best.Left - x.Left < TimeSpan.FromMinutes(1);
        // Names that aren't raids are mostly the same line misread, so drop them if something with that time was read properly.
        return both.Where(t => RaidNames.Match(t.Raid) != null || !both.Any(o => o != t && RaidNames.Match(o.Raid) != null && o.Left.Minutes == t.Left.Minutes)).ToList();
    }

    /// <summary>Turns bright, colourless pixels (chat text) black and everything else white.</summary>
    internal static void KeepBrightText(Bitmap b, int from = 120, int to = 215)
    {
        var data = b.LockBits(new Rectangle(Point.Empty, b.Size), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            var row = new int[b.Width];
            for (int y = 0; y < b.Height; y++)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                for (int x = 0; x < row.Length; x++)
                {
                    int c = row[x], v = Math.Min(Math.Min(c >> 16 & 255, c >> 8 & 255), c & 255);
                    v = 255 - Math.Clamp((v - from) * 255 / (to - from), 0, 255);
                    row[x] = unchecked((int)0xFF000000) | v << 16 | v << 8 | v;
                }
                Marshal.Copy(row, 0, data.Scan0 + y * data.Stride, row.Length);
            }
        }
        finally { b.UnlockBits(data); }
    }

    internal static Bitmap Enlarge(Bitmap picture, int scale)
    {
        var big = new Bitmap(picture.Width * scale, picture.Height * scale, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(big);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        g.DrawImage(picture, new Rectangle(Point.Empty, big.Size));
        return big;
    }

    /// <summary>Puts lines that belong together back in one string: chat windows sit side by side, and long lines wrap.</summary>
    internal static List<string> Paragraphs(List<List<OcrWord>> lines)
    {
        var pieces = new List<(RectangleF Box, string Text)>();
        foreach (var line in lines)
        {
            var words = line.OrderBy(w => w.Box.X).ToList();
            float height = words.Select(w => w.Box.Height).OrderBy(h => h).ElementAt(words.Count / 2);
            var text = new StringBuilder(words[0].Text);
            var box = words[0].Box;
            foreach (var w in words.Skip(1))
            {
                if (w.Box.Left - box.Right > height * 3) { pieces.Add((box, text.ToString())); text.Clear(); box = w.Box; }
                else { text.Append(' '); box = RectangleF.Union(box, w.Box); }
                text.Append(w.Text);
            }
            pieces.Add((box, text.ToString()));
        }

        var blocks = new List<(RectangleF Last, StringBuilder Text)>();
        foreach (var (box, text) in pieces.OrderBy(p => p.Box.Top))
        {
            int i = blocks.FindLastIndex(b => Math.Abs(b.Last.Left - box.Left) < box.Height * 1.5f && box.Top > b.Last.Top + box.Height * 0.4f && box.Top - b.Last.Bottom < box.Height * 1.5f);
            if (i < 0) { blocks.Add((box, new StringBuilder(text))); continue; }
            blocks[i].Text.Append(' ').Append(text);
            blocks[i] = (box, blocks[i].Text);
        }
        return blocks.Select(b => b.Text.ToString()).ToList();
    }

    const string Num = @"[0-9OoIl|SBZ]{1,2}";
    static readonly Regex Line = new(
        @"(?<name>[^.:;()]{3,60}?)\s+can\s+be\s+rep[li1|]?ayed\s+in\s+(?<time>(?:" + Num + @"\s*(?:days?|hours?|minutes?|seconds?)[\s,]*(?:and\s+)?)+)",
        RegexOptions.IgnoreCase);
    static readonly Regex Part = new("(?<n>" + Num + @")\s*(?<unit>day|hour|minute|second)", RegexOptions.IgnoreCase);

    internal static List<QuestTimer> Parse(IEnumerable<string> paragraphs)
    {
        var found = new Dictionary<string, QuestTimer>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in paragraphs)
            foreach (Match m in Line.Matches(p))
            {
                bool sure = true, bad = false;
                int d = 0, h = 0, min = 0, s = 0;
                var units = "";
                foreach (Match part in Part.Matches(m.Groups["time"].Value))
                {
                    var raw = part.Groups["n"].Value;
                    if (raw.Any(c => c is not (>= '0' and <= '9' or 'O' or 'o' or 'I' or 'i' or 'l' or 'L' or '|'))) sure = false;   // O and I can only be 0 and 1
                    int n = int.Parse(string.Concat(raw.Select(Digit)));
                    char unit = char.ToLowerInvariant(part.Groups["unit"].Value[0]);
                    units += unit;
                    switch (unit)
                    {
                        case 'd': d = n; bad |= n > 7; break;
                        case 'h': h = n; bad |= n > 23; break;
                        case 'm': min = n; bad |= n > 59; break;
                        default: s = n; bad |= n > 59; break;
                    }
                }
                var left = new TimeSpan(d, h, min, s);
                // The game goes down to the second, so without seconds the end of the line was missed.
                // A unit that's there twice, out of order or missing in the middle was misread too.
                if (!"dhms".EndsWith(units) || units == "") sure = false;
                if (bad || left <= TimeSpan.Zero) continue;
                // Every raid locks for 2 days 18 hours, so a longer time was misread.
                if (left > RaidNames.Lockout) sure = false;
                var name = m.Groups["name"].Value.Trim(' ', '\'', '"', '-', ',', '_');
                var known = RaidNames.Match(name);
                if (known == null) sure = false;
                var timer = new QuestTimer(known ?? name, left, sure);
                // Typed /quest more than once? The time only goes down, so the lowest one is the newest. A clean reading beats an unsure one.
                if (found.TryGetValue(timer.Raid, out var other))
                {
                    bool keepOther = other.Sure != timer.Sure ? other.Sure : other.Left < timer.Left;
                    // Far apart, one of them was misread, or the raid was done again in between.
                    bool farApart = (other.Left - timer.Left).Duration() > TimeSpan.FromHours(1);
                    if (keepOther) timer = other;
                    if (farApart) timer = timer with { Sure = false };
                }
                found[timer.Raid] = timer;
            }
        return found.Values.ToList();
    }

    static char Digit(char c) => c switch { 'O' or 'o' => '0', 'I' or 'i' or 'l' or 'L' or '|' => '1', 'S' or 's' => '5', 'B' or 'b' => '8', 'Z' or 'z' => '2', _ => c };
}
