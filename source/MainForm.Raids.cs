namespace DDOLauncher;

/// <summary>Raid log, "Next unlocks" and the raid history on the Timers tab.</summary>
sealed partial class MainForm
{
    readonly HintListView _unlocks = new() { View = View.Details, FullRowSelect = true, Dock = DockStyle.Fill, HideSelection = false, MultiSelect = false, ShowItemToolTips = true };
    readonly HintListView _history = new() { View = View.Details, FullRowSelect = true, Dock = DockStyle.Fill, HideSelection = false, MultiSelect = true, ShowItemToolTips = true };
    readonly List<(RoundButton Tab, Control List, Control[] Buttons)> _timerViews = new();
    List<RaidEntry> _raids = new();
    bool _loggingRaid;

    /// <summary>The strip above the list that picks what the Timers tab shows. The buttons below follow along.</summary>
    Control BuildTimerViews(params (string Text, Control List, Control[] Buttons)[] views)
    {
        var strip = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Padding = new Padding(0, 0, 0, 6) };
        foreach (var (text, list, buttons) in views)
        {
            var tab = new RoundButton { Text = text, IsTab = true, Margin = new Padding(0, 0, 4, 0) };
            tab.Click += (_, _) => ShowTimerView(tab);
            _timerViews.Add((tab, list, buttons));
            strip.Controls.Add(tab);
        }
        return strip;
    }

    void ShowTimerView(RoundButton tab)
    {
        foreach (var (t, list, buttons) in _timerViews)
        {
            bool on = t == tab;
            t.Active = on; t.Invalidate();
            list.Visible = on;
            foreach (var b in buttons) b.Visible = on;
        }
    }

    void SetUpRaidLists()
    {
        try { _raids = RaidLog.Load(RaidLog.FilePath, Log); }
        catch (Exception ex) { Log($"Couldn't read the raid history: {ex.Message}"); _raidsUnread = true; }
        foreach (var (text, width) in new[] { ("When", 200), ("Raid", 230), ("Who", 300), ("In", 90) }) _unlocks.Columns.Add(text, width);
        _unlocks.EmptyText = "Nothing to show yet.\nAdd characters on the Party tab, then log a raid here.";
        _unlocks.EmptyGlyph = "\uE787";
        foreach (var (text, width) in new[] { ("Logged", 170), ("Raid", 230), ("Party", 120), ("Unlocks", 170), ("Who", 240) }) _history.Columns.Add(text, width);
        _history.EmptyText = "No raids logged yet.\nPress Log raid when you finish one.";
        _history.EmptyGlyph = "\uE81C";
        _history.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) RemoveRaids(); };
        Theme.StyleListView(_unlocks);
        Theme.StyleListView(_history);
    }
    /// <summary>The history file is there but couldn't be opened, so don't write over it.</summary>
    bool _raidsUnread;

    static string NameList(IEnumerable<CharacterEntry> list) => string.Join(", ", list.Select(c => c.DisplayName));

    void RefreshUnlocks()
    {
        var now = DateTime.UtcNow;
        var rows = new List<string[]>();
        var free = RaidPlan.Free(_cfg, now);
        if (free.Count > 0) rows.Add(new[] { "● Ready now", "Anything (no timers running)", NameList(free), "" });
        foreach (var t in _cfg.Timers.Where(t => t.EndsUtc <= now).GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase))
        {
            var who = t.Select(x => _cfg.FindCharacter(x.CharacterId)).OfType<CharacterEntry>().DistinctBy(c => c.Id).ToList();
            if (who.Count > 0) rows.Add(new[] { "● Ready now", t.Key, NameList(who), "" });
        }
        var later = RaidPlan.Upcoming(_cfg, now).Select(u => (u.EndsUtc, Row: new[] { RaidPlan.When(u.EndsUtc, now), u.Name, (u.Characters.Count > 1 ? $"{u.Characters.Count} characters: " : "") + NameList(u.Characters), GameTimer.Short(u.EndsUtc - now) }))
            .Concat(RaidPlan.Parties(_cfg, now).Select(p => (p.EndsUtc, Row: new[] { RaidPlan.When(p.EndsUtc, now), p.Name, $"Full party: {p.Party}", GameTimer.Short(p.EndsUtc - now) })));
        rows.AddRange(later.OrderBy(x => x.EndsUtc).Select(x => x.Row));
        FillRows(_unlocks, rows.Select(r => new ListViewItem(r) { ToolTipText = r[2] }));
    }

    void RefreshHistory()
    {
        var now = DateTime.UtcNow;
        var sel = _history.SelectedItems.Cast<ListViewItem>().Select(i => i.Tag).ToHashSet();
        FillRows(_history, _raids.AsEnumerable().Reverse().Select(e =>
        {
            var who = string.Join(", ", e.Characters.Select(c => c.Name == "" ? "(character select)" : c.Name));
            return new ListViewItem(new[]
            {
                e.TimestampUtc.ToLocalTime().ToString("ddd MMM d, h:mm tt"), e.RaidName, e.PartyName,
                e.UnlockUtc <= now ? "● Unlocked" : RaidPlan.When(e.UnlockUtc, now), who,
            }) { Tag = e, ToolTipText = who, Selected = sel.Contains(e) };
        }));
    }

    static void FillRows(ListView list, IEnumerable<ListViewItem> rows)
    {
        // Refreshed every 15 seconds: leave the list alone (and where it's scrolled to) when nothing changed.
        var items = rows.ToArray();
        static string Key(ListViewItem i) => string.Join("\u001f", i.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(s => s.Text));
        if (items.Select(Key).SequenceEqual(list.Items.Cast<ListViewItem>().Select(Key))) return;
        list.BeginUpdate();
        list.Items.Clear();
        list.Items.AddRange(items);
        list.EndUpdate();
    }

    /// <summary>Asks which raid and who, then writes the history and starts everyone's timer.</summary>
    void AskLogRaid(bool overGame = false)
    {
        if (_cfg.Characters.Count == 0) { Log("Add a character on the Party tab first."); return; }
        // The hotkey still arrives while another of our windows is open.
        if (_loggingRaid || overGame && Application.OpenForms.Cast<Form>().Any(f => f.Modal)) return;
        _loggingRaid = true;
        try
        {
            // Whoever is in game, or else whoever is ticked.
            var who = _cfg.LiveClients().Select(r => r.CharacterId).Where(id => _cfg.FindCharacter(id) != null).ToHashSet();
            if (who.Count == 0) who = _ticked.ToHashSet();
            var party = _cfg.Groups.FirstOrDefault(g => who.Count > 0 && who.SetEquals(g.CharacterIds))?.Name ?? "";
            using var d = new LogRaidDialog(_cfg, _raids, who, party, overGame);
            if (d.ShowDialog(this) != DialogResult.OK) return;
            LogRaid(d.RaidName, d.Chosen, DateTime.UtcNow, d.Minutes / 60.0, d.PartyName);
        }
        finally { _loggingRaid = false; }
    }

    /// <summary>The one way a raid gets logged: writes the history and starts each character's timer from when the raid was finished.
    /// A finish in the past is fine. Timers that would already be over aren't started, and a later run's timer isn't replaced by an older one.</summary>
    void LogRaid(string raidName, IReadOnlyList<CharacterEntry> characters, DateTime finishedUtc, double lockoutHours, string partyName = "")
    {
        var now = DateTime.UtcNow;
        var entry = new RaidEntry
        {
            TimestampUtc = finishedUtc, RaidName = raidName, PartyName = partyName, LockoutHours = lockoutHours,
            Characters = characters.Select(c => new RaidCharacter { Id = c.Id, Name = c.Name, Server = c.Server == "" ? _cfg.DefaultServer : c.Server }).ToList(),
        };
        bool old = finishedUtc < now.AddMinutes(-1);
        if (entry.UnlockUtc > now)
            foreach (var c in characters)
            {
                if (old && _cfg.Timers.Any(t => t.CharacterId == c.Id && t.Name.Equals(raidName, StringComparison.OrdinalIgnoreCase) && t.EndsUtc >= entry.UnlockUtc)) continue;
                PutTimer(c.Id, raidName, (int)Math.Round(lockoutHours * 60), finishedUtc);
            }
        var at = _raids.FindLastIndex(e => e.TimestampUtc <= finishedUtc) + 1;
        _raids.Insert(at, entry);   // oldest first
        Save(); SaveRaids(); RefreshTimers(); RefreshInGame();
        Log($"Raid logged: {raidName}, {characters.Count} character{(characters.Count == 1 ? "" : "s")} ({NameList(characters)}), " +
            (entry.UnlockUtc > now ? $"off timer {RaidPlan.When(entry.UnlockUtc, now)}." : "already off timer."));
    }

    void SaveRaids()
    {
        if (_raidsUnread) { Log("The raid history file couldn't be read earlier, so this wasn't added to it. The timers are fine."); return; }
        try { RaidLog.Save(RaidLog.FilePath, _raids); }
        catch (Exception ex) { Problem($"Couldn't save the raid history: {ex.Message}"); }
    }

    void RemoveRaids()
    {
        var sel = _history.SelectedItems.Cast<ListViewItem>().Select(i => (RaidEntry)i.Tag!).ToList();
        if (sel.Count == 0) { Log("Pick a raid in the history first."); return; }
        if (Msg.Show(this, $"Remove {(sel.Count == 1 ? $"this {sel[0].RaidName} run" : $"{sel.Count} raids")} from the history?\n\nTimers that are running stay; remove those under Timers.",
                "Raid history", MessageBoxButtons.OKCancel, MessageBoxIcon.Question, ok: "Remove") != DialogResult.OK) return;
        _raids.RemoveAll(sel.Contains);
        SaveRaids(); RefreshHistory();
    }

    void CopyForDiscord()
    {
        try
        {
            Clipboard.SetText(RaidPlan.ForDiscord(_cfg, DateTime.UtcNow));
            Log("Raid timers copied. Paste them in Discord with Ctrl+V; everyone sees the times in their own time zone.");
        }
        catch (System.Runtime.InteropServices.ExternalException) { Log("Couldn't copy: another program is using the clipboard. Try again."); }
    }
}
