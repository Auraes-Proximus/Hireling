using System.Text;
using System.Text.Json;

namespace DDOLauncher;

/// <summary>One raid you finished. Hireling only knows what you log here; it never reads the game.</summary>
public sealed class RaidEntry
{
    public DateTime TimestampUtc { get; set; }
    public string RaidName { get; set; } = "";
    public string PartyName { get; set; } = "";
    public List<RaidCharacter> Characters { get; set; } = new();
    public double LockoutHours { get; set; }
    /// <summary>Always worked out from the two values above; it's in the file for anyone reading it.</summary>
    public DateTime UnlockUtc => TimestampUtc.AddHours(LockoutHours);
}

/// <summary>Name and server are copied, so the history still reads right after a character is renamed or removed.</summary>
public sealed class RaidCharacter
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Server { get; set; } = "";
}

/// <summary>The raid history, in raid-log.json next to config.json.</summary>
static class RaidLog
{
    const int Most = 2000;
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string FilePath => Path.Combine(Path.GetDirectoryName(ConfigStore.ConfigPath)!, "raid-log.json");

    /// <summary>Oldest first. A file that can't be read is set aside, not overwritten.</summary>
    public static List<RaidEntry> Load(string path, Action<string> log)
    {
        if (!File.Exists(path)) return new();
        try
        {
            var list = JsonSerializer.Deserialize<List<RaidEntry?>>(File.ReadAllText(path), Options) ?? new();
            var ok = list.OfType<RaidEntry>().Where(e => e.LockoutHours is >= 0 and < 24 * 366 && e.TimestampUtc.Year is > 2000 and < 9000).ToList();
            foreach (var e in ok)
            {
                e.RaidName ??= ""; e.PartyName ??= "";
                e.Characters = (e.Characters ?? new()).Where(c => c != null).ToList();
                foreach (var c in e.Characters) { c.Id ??= ""; c.Name ??= ""; c.Server ??= ""; }
            }
            return ok.OrderBy(e => e.TimestampUtc).ToList();
        }
        catch (JsonException)
        {
            var aside = Path.Combine(Path.GetDirectoryName(path)!, $"raid-log-damaged-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.Move(path, aside);
            log($"The raid history couldn't be read, so a new one was started. The old file is {aside}");
            return new();
        }
    }

    public static void Save(string path, List<RaidEntry> entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (entries.Count > Most) entries.RemoveRange(0, entries.Count - Most);
        ConfigStore.WriteSafely(path, JsonSerializer.Serialize(entries, Options));
    }
}

/// <summary>Who can raid now and who can raid when, worked out from the running timers.</summary>
sealed record Unlock(string Name, DateTime EndsUtc, List<CharacterEntry> Characters);

sealed record PartyUnlock(string Party, string Name, DateTime EndsUtc);

static class RaidPlan
{
    static bool Named(CharacterEntry c) => !string.IsNullOrWhiteSpace(c.Name);

