using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DDOLauncher;

/// <summary>One window or bar in a DDO .layout file. X/Y/W/H are fractions of the screen (0..1).</summary>
sealed class LayoutElement(XElement el)
{
    public XElement El { get; } = el;
    public string Id => (string?)El.Attribute("ID") ?? "";
    public float X { get => Get("X"); set => Set("X", value); }
    public float Y { get => Get("Y"); set => Set("Y", value); }
    public float W { get => Get("Width"); set => Set("Width", value); }
    public float H { get => Get("Height"); set => Set("Height", value); }
    float Get(string a) => float.TryParse((string?)El.Attribute(a), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
    void Set(string a, float v) => El.SetAttributeValue(a, v.ToString("0.000000", CultureInfo.InvariantCulture));

    public bool IsHotbar => Id == "ShortcutsBar" || HotbarNumber(Id) > 0;
    /// <summary>DDO hotbars can be turned upright in game; those are saved as ..._Vertical_MarkerList.</summary>
    public bool IsVertical => Id.EndsWith("_Vertical_MarkerList", StringComparison.Ordinal);
    /// <summary>The number DDO shows on the bar: the main bar is 1. 0 if this isn't a hotbar.</summary>
    public int BarNumber => Id == "ShortcutsBar" ? 1 : HotbarNumber(Id) is > 0 and var n ? n + 1 : 0;
    /// <summary>What to write on a bar in the preview and the ghost view.</summary>
    public string BarLabel => BarNumber == 1 ? "1 (main)" : BarNumber.ToString();
    /// <summary>The main bar is saved without a direction, so only the others can be turned.</summary>
    public bool CanTurn => BarNumber > 1;
    /// <summary>Makes a bar upright or flat: DDO keeps the direction in the bar's ID. Its position and size aren't touched.</summary>
    public void SetUpright(bool upright)
    {
        if (!CanTurn) return;
        El.SetAttributeValue("ID", BarId(BarNumber, upright));
    }
    public static string BarId(int number, bool upright) =>
        number == 1 ? "ShortcutsBar" : $"UndockedShortcut{number - 1}_{(upright ? "Vertical" : "Horizontal")}_MarkerList";

    /// <summary>The number in a bar's ID. DDO starts counting at the bar after the main one here, so it's one lower than the number on screen.</summary>
    public static int HotbarNumber(string id)
    {
        var m = Regex.Match(id, @"^UndockedShortcut(\d+)_(?:Horizontal|Vertical)_MarkerList$");
        return m.Success ? int.Parse(m.Groups[1].Value) : 0;
    }
}

/// <summary>A DDO UI layout (Documents\Dungeons and Dragons Online\ui\layouts\*.layout), as saved by /ui layout save.</summary>
sealed class DdoLayout
{
    // Pixel sizes of the hotbars at the default UI size, measured from real layout files.
    public static readonly Size MainBarPx = new(403, 46);
    public static readonly Size BarPx = new(402, 44);
    public static readonly Size UprightBarPx = new(42, 398);

    public XDocument Doc { get; }
    public string Name { get; set; }
    public string? FilePath { get; }

    DdoLayout(XDocument doc, string name, string? path) { Doc = doc; Name = name; FilePath = path; }

    /// <summary>DDO's folder inside Documents; the game folder's own settings say what it's called.</summary>
    public static string DocumentFolder { get; private set; } = LocalLauncherConfig.DefaultDocumentFolder;

    public static void UseGameFolder(string gameDir)
    {
        try { DocumentFolder = LocalLauncherConfig.Read(gameDir).DocumentFolder; }
        catch { DocumentFolder = LocalLauncherConfig.DefaultDocumentFolder; }   // game folder not set or not found yet
    }

