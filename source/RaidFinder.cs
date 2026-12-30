using System.Diagnostics;

namespace DDOLauncher;

/// <summary>A raid someone probably did, waiting for you to say yes.</summary>
sealed record FoundRaid(CharacterEntry Character, string Raid, DateTime ReadyUtc, bool FromGame, bool Sure)
{
    /// <summary>When the lockout began, worked back from when it ends.</summary>
    public DateTime FinishedUtc => ReadyUtc - RaidNames.Lockout;
}

/// <summary>
/// Collects raids from the sources you've turned on (DDO Audit, the game's /quest list) and leaves out those you already have a timer for.
/// It never logs anything by itself.
/// </summary>
static class RaidFinder
{
    public static async Task<(List<FoundRaid> Found, List<string> Notes)> FindAsync(AppConfig cfg, IReadOnlyList<RaidEntry> logged, CancellationToken ct)
    {
        var found = new List<FoundRaid>();
        var notes = new List<string>();
        if (cfg.FindRaidsInGame)
        {
            Diagnostics.OcrLast = $"{Diagnostics.Now}, didn't finish";
            int seen = 0, read = 0, unsure = 0;
            string problem = "";
            var windows = GameWindows(cfg);
            if (windows.Count == 0) notes.Add("No DDO window is open, so there was no /quest list to read.");
            foreach (var (window, who) in windows)
            {
                if (who == null) { notes.Add("Skipped a game window that Hireling didn't start, because it can't tell whose it is."); continue; }
                try
                {
                    var timers = await Task.Run(() =>
                    {
                        using var picture = QuestListReader.Capture(window);
                        return picture == null ? null : QuestListReader.Read(picture, ct);
                    }, ct);
                    if (timers != null) { seen++; read += timers.Count; unsure += timers.Count(t => !t.Sure); }
                    if (timers == null) notes.Add($"Couldn't see {who.DisplayName}'s window. It mustn't be minimized or in exclusive full screen.");
                    else if (timers.Count == 0) notes.Add($"No raid timers seen in {who.DisplayName}'s chat. Type /quest there first and leave the list showing.");
                    else found.AddRange(timers.Select(t => new FoundRaid(who, t.Raid, DateTime.UtcNow + t.Left, true, t.Sure)));
                }
                catch (Exception ex) when (ex is not OperationCanceledException) { notes.Add($"Couldn't read {who.DisplayName}'s window: {ex.Message}"); problem = $", error: {ex.Message}"; }
            }
            Diagnostics.OcrLast = $"{Diagnostics.Now}, read {seen} of {windows.Count} game windows, {read} raid timers ({unsure} to check){problem}";
        }
        if (cfg.FindRaidsOnline)
        {
            Diagnostics.AuditLast = $"{Diagnostics.Now}, didn't finish";
            int before = notes.Count;
            try
            {
                var (raids, problems) = await DdoAudit.FindAsync(cfg.Characters.ToList(), cfg.DefaultServer, ct);
                found.AddRange(raids.Select(r => new FoundRaid(r.Character, r.Raid, r.LeftUtc + RaidNames.Lockout, false, true)));
                notes.AddRange(problems);
                Diagnostics.AuditLast = $"{Diagnostics.Now}, worked, {raids.Count} raids, {problems.Count} characters it couldn't look up";
                before = notes.Count;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { notes.Add("DDO Audit took too long to answer. Try again later."); }
            catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException) { notes.Add(ex is HttpRequestException { HttpRequestError: HttpRequestError.Unknown } ? ex.Message : "Couldn't reach DDO Audit. Try again later."); }
            if (notes.Count > before) Diagnostics.AuditLast = $"{Diagnostics.Now}, failed: {notes[^1]}";
        }
        return (Merge(found, cfg.Timers, logged, DateTime.UtcNow), notes.Distinct().ToList());
    }

    /// <summary>One row per character and raid. The game's own timer beats DDO Audit's estimate.</summary>
    internal static List<FoundRaid> Merge(IEnumerable<FoundRaid> found, IReadOnlyList<GameTimer> timers, IReadOnlyList<RaidEntry> logged, DateTime nowUtc) =>
        found.Where(f => f.ReadyUtc > nowUtc)
            .GroupBy(f => (f.Character.Id, f.Raid.ToLowerInvariant()))
            .Select(g => g.OrderByDescending(f => f.FromGame).ThenByDescending(f => f.ReadyUtc).First())
            .Where(f => !timers.Any(t => t.CharacterId == f.Character.Id && RaidNames.Same(t.Name, f.Raid)
                                         && Math.Abs((t.EndsUtc - f.ReadyUtc).TotalMinutes) <= (f.FromGame ? 3 : 12 * 60)))
            // Already in the history: you logged it, and if its timer is gone you removed it (a timer bypass, say). The game's own list still counts.
            .Where(f => f.FromGame || AlreadyLogged(f, logged) == null)
            .OrderBy(f => f.Character.DisplayName, StringComparer.CurrentCultureIgnoreCase).ThenBy(f => f.ReadyUtc)
            .ToList();

