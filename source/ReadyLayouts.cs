using System.Xml.Linq;

namespace DDOLauncher;

enum ChatSpot { BottomCorners, BottomLeft, BottomRight, LeftSide, RightSide, TopLeft }
enum ChatSize { Small, Medium, Large }
enum PartySpot { Left, Right, Middle }

/// <summary>What the Ready-made layouts window asks for.</summary>
sealed record ReadyOptions
{
    public Size Screen { get; init; } = new(1920, 1080);
    /// <summary>All hotbars, counting the main bar and the upright ones.</summary>
    public int Bars { get; init; } = 6;
    /// <summary>How many of those stand upright beside the others (the highest-numbered ones).</summary>
    public int Upright { get; init; }
    public BarArrangement Arrangement { get; init; } = BarArrangement.CenterTwoColumns;
    public int Chats { get; init; } = 2;
    public ChatSpot ChatSpot { get; init; } = ChatSpot.BottomCorners;
    public ChatSize ChatSize { get; init; } = ChatSize.Medium;
    public PartySpot Party { get; init; } = PartySpot.Left;
    /// <summary>On very wide screens, keep everything within the middle 16:9 part.</summary>
    public bool KeepCentral { get; init; }
}

sealed record ReadyStyle(string Name, string Hint, ReadyOptions Options)
{
    /// <summary>This style for a screen of the given size, with less chat and fewer bars if it wouldn't all fit.</summary>
    public ReadyOptions For(Size screen, bool keepCentral)
    {
        var o = Options with { Screen = screen, KeepCentral = keepCentral };
        while (!ReadyLayouts.Build("fit", o).Fits)
        {
            if (o.ChatSize != ChatSize.Small) o = o with { ChatSize = ChatSize.Small };
            else if (o.Bars > 10) o = o with { Bars = o.Bars - 2, Upright = Math.Max(0, o.Upright - 2) };
            else if (o.Chats > 1) o = o with { Chats = o.Chats - 1 };
            else if (o.Bars > 3) o = o with { Bars = o.Bars - 1, Upright = 0 };
            else break;
        }
        return o;
    }
}

/// <summary>A finished ready-made layout, plus anything that didn't fit the way it was asked for.</summary>
sealed record ReadyResult(DdoLayout Layout, IReadOnlyList<string> Notes, bool Fits);

/// <summary>
/// Builds complete DDO layouts from a few choices, with no saved layout needed. Everything is placed one piece at a time:
/// each window goes to the free spot nearest to where it belongs, so nothing covers anything else.
/// Windows that aren't part of a layout (bags, bank, character sheet) are left out, so they stay where they are in game.
/// </summary>
static class ReadyLayouts
{
    public static readonly ReadyStyle[] Styles =
    [
        new("Classic", "Bars in the bottom middle, chat in both corners, party on the left.",
            new() { Bars = 6, Chats = 2 }),
        new("Open middle", "Bars on both sides of your character, with your health and target between them.",
            new() { Bars = 10, Arrangement = BarArrangement.Split, Chats = 2 }),
        new("Healer", "The party sits in the middle between your bars, where you can watch everyone's health.",
            new() { Bars = 10, Arrangement = BarArrangement.Split, Chats = 2, Party = PartySpot.Middle }),
        new("Low and wide", "Bars in three short columns, so more of the world shows. One small chat window.",
            new() { Bars = 9, Arrangement = BarArrangement.CenterThreeColumns, Chats = 1, ChatSpot = ChatSpot.LeftSide, ChatSize = ChatSize.Small }),
        new("Lots of hotbars", "Sixteen bars, four of them upright, for casters and characters with many clickies.",
            new() { Bars = 16, Upright = 4, Arrangement = BarArrangement.Split, Chats = 2 }),
        new("Chat watcher", "Three chat windows up the left side (say general, party and combat). Bars stay out of the way.",
            new() { Bars = 6, Chats = 3, ChatSpot = ChatSpot.LeftSide, Party = PartySpot.Right }),
        new("Small alt window", "Just the basics, for an alt in a small window.",
            new() { Bars = 4, Arrangement = BarArrangement.CenterOneColumn, Chats = 1, ChatSpot = ChatSpot.BottomLeft, ChatSize = ChatSize.Small }),
    ];