    /// <summary>Timers still running, soonest first; the same raid ending in the same minute is one line.</summary>
    public static List<Unlock> Upcoming(AppConfig cfg, DateTime nowUtc) =>
        cfg.Timers.Where(t => t.EndsUtc > nowUtc)
            .Select(t => (Timer: t, Who: cfg.FindCharacter(t.CharacterId))).Where(x => x.Who != null)
            .GroupBy(x => (Name: x.Timer.Name.ToLowerInvariant(), Minute: x.Timer.EndsUtc.Ticks / TimeSpan.TicksPerMinute))
            .Select(g => new Unlock(g.First().Timer.Name, g.Max(x => x.Timer.EndsUtc), g.Select(x => x.Who!).DistinctBy(c => c.Id).ToList()))
            .OrderBy(u => u.EndsUtc).ThenBy(u => u.Name, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Characters with no timer running at all, in Party list order.</summary>
    public static List<CharacterEntry> Free(AppConfig cfg, DateTime nowUtc)
    {
        var busy = cfg.Timers.Where(t => t.EndsUtc > nowUtc).Select(t => t.CharacterId).ToHashSet();
        return cfg.Characters.Where(c => Named(c) && !busy.Contains(c.Id)).ToList();
    }

    /// <summary>For each saved party of two or more: when its last member comes off each raid someone in it is waiting for.</summary>
    public static List<PartyUnlock> Parties(AppConfig cfg, DateTime nowUtc) =>
        cfg.Groups.Where(g => g.CharacterIds.Count > 1)
            .SelectMany(g => cfg.Timers.Where(t => t.EndsUtc > nowUtc && g.CharacterIds.Contains(t.CharacterId))
                .GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .Select(t => new PartyUnlock(g.Name, t.Key, t.Max(x => x.EndsUtc))))
            .OrderBy(p => p.EndsUtc).ToList();

    /// <summary>"Today 8:15 PM", "Tomorrow 8:15 PM", "Fri Jan 2, 8:15 PM".</summary>
    public static string When(DateTime utc, DateTime nowUtc)
    {
        var t = utc.ToLocalTime(); var days = (t.Date - nowUtc.ToLocalTime().Date).Days;
        return days switch { 0 => $"Today {t:h:mm tt}", 1 => $"Tomorrow {t:h:mm tt}", _ => t.ToString("ddd MMM d, h:mm tt") };
    }

    const int DiscordLimit = 2000;

    /// <summary>Text for a Discord message. Times use Discord's own codes, so everyone in the guild sees them in their own time zone.</summary>
    public static string ForDiscord(AppConfig cfg, DateTime nowUtc)
    {
        static string Safe(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"([\\*_~`|>#\[\]<@])", @"\$1");
        static string Time(DateTime utc) { var u = new DateTimeOffset(utc).ToUnixTimeSeconds(); return $"<t:{u}:f> (<t:{u}:R>)"; }
        static string Names(IEnumerable<CharacterEntry> list)
        {
            var all = list.Where(Named).Select(c => Safe(c.Name)).ToList();
            return string.Join(", ", all.Take(20)) + (all.Count > 20 ? $" and {all.Count - 20} more" : "");
        }

        var lines = new List<string>();
        var free = Free(cfg, nowUtc);
        lines.Add("**Ready now:** " + (free.Count == 0 ? "nobody" : Names(free)));
        foreach (var u in Upcoming(cfg, nowUtc).Where(u => u.Characters.Any(Named)))
            lines.Add($"**{Safe(u.Name)}:** {Names(u.Characters)}, off timer {Time(u.EndsUtc)}");
        foreach (var p in Parties(cfg, nowUtc))
            lines.Add($"**Full party \"{Safe(p.Party)}\"** can run {Safe(p.Name)} {Time(p.EndsUtc)}");

        var sb = new StringBuilder("**Raid timers**");
        const string more = "\n...and more";
        for (int i = 0; i < lines.Count; i++)
        {
            int spare = i == lines.Count - 1 ? 0 : more.Length;
            if (sb.Length + 1 + lines[i].Length + spare > DiscordLimit) { sb.Append(more); break; }
            sb.Append('\n').Append(lines[i]);
        }
        return sb.ToString();
    }
}

/// <summary>Quick pop-up after a raid: which raid, who was there. Enter logs it and starts everyone's timer.</summary>
sealed class LogRaidDialog : Form
{
    readonly DarkComboBox _raid = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, JumpAsYouType = true, MaxDropDownItems = 14 };
    readonly TextBox _party = new() { Dock = DockStyle.Fill, PlaceholderText = "optional" };
    readonly PartyListView _who = new() { View = View.Details, CheckBoxes = true, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.None, MultiSelect = false, HideSelection = false, Dock = DockStyle.Fill };
    readonly NumericUpDown _d = new() { Minimum = 0, Maximum = 30, Width = 56 };
    readonly NumericUpDown _h = new() { Minimum = 0, Maximum = 23, Width = 56 };
    readonly NumericUpDown _m = new() { Minimum = 0, Maximum = 59, Width = 56 };
    readonly Label _note = new() { AutoSize = true, MaximumSize = new Size(400, 0), Tag = "muted", Font = Theme.Small, Margin = new Padding(3, 4, 3, 4) };
    readonly Label _err = new() { AutoSize = true };

    public string RaidName => _raid.Text.Trim();
    public string PartyName => _party.Text.Trim();
    public int Minutes => (int)(_d.Value * 24 * 60 + _h.Value * 60 + _m.Value);
    public List<CharacterEntry> Chosen => _who.Items.Cast<ListViewItem>().Where(i => i.Checked).Select(i => (CharacterEntry)i.Tag!).ToList();