    public static string DocumentsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), DocumentFolder);
    public static string Folder => Path.Combine(DocumentsPath, "ui", "layouts");

    public static DdoLayout Load(string path) =>
        new(XDocument.Load(path, LoadOptions.PreserveWhitespace), Path.GetFileNameWithoutExtension(path), path);

    public static List<DdoLayout> LoadAll(Action<string>? log = null)
    {
        var list = new List<DdoLayout>();
        if (!Directory.Exists(Folder)) return list;
        foreach (var f in Directory.GetFiles(Folder, "*.layout").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            try { list.Add(Load(f)); }
            catch (Exception ex) { log?.Invoke($"Skipped layout {Path.GetFileName(f)}: {ex.Message}"); }
        }
        return list;
    }

    /// <summary>A layout with nothing in it yet. DDO leaves anything a layout doesn't mention where it is.</summary>
    public static DdoLayout Blank(string name) =>
        new(XDocument.Parse("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"no\" ?>\n<UI><Version Value=\"1.0\"/><Aliases/><Layouts/></UI>"), name, null);

    public DdoLayout Clone(string name) => new(new XDocument(Doc), name, null);

    public IEnumerable<LayoutElement> Elements => Doc.Descendants("Element").Select(e => new LayoutElement(e));

    /// <summary>Guess the screen size this layout was saved at from the hotbars' size (they're a fixed number of pixels).</summary>
    public Size? DetectResolution()
    {
        var bar = Elements.FirstOrDefault(e => LayoutElement.HotbarNumber(e.Id) > 0 && !e.IsVertical && e.W > 0.01 && e.H > 0.005);
        var px = BarPx;
        if (bar == null) { bar = Elements.FirstOrDefault(e => e.Id == "ShortcutsBar" && e.W > 0.01 && e.H > 0.005); px = MainBarPx; }
        if (bar == null) return null;
        int w = (int)Math.Round(px.Width / bar.W), h = (int)Math.Round(px.Height / bar.H);
        // Snap to a common screen size if it's close.
        foreach (var c in LayoutRes.Common)
            if (Math.Abs(c.Width - w) <= c.Width * 0.02 && Math.Abs(c.Height - h) <= c.Height * 0.03) return c;
        return new Size(w, h);
    }

    /// <summary>Moves every window to the same relative spot on a screen of another size, keeping its pixel size.
    /// A window hugging an edge stays on that edge; a centred one stays centred.</summary>
    public void FitTo(Size from, Size to)
    {
        foreach (var e in Elements)
        {
            if (e.W <= 0 || e.H <= 0) continue;
            float nw = Math.Min(1f, e.W * from.Width / to.Width), nh = Math.Min(1f, e.H * from.Height / to.Height);
            e.X = Reanchor(e.X, e.W, nw);
            e.Y = Reanchor(e.Y, e.H, nh);
            e.W = nw; e.H = nh;
        }
    }

    static float Reanchor(float pos, float oldSize, float newSize)
    {
        var free = 1f - oldSize;
        var t = free > 0.001f ? Math.Clamp(pos / free, 0f, 1f) : 0f;
        return t * (1f - newSize);
    }

    /// <summary>Finds a hotbar element, adding it if this layout never had it.</summary>
    LayoutElement Bar(int n)
    {
        var id = n == 0 ? "ShortcutsBar" : $"UndockedShortcut{n}_Horizontal_MarkerList";
        var found = Elements.FirstOrDefault(e => e.Id == id) ?? (n > 0 ? Elements.FirstOrDefault(e => LayoutElement.HotbarNumber(e.Id) == n) : null);
        if (found != null) return found;
        var sibling = Elements.FirstOrDefault(e => LayoutElement.HotbarNumber(e.Id) > 0)?.El.Parent;
        if (sibling == null)
        {
            var layouts = Doc.Root!.Element("Layouts") ?? new XElement("Layouts");
            if (layouts.Parent == null) Doc.Root!.Add(layouts);
            sibling = new XElement("Layout", new XAttribute("ID", n == 0 ? "0x2200000B" : "0x22000069"));
            layouts.Add(sibling);
        }
        var el = new XElement("Element", new XAttribute("Height", "0"), new XAttribute("ID", id), new XAttribute("Width", "0"), new XAttribute("X", "0"), new XAttribute("Y", "0"));
        sibling.Add(el);
        return new LayoutElement(el);
    }

    /// <summary>Where the main bar and <paramref name="count"/>-1 more go, in pixels. With <paramref name="maxHeight"/>, stacks taller than that get more columns.</summary>
    public static List<Rectangle> BarSpots(Size screen, BarArrangement how, int count, int maxHeight = 0)
    {
        const int gap = 2, margin = 4;
        int cw = MainBarPx.Width, ch = MainBarPx.Height;
        int cols = how switch
        {
            BarArrangement.CenterOneColumn or BarArrangement.RightEdge => 1,
            BarArrangement.CenterThreeColumns => 3,
            _ => 2,
        };
        cols = Math.Min(cols, count);
        // Shrink to fewer columns if they won't fit across the screen.
        while (cols > 1 && cols * (cw + gap) + (how == BarArrangement.Split ? screen.Width / 4 : 0) > screen.Width - 2 * margin) cols--;
        // Too tall? Add columns, as long as they fit.
        while (maxHeight > 0 && (count + cols - 1) / cols * (ch + gap) > maxHeight && cols < count && (cols + 1) * (cw + gap) <= screen.Width - 2 * margin) cols++;
        int blockW = cols * cw + (cols - 1) * gap;
        int splitGap = how == BarArrangement.Split ? Math.Max(gap, Math.Min(screen.Width / 4, screen.Width - blockW - 2 * margin)) : 0;
        int totalW = blockW + splitGap;
        int left = how switch
        {
            BarArrangement.BottomLeft => margin,
            BarArrangement.BottomRight or BarArrangement.RightEdge => screen.Width - totalW - margin,
            _ => (screen.Width - totalW) / 2,
        };
        int bottom = screen.Height - margin;

        var spots = new List<Rectangle>();
        for (int i = 0; i < count; i++)
        {
            int row = i / cols, col = i % cols;
            int x = left + col * (cw + gap) + (how == BarArrangement.Split && col >= (cols + 1) / 2 ? splitGap : 0);
            int y = bottom - (row + 1) * ch - row * gap;
            var size = i == 0 ? MainBarPx : BarPx;
            spots.Add(new Rectangle(x, y + (ch - size.Height), size.Width, size.Height));
        }
        return spots;
    }

    /// <summary>Lays out the main bar plus (count-1) extra hotbars for a screen of the given size.</summary>
    public void ArrangeHotbars(Size screen, BarArrangement how, int count)
    {
        if (how == BarArrangement.KeepMine) return;
        count = Math.Clamp(count, 1, MaxBars);
        const int gap = 2, margin = 4;
        var spots = BarSpots(screen, how, count);
        for (int i = 0; i < count; i++)
        {
            var e = Bar(i);
            if (e.IsVertical) continue;   // an upright bar keeps the spot you gave it
            e.W = (float)spots[i].Width / screen.Width; e.H = (float)spots[i].Height / screen.Height;
            e.X = (float)spots[i].X / screen.Width; e.Y = (float)spots[i].Y / screen.Height;
        }
        // Bars you don't use: park them in a column at the top-left so they never cover the new ones.
        int parked = 0;
        foreach (var e in Elements.Where(e => LayoutElement.HotbarNumber(e.Id) >= count && !e.IsVertical).OrderBy(e => LayoutElement.HotbarNumber(e.Id)).ToList())
        {
            int y = margin + 60 + parked++ * (BarPx.Height + gap);
            if (y + BarPx.Height > screen.Height / 2) y = margin + 60; // small screens: overlap rather than run into the bars
            e.W = (float)BarPx.Width / screen.Width; e.H = (float)BarPx.Height / screen.Height;
            e.X = (float)margin / screen.Width; e.Y = (float)y / screen.Height;
        }
    }

    public const int MaxBars = 20;    // counting the main bar
    public const int MaxChats = 8;

    /// <summary>
    /// A new layout for <paramref name="screen"/>: the other windows (map, party, etc.) copied from <paramref name="copyFrom"/>
    /// if given, then exactly <paramref name="bars"/> hotbars (counting the main bar) and <paramref name="chats"/> chat windows.
    /// Bars and chat windows beyond those are left out, so they stay wherever they are in game.
    /// </summary>
    public static DdoLayout CreateNew(string name, Size screen, DdoLayout? copyFrom, Size copySize, int bars, int chats, BarArrangement how)
    {
        DdoLayout l;
        if (copyFrom != null) { l = copyFrom.Clone(name); l.FitTo(copySize, screen); }
        else l = Blank(name);
        bars = Math.Clamp(bars, 1, MaxBars);
        chats = Math.Clamp(chats, 0, MaxChats);

        foreach (var e in l.Elements.Where(e => LayoutElement.HotbarNumber(e.Id) >= bars).ToList()) e.El.Remove();
        l.ArrangeHotbars(screen, how == BarArrangement.KeepMine ? BarArrangement.CenterTwoColumns : how, bars);

        foreach (var e in l.Elements.Where(e => ChatNumber(e.Id) > chats).ToList()) e.El.Remove();
        // New chat windows: about 600x300, filling the bottom corners first, then stacking upward.
        int cw = Math.Min(600, screen.Width / 3), ch = Math.Min(300, screen.Height / 4);
        for (int i = 1; i <= chats; i++)
        {
            var id = $"ChatDisplay{i}";
            if (l.Elements.Any(e => e.Id == id && e.W > 0 && e.H > 0)) continue;
            var e = l.Element("0x2200008B", id);
            int row = (i - 1) / 2;
            int x = i % 2 == 1 ? 0 : screen.Width - cw;
            int y = Math.Max(0, screen.Height - (row + 1) * ch);
            e.W = (float)cw / screen.Width; e.H = (float)ch / screen.Height;
            e.X = (float)x / screen.Width; e.Y = (float)y / screen.Height;
        }
        return l;
    }

    /// <summary>The numbers (as DDO shows them) of the bars that stand upright in this layout.</summary>
    public SortedSet<int> UprightBars() => new(Elements.Where(e => e.IsVertical && e.W > 0).Select(e => e.BarNumber));

    public const string HowToTurn = "Press Ctrl+= to unlock the bars, click the circular arrow on a bar to turn it, then press Ctrl+= again to lock them.";

    /// <summary>Which bars to turn in game before loading a layout, since loading one doesn't turn them. Empty if there are none.</summary>
    public static string TurnSteps(IEnumerable<int> uprightNow, IEnumerable<int> uprightWanted)
    {
        var up = uprightWanted.Except(uprightNow).ToList();
        var flat = uprightNow.Except(uprightWanted).ToList();
        var parts = new List<string>();
        if (up.Count > 0) parts.Add($"{BarList(up)} upright");
        if (flat.Count > 0) parts.Add($"{BarList(flat)} flat");
        return parts.Count == 0 ? "" : $"Turn {string.Join(" and ", parts)}. {HowToTurn}";
    }

    /// <summary>"bar 9", "bars 9 and 10", "bars 5, 9 to 12 and 14".</summary>
    public static string BarList(IEnumerable<int> numbers)
    {
        var n = numbers.Distinct().Order().ToList();
        var runs = new List<string>();
        for (int i = 0; i < n.Count; i++)
        {
            int start = i;
            while (i + 1 < n.Count && n[i + 1] == n[i] + 1) i++;
            if (i - start >= 2) runs.Add($"{n[start]} to {n[i]}");
            else for (int k = start; k <= i; k++) runs.Add(n[k].ToString());
        }
        var list = runs.Count < 2 ? string.Concat(runs) : string.Join(", ", runs.Take(runs.Count - 1)) + " and " + runs[^1];
        return (n.Count == 1 ? "bar " : "bars ") + list;
    }

    public static int ChatNumber(string id)
    {
        var m = Regex.Match(id, @"^ChatDisplay(\d+)$");
        return m.Success ? int.Parse(m.Groups[1].Value) : 0;
    }

    /// <summary>Finds an element by ID, or adds it under the layout group DDO keeps it in.</summary>
    public LayoutElement Element(string groupId, string id)
    {
        var found = Elements.FirstOrDefault(e => e.Id == id);
        if (found != null) return found;
        var layouts = Doc.Root!.Element("Layouts") ?? new XElement("Layouts");
        if (layouts.Parent == null) Doc.Root!.Add(layouts);
        var group = layouts.Elements("Layout").FirstOrDefault(x => (string?)x.Attribute("ID") == groupId);
        if (group == null) { group = new XElement("Layout", new XAttribute("ID", groupId)); layouts.Add(group); }
        var el = new XElement("Element", new XAttribute("Height", "0"), new XAttribute("ID", id), new XAttribute("Width", "0"), new XAttribute("X", "0"), new XAttribute("Y", "0"));
        group.Add(el);
        return new LayoutElement(el);
    }

    public string Save(string name)
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, name + ".layout");
        SaveAs(path);
        return path;
    }

    public void SaveAs(string path)
    {
        var tmp = path + ".tmp";
        using (var w = new StreamWriter(tmp, false, new System.Text.UTF8Encoding(false))) Doc.Save(w);
        File.Move(tmp, path, overwrite: true);
    }

    public static string SafeName(string s)
    {
        s = Regex.Replace(s.Trim(), @"[^A-Za-z0-9_\-]", "");
        return s.Length == 0 ? "Hireling" : s.Length > 40 ? s[..40] : s;
    }

    /// <summary>Short friendly names for the windows people care about.</summary>
    public static string Friendly(string id)
    {
        var n = LayoutElement.HotbarNumber(id);
        if (n > 0) return $"Bar {n + 1}";
        if (ChatNumber(id) is > 1 and var c) return $"Chat {c}";
        return id switch
        {
            "ShortcutsBar" => "Bar 1 (main)",
            "ChatDisplay1" => "Chat",
            "FellowshipDisplay" => "Party",
            "Vitals" or "Vitals_minimal" => "Health",
            "FocusOrb" or "FocusOrb_Classic" => "Target",
            "FocusField" => "Target info",
            "RadarField" => "Minimap",
            "HotQuestJournal_QuestEntry" => "Quest tracker",
            "HotStoryQuestJournal_QuestEntry" => "Story tracker",
            "HenchmanBar" => "Hireling bar",
            "GlobalObjectives" => "Objectives",
            "Hud_NetStatus_Vessel" => "Net status",
            "PendingChallengeButton" => "Challenge",
            _ => id.Replace("_Field", "").Replace("_Menu", "").Replace("_MainField", "").Replace("Field", "").Replace('_', ' '),
        };
    }

    // DDO keeps two versions of some displays and shows only one of them.
    static readonly Dictionary<string, string> Twins = new()
    {
        ["Vitals_minimal"] = "Vitals", ["FocusOrb_Classic"] = "FocusOrb", ["HotStoryQuestJournal_QuestEntry"] = "HotQuestJournal_QuestEntry",
    };

    /// <summary>Second versions that sit in the same spot as the first (same middle, same top or bottom), with their partner.
    /// They're shown and moved as one, so a drag can't leave one behind.</summary>
    public Dictionary<XElement, LayoutElement> SharedSpots()
    {
        var map = new Dictionary<XElement, LayoutElement>();
        foreach (var e in Elements.Where(e => e.W > 0 && Twins.ContainsKey(e.Id)).ToList())
        {
            var main = Elements.FirstOrDefault(m => m.Id == Twins[e.Id] && m.W > 0);
            if (main == null || Math.Abs(main.X + main.W / 2 - e.X - e.W / 2) > 0.002f) continue;
            if (Math.Abs(main.Y - e.Y) < 0.002f || Math.Abs(main.Y + main.H - e.Y - e.H) < 0.002f) map[e.El] = main;
        }
        return map;
    }

    static readonly HashSet<string> Hud = new()
    {
        "ShortcutsBar", "ChatDisplay1", "ChatDisplay2", "FellowshipDisplay", "Vitals", "Vitals_minimal", "FocusOrb", "FocusOrb_Classic",
        "FocusField", "RadarField", "HotQuestJournal_QuestEntry", "HotStoryQuestJournal_QuestEntry", "HenchmanBar", "GlobalObjectives",
        "Hud_NetStatus_Vessel", "PendingChallengeButton",
    };
    public static bool IsHud(string id) => Hud.Contains(id) || LayoutElement.HotbarNumber(id) > 0 || ChatNumber(id) > 0;
}