    public static readonly (ChatSpot Value, string Label)[] ChatSpots =
    [
        (ChatSpot.BottomCorners, "Both bottom corners"), (ChatSpot.BottomLeft, "Bottom left"), (ChatSpot.BottomRight, "Bottom right"),
        (ChatSpot.LeftSide, "Up the left side"), (ChatSpot.RightSide, "Up the right side"), (ChatSpot.TopLeft, "Top left"),
    ];
    public static readonly (ChatSize Value, string Label)[] ChatSizes =
        [(ChatSize.Small, "Small"), (ChatSize.Medium, "Medium"), (ChatSize.Large, "Large")];
    public static readonly (PartySpot Value, string Label)[] PartySpots =
        [(PartySpot.Left, "Left"), (PartySpot.Right, "Right"), (PartySpot.Middle, "Near the middle")];

    public const int MaxUpright = 8;

    // Pixel sizes DDO uses at the default UI size, measured from real layout files. The same at every resolution.
    static readonly Size UprightPx = new(42, 398), PartyPx = new(344, 338), VitalsPx = new(257, 88), VitalsMinPx = new(193, 76),
        TargetPx = new(307, 123), TargetClassicPx = new(135, 185), RadarPx = new(164, 214), HirelingPx = new(437, 43),
        QuestPx = new(339, 280), StoryPx = new(339, 233), ObjectivesPx = new(399, 120);
    const string Hud = "0x2200000B", BarGroup = "0x22000069";
    const int Gap = 4;

    /// <summary>Is this screen so much wider than 16:9 that keeping things central makes a difference?</summary>
    public static bool IsWide(Size s) => s.Width > s.Height * 1.95;