    internal static RaidEntry? AlreadyLogged(FoundRaid f, IReadOnlyList<RaidEntry> logged) =>
        logged.LastOrDefault(e => RaidNames.Same(e.RaidName, f.Raid) && e.Characters.Any(c => c.Id == f.Character.Id) && Math.Abs((e.UnlockUtc - f.ReadyUtc).TotalHours) <= 12);

    static List<(IntPtr Window, CharacterEntry? Who)> GameWindows(AppConfig cfg)
    {
        var ours = cfg.LiveClients().ToDictionary(r => r.Pid, r => cfg.FindCharacter(r.CharacterId));
        var list = new List<(IntPtr, CharacterEntry?)>();
        foreach (var name in WindowTools.ClientProcessNames)
            foreach (var p in Process.GetProcessesByName(name))
                using (p)
                {
                    var h = WindowTools.FindGameWindow(p.Id);
                    if (h != IntPtr.Zero) list.Add((h, ours.GetValueOrDefault(p.Id)));
                }
        return list;
    }
}

/// <summary>Shows what was found. Only ticked rows are logged.</summary>
sealed class FoundRaidsDialog : Form
{
    readonly HintListView _list = new() { View = View.Details, FullRowSelect = true, CheckBoxes = true, HideSelection = false, MultiSelect = false, Dock = DockStyle.Fill };

    public IReadOnlyList<FoundRaid> Chosen => _list.CheckedItems.Cast<ListViewItem>().Select(i => (FoundRaid)i.Tag!).ToList();

    public FoundRaidsDialog(IReadOnlyList<FoundRaid> found, IReadOnlyList<string> notes)
    {
        Ui.SetupDialog(this, "Raids found", 760);
        var top = new Label
        {
            AutoSize = true, MaximumSize = new Size(720, 0), Padding = new Padding(10, 10, 10, 6), Dock = DockStyle.Top,
            Text = "Tick the ones to log. Nothing is saved until you press Log ticked raids.",
        };
        _list.Columns.Add("Character", 170);
        _list.Columns.Add("Raid", 230);
        _list.Columns.Add("Ready again", 160);
        _list.Columns.Add("Found by", 150);
        foreach (var f in found)
            _list.Items.Add(new ListViewItem(new[]
            {
                f.Character.DisplayName, f.Raid, f.ReadyUtc.ToLocalTime().ToString("ddd MMM d, h:mm tt"),
                !f.FromGame ? "DDO Audit" : f.Sure ? "/quest in game" : "/quest (check it)",
            }) { Tag = f, Checked = f.FromGame && f.Sure });
        var holder = new Panel { Dock = DockStyle.Top, Height = 280, Padding = new Padding(10, 0, 10, 0), Width = 740 };
        holder.Controls.Add(_list);

        var help = new List<string>();
        if (found.Any(f => !f.FromGame))
            help.Add("DDO Audit only knows when a character left a raid. It can't tell whether you finished it, when you took the reward, or whether you used a timer bypass, so those rows start unticked.");
        if (found.Any(f => f is { FromGame: true, Sure: false }))
            help.Add("\"Check it\" means some of the text was hard to read. Compare it with the game first.");
        help.AddRange(notes);
        var foot = new Label { AutoSize = true, MaximumSize = new Size(720, 0), Padding = new Padding(10, 8, 10, 4), Dock = DockStyle.Top, Tag = "muted", Font = Theme.Small, Text = string.Join("\n", help) };

        var buttons = Ui.OkCancel(this, () => true);
        if (AcceptButton is RoundButton ok)
        {
            ok.Text = "Log ticked raids";
            void Sync() => ok.Enabled = _list.CheckedItems.Count > 0;
            _list.ItemChecked += (_, _) => Sync();
            Shown += (_, _) => Sync();
        }
        Controls.Add(foot);
        Controls.Add(holder);
        Controls.Add(top);
        Controls.Add(buttons);
        Theme.StyleListView(_list);
    }
}