enum BarArrangement { KeepMine, CenterTwoColumns, CenterOneColumn, CenterThreeColumns, Split, BottomLeft, BottomRight, RightEdge }

static class LayoutRes
{
    public static readonly Size[] Common =
    {
        new(1280, 720), new(1366, 768), new(1440, 900), new(1600, 900), new(1680, 1050), new(1920, 1080), new(1920, 1200),
        new(2560, 1080), new(2560, 1440), new(2560, 1600), new(3440, 1440), new(3840, 1600), new(3840, 2160),
    };

    public static readonly (BarArrangement Value, string Label, string Hint)[] Arrangements =
    {
        (BarArrangement.CenterTwoColumns, "Bottom centre, 2 columns", "Bars stacked in two columns above the bottom middle of the screen."),
        (BarArrangement.CenterOneColumn, "Bottom centre, 1 column", "One tall stack in the middle. Narrowest; good for small windows."),
        (BarArrangement.CenterThreeColumns, "Bottom centre, 3 columns", "Wide and short. Good for big or ultrawide screens."),
        (BarArrangement.Split, "Split around your character", "Two stacks with a gap in the middle so you can see your character."),
        (BarArrangement.BottomLeft, "Bottom-left corner", "Stacked in the bottom-left corner, 2 columns."),
        (BarArrangement.BottomRight, "Bottom-right corner", "Stacked in the bottom-right corner, 2 columns."),
        (BarArrangement.RightEdge, "Right edge, 1 column", "One stack up the bottom-right edge."),
        (BarArrangement.KeepMine, "Keep my bar arrangement", "Only resize the layout for the new screen; bars keep their relative spots."),
    };

    public static Size? Parse(string s)
    {
        var m = Regex.Match(s ?? "", @"(\d{3,5})\s*[xX×]\s*(\d{3,5})");
        return m.Success ? new Size(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)) : null;
    }
}