    public static ReadyResult Build(string name, ReadyOptions o)
    {
        var notes = new List<string>();
        var covering = new List<string>();
        var layout = DdoLayout.Blank(name);
        int fw = o.KeepCentral && IsWide(o.Screen) ? o.Screen.Height * 16 / 9 : o.Screen.Width;
        var frame = new Size(fw, o.Screen.Height);
        int offset = (o.Screen.Width - fw) / 2;
        var room = new Room(frame);

        void Put(string group, string id, Rectangle r)
        {
            var e = layout.Element(group, id);
            e.X = (float)(r.X + offset) / o.Screen.Width; e.Y = (float)r.Y / o.Screen.Height;
            e.W = (float)r.Width / o.Screen.Width; e.H = (float)r.Height / o.Screen.Height;
        }
        // Places one window (or says it couldn't). Tries to keep the view of your character clear, but not at any price.
        Rectangle Place(string what, Size size, Point ideal, bool nearCharacter = false)
        {
            if (!nearCharacter && room.Nearest(size, ideal, keepViewClear: true) is { } a) { room.Take(a); return a; }
            if (room.Nearest(size, ideal, keepViewClear: false) is { } b) { room.Take(b, nearCharacter); return b; }
            covering.Add(what);
            var c = new Rectangle(Math.Clamp(ideal.X, 0, Math.Max(0, frame.Width - size.Width)), Math.Clamp(ideal.Y, 0, Math.Max(0, frame.Height - size.Height)), size.Width, size.Height);
            room.Take(c);
            return c;
        }

        // 1. The minimap is always in the top right corner; then the hotbars.
        var radar = new Rectangle(frame.Width - RadarPx.Width, 0, RadarPx.Width, RadarPx.Height);
        room.Take(radar); Put("0x2200009E", "RadarField", radar);
        int bars = Math.Clamp(o.Bars, 1, DdoLayout.MaxBars), upright = Math.Clamp(o.Upright, 0, Math.Min(MaxUpright, bars - 1)), flat = bars - upright;
        var how = o.Arrangement == BarArrangement.KeepMine ? BarArrangement.CenterTwoColumns : o.Arrangement;
        var spots = DdoLayout.BarSpots(frame, how, flat, frame.Height * 6 / 10);
        for (int i = 0; i < flat; i++)
        {
            Put(i == 0 ? Hud : BarGroup, i == 0 ? "ShortcutsBar" : $"UndockedShortcut{i}_Horizontal_MarkerList", spots[i]);
            room.Take(spots[i]);
        }
        var block = spots.Aggregate(Rectangle.Union);

        // 2. Upright bars, hugging the block: outward on both sides, or inward if the block is in a corner.
        int l = block.Left, r = block.Right;
        for (int i = 0; i < upright; i++)
        {
            bool onLeft = how switch { BarArrangement.BottomLeft => false, BarArrangement.BottomRight or BarArrangement.RightEdge => true, _ => i % 2 == 0 };
            int x = onLeft ? l -= UprightPx.Width + 2 : (r += UprightPx.Width + 2) - UprightPx.Width;
            var spot = Place("upright bars", UprightPx, new Point(x, block.Bottom - UprightPx.Height));
            Put(BarGroup, $"UndockedShortcut{flat + i}_Vertical_MarkerList", spot);
        }

        // 3. The hireling bar, at the top.
        Put(Hud, "HenchmanBar", Place("hireling bar", HirelingPx, new Point((frame.Width - HirelingPx.Width) / 2, 48)));

        // 4. The middle: party (if wanted there), your health, your target. In the gap between split bars, or just above the bars.
        int mid = frame.Width / 2;
        var gapWidth = how == BarArrangement.Split ? GapAt(spots, mid) : 0;
        if (o.Party == PartySpot.Middle)
        {
            var ideal = new Point(mid - PartyPx.Width / 2, frame.Height - PartyPx.Height - Gap);
            Put(Hud, "FellowshipDisplay", Place("party", PartyPx, ideal));
        }
        var targetSlot = new Size(TargetPx.Width, TargetClassicPx.Height);   // room for either kind of target display
        Point vitalsAt, targetAt;
        if (gapWidth >= TargetPx.Width && o.Party != PartySpot.Middle)
        {
            vitalsAt = new Point(mid - VitalsPx.Width / 2, frame.Height - VitalsPx.Height - Gap);
            targetAt = new Point(mid - targetSlot.Width / 2, vitalsAt.Y - targetSlot.Height - Gap);
        }
        else
        {
            int pair = VitalsPx.Width + Gap + targetSlot.Width, floor = room.FloorUnder(mid - pair / 2, pair);
            vitalsAt = new Point(mid - pair / 2, floor - VitalsPx.Height - Gap);
            targetAt = new Point(vitalsAt.X + VitalsPx.Width + Gap, floor - targetSlot.Height - Gap);
        }
        // DDO has two looks for each; only the one you use matters, so both go in the same spot.
        var vitals = Place("health display", VitalsPx, vitalsAt, nearCharacter: true);
        Put(Hud, "Vitals", vitals); Put(Hud, "Vitals_minimal", BottomCentre(vitals, VitalsMinPx));
        var target = Place("target display", targetSlot, targetAt, nearCharacter: true);
        Put(Hud, "FocusOrb", BottomCentre(target, TargetPx)); Put(Hud, "FocusOrb_Classic", BottomCentre(target, TargetClassicPx));

        // 5. Quest tracker under the minimap. DDO shows the story tracker in the same place.
        int questH = Math.Min(QuestPx.Height, frame.Height / 4);
        var quest = Place("quest tracker", new Size(QuestPx.Width, questH), new Point(frame.Width - QuestPx.Width, radar.Bottom + Gap));
        Put("0x2200004A", "HotQuestJournal_QuestEntry", quest);
        Put("0x220006ED", "HotStoryQuestJournal_QuestEntry", new Rectangle(quest.X, quest.Y, StoryPx.Width, Math.Min(StoryPx.Height, questH)));

        // 6. A party list at the side goes in before chat only where chat would otherwise take its place.
        if (o.Party != PartySpot.Middle)
        {
            int x = o.Party == PartySpot.Left ? 0 : frame.Width - PartyPx.Width;
            int y = o.Party == PartySpot.Left ? (o.ChatSpot == ChatSpot.TopLeft ? frame.Height / 2 : 160) : quest.Bottom + Gap;
            Put(Hud, "FellowshipDisplay", Place("party", PartyPx, new Point(x, y)));
        }

        // 7. Chat windows, shrunk a little if that keeps them in their corner.
        int chats = Math.Clamp(o.Chats, 0, DdoLayout.MaxChats);
        var want = o.ChatSize switch { ChatSize.Small => new Size(420, 200), ChatSize.Large => new Size(800, 420), _ => new Size(600, 300) };
        want = new Size(Math.Min(want.Width, frame.Width * 2 / 5), Math.Min(want.Height, frame.Height * 2 / 5));
        bool shrunk = false, moved = false;
        for (int i = 0; i < chats; i++)
        {
            bool right = o.ChatSpot switch { ChatSpot.BottomRight or ChatSpot.RightSide => true, ChatSpot.BottomCorners => i % 2 == 1, _ => false };
            bool top = o.ChatSpot == ChatSpot.TopLeft;
            Rectangle? got = null;
            // The first chat on a side sits right in the corner, a bit narrower if need be, rather than floating above the bars.
            bool inCorner = i < (o.ChatSpot == ChatSpot.BottomCorners ? 2 : 1);
            for (int pct = 100; pct >= 70 && got == null && inCorner; pct -= 2)
            {
                var size = new Size(want.Width * pct / 100, want.Height);
                var at = new Point(right ? frame.Width - size.Width : 0, top ? 0 : frame.Height - size.Height);
                if (room.IsFree(new Rectangle(at, size))) got = new Rectangle(at, size);
            }
            for (int pct = 100; pct >= 50 && got == null; pct -= 5)
            {
                var size = new Size(Math.Max(260, want.Width * pct / 100), Math.Max(120, want.Height * pct / 100));
                int x = right ? frame.Width - size.Width : 0;
                if (room.InColumn(size, x, fromTop: top) is { } hit) { got = hit; shrunk |= pct < 70; }
            }
            if (got == null)
            {
                moved = true;
                var size = new Size(Math.Max(260, want.Width / 2), Math.Max(120, want.Height / 2));
                got = Place($"chat window {i + 1}", size, new Point(right ? frame.Width - size.Width : 0, top ? 0 : frame.Height - size.Height));
            }
            else room.Take(got.Value);
            Put("0x2200008B", $"ChatDisplay{i + 1}", got.Value);
        }
        if (covering.Count > 0)
            notes.Add($"There's no free room for: {string.Join(", ", covering.Distinct())}. In this layout they cover something; try fewer or smaller pieces.");
        if (moved) notes.Add("Not every chat window fits on that side, so some went to the nearest free spot.");
        else if (shrunk) notes.Add("Chat windows are smaller than you asked, to fit beside the rest.");

        // 8. Raid and event objectives: the only piece that isn't always on screen, so it takes what's left.
        if (room.Nearest(ObjectivesPx, new Point(frame.Width - ObjectivesPx.Width - RadarPx.Width - Gap, Gap), keepViewClear: true) is { } obj)
            Put("0x2200084D", "GlobalObjectives", obj);

        if (room.CoversView) notes.Add("That's a lot for this screen size: some of it is close to your character. Try fewer bars or chat windows.");
        return new ReadyResult(layout, notes, covering.Count == 0 && !moved && !room.CoversView);
    }

