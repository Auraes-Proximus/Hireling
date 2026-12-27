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
        _timers.EmptyText = "No timers yet.\nPress Start timer to count down a raid timer, a daily reward, or anything else.";
        _timers.EmptyGlyph = "\uE916";
        _timers.DoubleClick += (_, _) => { if (SelectedTimers().FirstOrDefault() is { } t) EditTimer(t); };
        _timers.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) RemoveTimers(); };
        var hint = Hint("Countdowns you start yourself; Hireling never reads the game. Finished a raid? Start its timer here, or right-click the character on the Party tab. You'll get a notification when it's done.");
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 8, 0, 4) };
        bottom.Controls.Add(Ui.Btn("Start timer...", (_, _) => StartTimer(Highlighted()?.Id), glyph: Icons.Add));
        bottom.Controls.Add(Ui.Btn("Restart", (_, _) => RestartTimers(), glyph: Icons.Refresh));
        bottom.Controls.Add(Ui.Btn("Edit...", (_, _) => { if (SelectedTimers().FirstOrDefault() is { } t) EditTimer(t); }, glyph: Icons.Edit));
        bottom.Controls.Add(Ui.Btn("Remove", (_, _) => RemoveTimers(), glyph: Icons.Delete, quiet: true));
        bottom.Controls.Add(Ui.Btn("Clear finished", (_, _) => { _cfg.Timers.RemoveAll(t => t.Done); Save(); RefreshTimers(); }, quiet: true));
        var card = new Card { Dock = DockStyle.Fill, Padding = new Padding(4, 6, 4, 6) };
        card.Controls.Add(_timers);
        page.Controls.Add(card);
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
    }

    void StartTimer(string? characterId)
    {
        if (_cfg.Characters.Count == 0) { Log("Add a character on the Party tab first."); return; }
        using var d = new TimerDialog(_cfg, characterId);
        if (d.ShowDialog(this) != DialogResult.OK) return;
        var t = new GameTimer { CharacterId = d.CharacterId, Name = d.TimerName, Minutes = d.Minutes, EndsUtc = DateTime.UtcNow.AddMinutes(d.Minutes) };
        // Starting the same timer again for a character replaces the old one.
        _cfg.Timers.RemoveAll(x => x.CharacterId == t.CharacterId && x.Name.Equals(t.Name, StringComparison.OrdinalIgnoreCase));
        _cfg.Timers.Add(t);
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
        menu.Items.Clear();
        ToolStripMenuItem Item(string text, Action a, bool enabled = true)
        {
            var i = new ToolStripMenuItem(text) { ForeColor = Theme.Text, Enabled = enabled };
            i.Click += (_, _) => a();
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
        menu.Items.Add(Item("Close all games", CloseAll));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripLabel(_light.Label) { ForeColor = Theme.Muted });
        if (_bonus.ShortText() is { Length: > 0 } bonus) menu.Items.Add(new ToolStripLabel(bonus) { ForeColor = Theme.Gold });
        var next = _cfg.Timers.Where(t => !t.Done).OrderBy(t => t.EndsUtc).FirstOrDefault();
        if (next != null) menu.Items.Add(new ToolStripLabel($"Next timer: {_cfg.FindCharacter(next.CharacterId)?.DisplayName} - {next.Name} in {GameTimer.Short(next.Left)}") { ForeColor = Theme.Muted });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item("Exit Hireling", () => { _exiting = true; Close(); }));
    }

    // ---------- Load screens ----------

    CancellationTokenSource? _preloadCts;
    readonly Dictionary<string, DateTime> _preloaded = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Reads DDO's files into memory in the background. Launching never waits for it.</summary>
    async Task PreloadAsync(string gameDir)
    {
        if (!_cfg.PreloadGameFiles || _preloadCts != null || string.IsNullOrWhiteSpace(gameDir)) return;
        // Files read recently are most likely still in memory.
        if (_preloaded.TryGetValue(gameDir, out var at) && DateTime.UtcNow - at < TimeSpan.FromHours(2)) return;
        var cts = _preloadCts = new CancellationTokenSource();
        try
        {
            var r = await Task.Run(() => Preloader.Run(gameDir, SetStatus, cts.Token));
            _preloaded[gameDir] = DateTime.UtcNow;
            if (r.TotalFiles == 0) Log($"Preload: no DDO data files found in {gameDir}.");
            else if (r.Files == 0) Log("Preload: not enough free memory right now, so nothing was loaded.");
            else Log($"Preload: {Preloader.Size(r.Bytes)} of DDO's {Preloader.Size(r.TotalBytes)} is in memory ({r.Files} of {r.TotalFiles} files, {r.Took.TotalSeconds:0} s).");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log($"Preload didn't work: {ex.Message}"); }
        finally { _preloadCts = null; cts.Dispose(); SetStatus(""); }
    }

    /// <summary>Stops preloading and lets go of the game's files, so they can be patched.</summary>
    async Task StopPreloadAsync()
    {
        _preloadCts?.Cancel();
        while (_preloadCts != null) await Task.Delay(50);
        _preloaded.Clear();
    }

    async Task CheckDiskAsync(Button button)
    {
        if (string.IsNullOrWhiteSpace(_cfg.GameDirectory)) { Log("Set your DDO game folder in Settings first."); return; }
        button.Enabled = false;
        try
        {
            await StopPreloadAsync(); // it would slow the disk down and spoil the test
            Log("Testing the disk DDO is on...");
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var r = await Task.Run(() => Preloader.Check(_cfg.GameDirectory, cts.Token));
            Log($"Disk test: {r.DiskMs:0.00} ms per read from the disk, {r.MemoryMs:0.00} ms from memory. {r.Verdict}");
        }
        catch (Exception ex) { Log($"Couldn't test the disk: {ex.Message}"); }
        finally { button.Enabled = true; }
        _ = PreloadAsync(_cfg.GameDirectory);
    }

    // ---------- Updating Hireling ----------

    bool _checkingUpdate;

    /// <summary>Looks for a newer Hireling on GitHub and offers to install it. Quiet unless asked or something was found.</summary>
    async Task CheckForUpdateAsync(bool manual)
    {
        if (_checkingUpdate) return;
        if (manual) SaveSettings();
        if (Updater.Repo(_cfg) == "")
        {
            if (manual) Log("Set where updates come from first (Settings > Tray and updates > Get updates from).");
            return;
        }
        _checkingUpdate = true;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var r = await Updater.CheckAsync(_cfg, cts.Token);
            if (r == null) { if (manual) Log($"Hireling {Version} is the newest version."); return; }
            Log($"Hireling {r.Version} is available (you have {Version}).");
            var notes = r.Notes.Length > 600 ? r.Notes[..600] + "..." : r.Notes;
            if (MessageBox.Show(this, $"Hireling {r.Version} is available. You have {Version}.\n\n{notes}\n\nUpdate now? Hireling will restart. Your settings are kept.",
                    "Update Hireling", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes) return;
            if (_cts != null) { Log("Wait until launching or patching has finished, then check for updates again."); return; }
            await Updater.InstallAsync(r, new Progress<string>(SetStatus), CancellationToken.None);
            _exiting = true;
            Close();
        }
        catch (Exception ex)
        {
            if (manual) Log($"Couldn't check for updates: {ex.Message}");
        }
        finally { _checkingUpdate = false; SetStatus(""); }
    }
}
