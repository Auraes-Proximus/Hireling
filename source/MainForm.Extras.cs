using System.Diagnostics;

namespace DDOLauncher;

/// <summary>Timers, the tray icon and updating Hireling itself.</summary>
sealed partial class MainForm
{
    // ---------- Timers ----------

    Panel BuildTimersPage()
    {
        var page = _pageTimers;
        _timers.Columns.Add("Character", 180);
        _timers.Columns.Add("Timer", 180);
        _timers.Columns.Add("Time left", 120);
        _timers.Columns.Add("Ends", 200);
        _timers.EmptyText = "No timers yet.\nPress Log raid after a raid to start everyone's timer, or Start timer for a single character.";
        _timers.EmptyGlyph = "\uE916";
        _timers.DoubleClick += (_, _) => { if (SelectedTimers().FirstOrDefault() is { } t) EditTimer(t); };
        _timers.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) RemoveTimers(); };
        var hint = Hint("Countdowns for raids and anything else. Finished a raid? Press Log raid: it starts the timer for your whole party and adds the run to your raid history. You'll get a notification when a timer is done.");
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 8, 0, 4) };
        SetUpRaidLists();
        var logRaid = Ui.Btn("Log raid...", (_, _) => AskLogRaid(), primary: true, glyph: Icons.Party);
        var timerButtons = new Control[]
        {
            Ui.Btn("Start timer...", (_, _) => StartTimer(Highlighted()?.Id), glyph: Icons.Add),
            Ui.Btn("Restart", (_, _) => RestartTimers(), glyph: Icons.Refresh),
            Ui.Btn("Edit...", (_, _) => { if (SelectedTimers().FirstOrDefault() is { } t) EditTimer(t); }, glyph: Icons.Edit),
            Ui.Btn("Remove", (_, _) => RemoveTimers(), glyph: Icons.Delete, quiet: true),
            Ui.Btn("Clear finished", (_, _) => { _cfg.Timers.RemoveAll(t => t.Done); Save(); RefreshTimers(); }, quiet: true),
        };
        var copy = Ui.Btn("Copy for Discord", (_, _) => CopyForDiscord(), glyph: Icons.Copy);
        var forget = Ui.Btn("Remove from history", (_, _) => RemoveRaids(), glyph: Icons.Delete, quiet: true);
        bottom.Controls.Add(logRaid);
        bottom.Controls.Add(BuildFindRaidsButton());
        bottom.Controls.AddRange(timerButtons);
        bottom.Controls.AddRange(new Control[] { copy, forget });
        var card = new Card { Dock = DockStyle.Fill, Padding = new Padding(4, 6, 4, 6) };
        card.Controls.AddRange(new Control[] { _timers, _unlocks, _history });
        page.Controls.Add(card);
        page.Controls.Add(BuildTimerViews(("Timers", _timers, timerButtons), ("Next unlocks", _unlocks, new Control[] { copy }), ("Raid history", _history, new Control[] { forget })));
        ShowTimerView(_timerViews[0].Tab);
        page.Controls.Add(hint);
        page.Controls.Add(bottom);
        Theme.StyleListView(_timers);
        RefreshTimers();
        return page;
    }

    List<GameTimer> SelectedTimers() => _timers.SelectedItems.Cast<ListViewItem>().Select(i => (GameTimer)i.Tag!).ToList();

    string TimerText(string characterId)
    {
        var t = _cfg.Timers.Where(x => x.CharacterId == characterId && !x.Done).OrderBy(x => x.EndsUtc).FirstOrDefault();
        return t == null ? "" : $"{t.Name}: {GameTimer.Short(t.Left)}";
    }

    void RefreshTimers()
    {
        var sel = SelectedTimers().Select(t => t.Id).ToHashSet();
        _timers.BeginUpdate();
        _timers.Items.Clear();
        foreach (var t in _cfg.Timers.OrderBy(t => t.EndsUtc))
        {
            var who = _cfg.FindCharacter(t.CharacterId)?.DisplayName ?? "(removed)";
            var left = t.Done ? "● Ready" : GameTimer.Short(t.Left);
            var ends = t.EndsUtc.ToLocalTime().ToString("ddd MMM d, h:mm tt");
            _timers.Items.Add(new ListViewItem(new[] { who, t.Name, left, ends }) { Tag = t, Selected = sel.Contains(t.Id) });
        }
        _timers.EndUpdate();
        RefreshUnlocks(); RefreshHistory();
    }

    /// <summary>Starts a countdown. Starting the same timer again for a character replaces the old one.</summary>
    GameTimer PutTimer(string characterId, string name, int minutes, DateTime fromUtc)
    {
        var t = new GameTimer { CharacterId = characterId, Name = name, Minutes = minutes, EndsUtc = fromUtc.AddMinutes(minutes) };
        _cfg.Timers.RemoveAll(x => x.CharacterId == t.CharacterId && x.Name.Equals(t.Name, StringComparison.OrdinalIgnoreCase));
        _cfg.Timers.Add(t);
        return t;
    }

    void StartTimer(string? characterId)
    {
        if (_cfg.Characters.Count == 0) { Log("Add a character on the Party tab first."); return; }
        using var d = new TimerDialog(_cfg, characterId);
        if (d.ShowDialog(this) != DialogResult.OK) return;
        var t = PutTimer(d.CharacterId, d.TimerName, d.Minutes, DateTime.UtcNow);
        RememberPreset(d.TimerName, d.Minutes);
        Save(); RefreshTimers(); RefreshInGame();
        Log($"Timer started: {_cfg.FindCharacter(t.CharacterId)?.DisplayName} - {t.Name}, ready {t.EndsUtc.ToLocalTime():ddd h:mm tt}.");
    }

    void EditTimer(GameTimer t)
    {
        var left = Math.Max(1, (int)Math.Ceiling(t.Left.TotalMinutes));
        using var d = new TimerDialog(_cfg, t.CharacterId, t.Name, left);
        if (d.ShowDialog(this) != DialogResult.OK) return;
        t.CharacterId = d.CharacterId; t.Name = d.TimerName; t.EndsUtc = DateTime.UtcNow.AddMinutes(d.Minutes); t.Notified = false;
        if (t.Minutes < d.Minutes) t.Minutes = d.Minutes;
        Save(); RefreshTimers(); RefreshInGame();
    }

    void RestartTimers()
    {
        var sel = SelectedTimers();
        if (sel.Count == 0) { Log("Pick a timer to restart."); return; }
        foreach (var t in sel)
        {
            var len = t.Minutes > 0 ? t.Minutes : _cfg.TimerPresets.GetValueOrDefault(t.Name, 0);
            if (len <= 0) continue;
            t.EndsUtc = DateTime.UtcNow.AddMinutes(len); t.Notified = false;
        }
        Save(); RefreshTimers(); RefreshInGame();
    }

    void RemoveTimers()
    {
        var sel = SelectedTimers();
        if (sel.Count == 0) return;
        foreach (var t in sel) _cfg.Timers.Remove(t);
        Save(); RefreshTimers(); RefreshInGame();
    }

    void RememberPreset(string name, int minutes)
    {
        var key = _cfg.TimerPresets.Keys.FirstOrDefault(k => k.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? name;
        _cfg.TimerPresets[key] = minutes;
    }

    /// <summary>Every 15 seconds: update the lists and say when a timer finishes.</summary>
    void TickTimers()
    {
        bool changed = false;
        foreach (var t in _cfg.Timers.Where(t => t.Done && !t.Notified))
        {
            t.Notified = true; changed = true;
            var who = _cfg.FindCharacter(t.CharacterId)?.DisplayName ?? "A character";
            Log($"Timer done: {who} - {t.Name} is ready.");
            try { _tray.ShowBalloonTip(10000, "Timer done", $"{who}: {t.Name} is ready.", ToolTipIcon.Info); } catch { }
        }
        if (changed) Save();
        if (_pageTimers.Visible || changed) RefreshTimers();
        RefreshInGame();
    }

    // ---------- Tray ----------

    void BuildTray()
    {
        _tray = new NotifyIcon { Icon = Icon ?? SystemIcons.Application, Text = "Hireling", Visible = true };
        var menu = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()), BackColor = Theme.Surface, ForeColor = Theme.Text, Font = Theme.Body };
        menu.Opening += (_, _) => FillTrayMenu(menu);
        _tray.ContextMenuStrip = menu;
        _tray.DoubleClick += (_, _) => RestoreFromTray();
        _tray.BalloonTipClicked += (_, _) => RestoreFromTray();
    }

    void RestoreFromTray()
    {
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }

    void FillTrayMenu(ContextMenuStrip menu)
    {
        foreach (var old in menu.Items.Cast<ToolStripItem>().ToList()) old.Dispose();   // also takes it off the menu
        menu.Items.Clear();
        menu.BackColor = Theme.Surface; menu.ForeColor = Theme.Text;
        ToolStripMenuItem Item(string text, Action a, bool enabled = true)
        {
            var i = new ToolStripMenuItem(text) { ForeColor = Theme.Text, Enabled = enabled };
            i.Click += (_, _) => OnUi(a);   // after the click is over, so reopening the menu can't dispose an item mid-click
            return i;
        }
        menu.Items.Add(Item("Open Hireling", RestoreFromTray));
        menu.Items.Add(new ToolStripSeparator());
        var busy = _cts != null;
        var ticked = TickedList();
        menu.Items.Add(Item(ticked.Count == 0 ? "Launch ticked characters" : $"Launch ticked characters ({ticked.Count})",
            async () => await LaunchManyAsync(TickedList()), !busy && ticked.Count > 0));
        var parties = new ToolStripMenuItem("Launch saved party") { ForeColor = Theme.Text, Enabled = !busy && _cfg.Groups.Count > 0 };
        foreach (var g in _cfg.Groups)
        {
            var group = g;
            parties.DropDownItems.Add(Item(group.Name, async () =>
                await LaunchManyAsync(group.CharacterIds.Select(_cfg.FindCharacter).OfType<CharacterEntry>().ToList())));
        }
        if (parties.DropDown is ToolStripDropDownMenu dd) { dd.BackColor = Theme.Surface; dd.Renderer = menu.Renderer; }
        menu.Items.Add(parties);
        var setups = new ToolStripMenuItem("Window setup") { ForeColor = Theme.Text };
        foreach (var p in _cfg.Profiles)
        {
            var name = p.Name;
            var i = Item(name, () => SwitchSetup(name));
            i.Checked = name == _cfg.ActiveProfile;
            setups.DropDownItems.Add(i);
        }
        setups.DropDownItems.Add(new ToolStripSeparator());
        setups.DropDownItems.Add(Item("Move open games to their spots", async () => await ApplySpotsAsync(), _cfg.LiveClients().Count > 0));
        if (setups.DropDown is ToolStripDropDownMenu sd) { sd.BackColor = Theme.Surface; sd.Renderer = menu.Renderer; }
        menu.Items.Add(setups);
        menu.Items.Add(Item("Log raid...", () => { RestoreFromTray(); AskLogRaid(); }, _cfg.Characters.Count > 0));
        menu.Items.Add(Item("Close all games", CloseAll));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripLabel(_light.Label) { ForeColor = Theme.Muted });
        if (_bonus.ShortText() is { Length: > 0 } bonus) menu.Items.Add(new ToolStripLabel(bonus) { ForeColor = Theme.Gold });
        var next = _cfg.Timers.Where(t => !t.Done).OrderBy(t => t.EndsUtc).FirstOrDefault();
        if (next != null) menu.Items.Add(new ToolStripLabel($"Next timer: {_cfg.FindCharacter(next.CharacterId)?.DisplayName} - {next.Name} in {GameTimer.Short(next.Left)}") { ForeColor = Theme.Muted });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item(_newer == null ? "Update Hireling" : $"Update Hireling to {_newer.Version}", async () => { RestoreFromTray(); await CheckForUpdateAsync(UpdateCheck.Asked); }));
        menu.Items.Add(Item("Exit Hireling", () => { _exiting = true; Close(); }));
    }

    // ---------- Updating Hireling ----------

    /// <summary>Asked = the player pressed something, so always answer. Offer = ask only if there's a new one. Quiet = just light up the button.</summary>
    enum UpdateCheck { Asked, Offer, Quiet }

    bool _checkingUpdate;
    Updater.Release? _newer;

    /// <summary>The Update Hireling button at the top right of the window.</summary>
    void BuildUpdateButton(Control banner)
    {
        var holder = new Panel { Dock = DockStyle.Right, BackColor = Theme.Back };
        holder.Controls.Add(_updateHireling);
        banner.Controls.Add(holder);   // right-most, with the bonus pill to its left
        void Fit()
        {
            // Icon only when the window is too narrow for the title, the bonus pill and this.
            var text = _newer != null ? $"Update to {_newer.Version}" : banner.Width < 960 ? "" : "Update Hireling";
            if (_updateHireling.Text != text) _updateHireling.Text = text;
            var size = _updateHireling.GetPreferredSize(Size.Empty);
            holder.Width = size.Width + 14;
            _updateHireling.Location = new Point(0, (holder.Height - size.Height) / 2);
        }
        _fitUpdateButton = Fit;
        banner.Resize += (_, _) => Fit();
        holder.Resize += (_, _) => Fit();
        _tips.SetToolTip(_updateHireling, "Get the newest version of Hireling. Your settings are kept.");
        _updateHireling.Click += async (_, _) => await CheckForUpdateAsync(UpdateCheck.Asked);
        _updateTimer.Tick += async (_, _) => { if (_cfg.CheckForUpdates) await CheckForUpdateAsync(UpdateCheck.Quiet); };
        _updateTimer.Start();
    }
    Action _fitUpdateButton = () => { };

    void SetNewer(Updater.Release? r)
    {
        _newer = r;
        _updateHireling.Primary = r != null; _updateHireling.Quiet = r == null;
        _fitUpdateButton();
        _updateHireling.Invalidate();
    }

    /// <summary>Looks for a newer Hireling on GitHub and offers to install it. Quiet unless asked or something was found.</summary>
    async Task CheckForUpdateAsync(UpdateCheck how)
    {
        if (_checkingUpdate) return;
        bool manual = how == UpdateCheck.Asked;
        if (manual) { SaveSettings(); SetStatus("Checking for a new Hireling..."); }
        _checkingUpdate = true;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var r = await Updater.CheckAsync(_cfg, cts.Token);
            SetStatus("");
            var known = _newer?.Version;
            SetNewer(r);
            if (r == null)
            {
                if (!manual) return;
                Log($"Hireling {Version} is the newest version.");
                MessageBox.Show(this, $"You have the newest Hireling ({Version}).", "Update Hireling", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (known != r.Version) Log($"Hireling {r.Version} is available (you have {Version}). Press the Update button at the top right to get it.");
            if (how == UpdateCheck.Quiet) return;
            var notes = r.Notes.Length > 600 ? r.Notes[..600] + "..." : r.Notes;
            if (MessageBox.Show(this, $"Hireling {r.Version} is available. You have {Version}.\n\n{notes}\n\nUpdate now? Hireling will restart. Your settings are kept.",
                    "Update Hireling", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes) return;
            if (_cts != null) { MessageBox.Show(this, "Hireling is busy launching or updating the game. Try again when it's done.", "Update Hireling", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            manual = true;   // they said yes, so tell them if it goes wrong
            await Updater.InstallAsync(r, new Progress<string>(SetStatus), CancellationToken.None);
            _exiting = true;
            Close();
        }
        catch (Exception ex)
        {
            if (!manual) return;
            SetStatus("");
            Log($"Couldn't update Hireling: {ex.Message}");
            var why = ex is UnauthorizedAccessException ? "Windows won't let Hireling change its own folder. Move Hireling.exe somewhere like your Documents or Desktop and try again." : ex.Message;
            if (MessageBox.Show(this, $"Couldn't update Hireling.\n\n{why}\n\nOpen the download page instead?", "Update Hireling", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                Process.Start(new ProcessStartInfo($"https://github.com/{Updater.Repo(_cfg)}/releases/latest") { UseShellExecute = true });
        }
        finally { _checkingUpdate = false; SetStatus(""); }
    }
}