    static Rectangle BottomCentre(Rectangle slot, Size s) => new(slot.X + (slot.Width - s.Width) / 2, slot.Bottom - s.Height, s.Width, s.Height);

    static int GapAt(IReadOnlyList<Rectangle> bars, int mid)
    {
        if (bars.Any(b => b.Left < mid && b.Right > mid)) return 0;
        int left = bars.Where(b => b.Right <= mid).Select(b => b.Right).DefaultIfEmpty(0).Max();
        int right = bars.Where(b => b.Left >= mid).Select(b => b.Left).DefaultIfEmpty(mid * 2).Min();
        return right - left;
    }

    /// <summary>What to do in game before loading the layout, as DDO doesn't do these parts itself.</summary>
    public static string BeforeLoading(ReadyOptions o)
    {
        int upright = Math.Clamp(o.Upright, 0, Math.Min(MaxUpright, o.Bars - 1)), first = o.Bars - upright;
        var parts = new List<string>();
        if (o.Bars > 1) parts.Add($"turn on hotbars until you have {o.Bars}");
        if (upright == 1) parts.Add($"turn bar {first} upright");
        else if (upright > 1) parts.Add($"turn bars {first} to {o.Bars - 1} upright");
        if (o.Chats > 1) parts.Add($"undock chat tabs until you have {o.Chats} chat windows");
        return parts.Count == 0 ? "" : "The first time, in game: " + string.Join(", ", parts) + ". A layout moves windows but can't open or turn them.";
    }