    public LogRaidDialog(AppConfig cfg, IReadOnlyList<RaidEntry> history, IReadOnlyCollection<string> ticked, string party, bool overGame)
    {
        Ui.SetupDialog(this, "Log raid", 500);
        if (overGame)
        {
            // Opened by the hotkey: Hireling itself may be hidden, and the game is in front.
            StartPosition = FormStartPosition.CenterScreen; TopMost = true; ShowInTaskbar = true; Icon = Theme.AppIcon();
            Shown += (_, _) => WindowCycler.Activate(Handle);
        }
        var g = Ui.Grid(2);
        g.Controls.Add(Ui.Lbl("Raid"), 0, 0); g.Controls.Add(_raid, 1, 0);
        g.Controls.Add(Ui.Lbl("Who was there"), 0, 1);
        var well = new Card { Dock = DockStyle.Fill, Height = 220, Padding = new Padding(4), Margin = new Padding(3) };
        well.Controls.Add(_who);
        g.Controls.Add(well, 1, 1);
        g.Controls.Add(Ui.Lbl("Party name"), 0, 2); g.Controls.Add(Card.Field(_party), 1, 2);
        var len = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        foreach (var (box, unit) in new[] { (_d, "days"), (_h, "hours"), (_m, "minutes") })
        {
            len.Controls.Add(Card.Field(box, 70));
            len.Controls.Add(new Label { Text = unit, AutoSize = true, Margin = new Padding(2, 9, 10, 0) });
        }
        g.Controls.Add(Ui.Lbl("Time left"), 0, 3); g.Controls.Add(len, 1, 3);
        g.Controls.Add(_note, 1, 4);
        g.Controls.Add(_err, 1, 5);
        Controls.Add(g);
        Controls.Add(Ui.OkCancel(this, Check));
        if (AcceptButton is RoundButton ok) ok.Text = "Log raid";

        _who.Columns.Add("Character", 170); _who.Columns.Add("Account", 200);
        Theme.StyleListView(_who);
        foreach (var c in cfg.Characters)
            _who.Items.Add(new ListViewItem(new[] { c.DisplayName, cfg.FindAccount(c.AccountId)?.Username ?? "?" }) { Tag = c, Checked = ticked.Contains(c.Id) });
        var first = _who.Items.Cast<ListViewItem>().FirstOrDefault(i => i.Checked);
        Load += (_, _) => { if (first != null) _who.EnsureVisible(first.Index); };
        // Windows also reports ticks while the list is still being filled, so count once things settle.
        _who.ItemChecked += (_, _) => { if (IsHandleCreated) BeginInvoke(Count); };
        Shown += (_, _) => Count();

        // Same list as the timers, plus any other name in your history.
        foreach (var n in TimerDialog.AllRaids().Concat(history.Select(e => e.RaidName).Where(n => n != "")).Distinct(StringComparer.OrdinalIgnoreCase)) _raid.Items.Add(n);
        if (history.LastOrDefault(e => e.RaidName != "")?.RaidName is { } last)
            _raid.SelectedIndex = _raid.Items.Cast<string>().ToList().FindIndex(i => i.Equals(last, StringComparison.OrdinalIgnoreCase));
        _party.Text = party;
        _d.Value = TimerDialog.RaidLockout / (24 * 60); _h.Value = TimerDialog.RaidLockout / 60 % 24; _m.Value = TimerDialog.RaidLockout % 60;
        Count();
        ActiveControl = _raid;
    }

    void Count()
    {
        int n = Chosen.Count;
        _note.Text = $"{(n == 1 ? "1 character" : $"{n} characters")} ticked. Press Enter to add this to your raid history and start {(n == 1 ? "that timer" : "all their timers")}. " +
                     "Logging it late? Put in the time /quest shows.";
    }

    bool Check()
    {
        _err.ForeColor = Color.FromArgb(230, 110, 100);
        if (RaidName == "") { _err.Text = "Pick a raid."; return false; }
        if (Chosen.Count == 0) { _err.Text = "Tick who was in the raid."; return false; }
        if (Minutes <= 0) { _err.Text = "Set the time left."; return false; }
        return true;
    }
}