    /// <summary>The screen while it's being filled: knows what's taken and finds free spots.</summary>
    sealed class Room(Size screen)
    {
        readonly List<Rectangle> _taken = new();
        // Where your character stands and what's right ahead.
        readonly Rectangle _view = Rectangle.FromLTRB(screen.Width * 40 / 100, screen.Height * 28 / 100, screen.Width * 60 / 100, screen.Height * 62 / 100);

        public void Take(Rectangle r, bool nearCharacter = false)
        {
            _taken.Add(r);
            CoversView |= !nearCharacter && r.IntersectsWith(_view);
        }
        /// <summary>Has anything had to go in the view, other than what belongs near your character?</summary>
        public bool CoversView { get; private set; }

        public bool IsFree(Rectangle r) => Free(r, keepViewClear: true);

        bool Free(Rectangle r, bool keepViewClear) =>
            r.X >= 0 && r.Y >= 0 && r.Right <= screen.Width && r.Bottom <= screen.Height &&
            !_taken.Any(t => t.IntersectsWith(r)) && !(keepViewClear && _view.IntersectsWith(r));

        /// <summary>The free spot closest to <paramref name="ideal"/>. The best one always touches something, so only those are tried.</summary>
        public Rectangle? Nearest(Size s, Point ideal, bool keepViewClear)
        {
            var xs = new HashSet<int> { ideal.X, 0, screen.Width - s.Width };
            var ys = new HashSet<int> { ideal.Y, 0, screen.Height - s.Height };
            foreach (var t in keepViewClear ? _taken.Append(_view) : _taken)
            {
                xs.Add(t.Left - s.Width - Gap); xs.Add(t.Right + Gap);
                ys.Add(t.Top - s.Height - Gap); ys.Add(t.Bottom + Gap);
            }
            Rectangle? best = null; long bestD = long.MaxValue;
            foreach (var x in xs)
                foreach (var y in ys)
                {
                    long dx = x - ideal.X, dy = y - ideal.Y, d = dx * dx + dy * dy;
                    if (d >= bestD) continue;
                    var r = new Rectangle(x, y, s.Width, s.Height);
                    if (Free(r, keepViewClear)) { best = r; bestD = d; }
                }
            return best;
        }

        /// <summary>The first free spot going up (or down) the screen at exactly this x.</summary>
        public Rectangle? InColumn(Size s, int x, bool fromTop)
        {
            var ys = new List<int> { fromTop ? 0 : screen.Height - s.Height };
            ys.AddRange(_taken.Select(t => fromTop ? t.Bottom + Gap : t.Top - s.Height - Gap));
            foreach (var y in fromTop ? ys.Order() : ys.OrderDescending())
            {
                var r = new Rectangle(x, y, s.Width, s.Height);
                if (Free(r, keepViewClear: true)) return r;
            }
            return null;
        }

        /// <summary>The y that something of this width, at this x, can stand on: the top of the highest thing at the bottom there.</summary>
        public int FloorUnder(int x, int width)
        {
            int y = screen.Height;
            foreach (var t in _taken.Where(t => t.Left < x + width && t.Right > x && t.Top > screen.Height * 35 / 100)) y = Math.Min(y, t.Top);
            return y;
        }
    }
}
