namespace DDOLauncher;

/// <summary>The frame around the tabs: the sidebar, the Party tab's columns, menus and details panel, and the folding log.</summary>
sealed partial class MainForm
{
    readonly Panel _side = new() { Dock = DockStyle.Left, BackColor = Theme.LogBack };
    readonly Panel _sideFoot = new() { Dock = DockStyle.Bottom };
    readonly BrandMark _brand = new();
    readonly RoundButton _setupButton = new() { Glyph = Icons.Screen, Quiet = true, DropArrow = true };
    readonly RoundButton _addCharacter = new() { Glyph = Icons.Add, AccessibleName = "Add character" };
    readonly RoundButton _updateGame = new() { Text = "Update game", Glyph = Icons.Download, Quiet = true };
    DetailsPanel _details = null!;
    Panel _detailsWrap = null!;
    RoundButton _detailsToggle = null!;
    ContextMenuStrip? _moreMenu;
    int _columnsFor = -1;

    /// <summary>Sizes below are for 100% scaling; fonts already follow the screen, so this follows them.</summary>
    static int Px(int at100) => at100 * Theme.Body.Height / 17;

    // ---------- Sidebar ----------

    Control BuildSidebar()
    {
        _side.Padding = new Padding(Px(8), 8, Px(8), 8);
        var nav = new Panel { Dock = DockStyle.Fill };
        void Add(string text, string glyph, Panel page)
        {
            var b = new RoundButton { Text = text, Glyph = glyph, IsSide = true, AutoSize = false, Dock = DockStyle.Top, Height = Px(40), Font = Theme.BodyBold, AccessibleName = text, Tag = text, TabIndex = _nav.Count };
            b.Click += (_, _) => ShowPage(page);
            _nav.Add((b, page));
        }
        Add("Party", Icons.Party, _pageParty);
        Add("Accounts", Icons.Account, _pageAccounts);
        Add("UI Layouts", Icons.Screen, _pageLayouts);
        Add("Timers", "\uE916", _pageTimers);
        Add("Settings", Icons.Settings, _pageSettings);
        Add("Help", Icons.Help, _pageHelp);
        foreach (var (b, _) in Enumerable.Reverse(_nav)) nav.Controls.Add(b);   // docked controls stack in reverse

        _updateHireling.IsSide = true; _updateHireling.AutoSize = false; _updateHireling.Dock = DockStyle.Top; _updateHireling.Height = Px(38);
        _updateHireling.Click += async (_, _) => await CheckForUpdateAsync(UpdateCheck.Asked);
        _updateTimer.Tick += async (_, _) => { if (_cfg.CheckForUpdates) await CheckForUpdateAsync(UpdateCheck.Quiet); };
        _updateTimer.Start();
        foreach (var c in new Control[] { _lamLight, _light, _bonus, _updateHireling }) _sideFoot.Controls.Add(c);
        _sideFoot.Padding = new Padding(0, 8, 0, 0);
        _sideFoot.Paint += (_, e) => { using var p = new Pen(Theme.Border); e.Graphics.DrawLine(p, 4, 0, _sideFoot.Width - 5, 0); };
        _bonus.NewsChanged += FitSidebar;

        _side.Controls.Add(nav);
        _side.Controls.Add(_sideFoot);
        _side.Controls.Add(_brand);
        return _side;
    }

    /// <summary>In a narrow window the sidebar shows only icons; the names are in the tooltips.</summary>
    void FitSidebar()
    {
        bool compact = ClientSize.Width < Px(900);
        _side.Width = Px(compact ? 60 : 196);
        _brand.Compact = _bonus.Compact = _light.Compact = _lamLight.Compact = compact;
        foreach (var (b, _) in _nav) { b.Text = compact ? "" : (string)b.Tag!; _tips.SetToolTip(b, compact ? (string)b.Tag! : ""); }
        var update = _newer != null ? $"Update to {_newer.Version}" : "Update Hireling";
        _updateHireling.Text = compact ? "" : update;
        _updateHireling.AccessibleName = update;
        _tips.SetToolTip(_updateHireling, (compact ? update + ". " : "") + "Get the newest version of Hireling. Your settings are kept.");
        _sideFoot.Height = 10 + _updateHireling.Height + _light.Height + (_bonus.HasNews ? _bonus.Height : 0) + (_cfg.ShowLamannia ? _lamLight.Height : 0);
    }

    void ShowLamanniaLight() { _lamLight.Visible = _cfg.ShowLamannia; FitSidebar(); }

    void SetNewer(Updater.Release? r)
    {
        _newer = r;
        _updateHireling.Active = r != null;   // lit up
        FitSidebar();
        _updateHireling.Invalidate();
    }

    void ShowPage(Panel page)
    {
        foreach (var (b, p) in _nav)
        {
            p.Visible = p == page;
            b.Active = p == page;
            b.Invalidate();
        }
    }

    // ---------- Party tab ----------

    /// <summary>The picker for saved parties and the search box, on one line with the title.</summary>
    Control BuildPartyHeader()
    {
        var bar = new Panel { Dock = DockStyle.Top, Height = Px(50) };
        var left = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
        left.Controls.Add(new Label { Text = "Party", AutoSize = true, Font = Theme.PageTitle, Margin = new Padding(0, 3, Px(14), 0) });
        _groups.AccessibleName = "Saved party";
        _tips.SetToolTip(_groups, "Pick a saved party to tick its characters");
        left.Controls.Add(_groups);
        left.Controls.Add(Ui.IconBtn(Icons.Save, "Save the ticked characters as a party", (_, _) => SaveGroup()));
        left.Controls.Add(Ui.IconBtn(Icons.Delete, "Delete this saved party", (_, _) => DeleteGroup()));

        var search = Card.Field(_filter, 310);
        _filterClear.Font = Icons.Font(7.5f);
        _filterClear.Click += (_, _) => { _filter.Text = ""; _filter.Focus(); };
        _tips.SetToolTip(_filterClear, "Show everyone (Esc)");
        search.Controls.Add(_filterCount);
        search.Controls.Add(_filterClear);
        _filter.TextChanged += (_, _) => RefreshCharacters();
        bar.Controls.Add(search);
        bar.Controls.Add(left);
        void Fit()
        {
            int w = Math.Clamp(bar.Width - left.Width - Px(16), 60, Px(330));
            search.SetBounds(bar.Width - w - 1, 3, w, search.Height);
        }
        bar.Resize += (_, _) => Fit();
        left.SizeChanged += (_, _) => Fit();
        return bar;
    }

    Control BuildPartyActions()
    {
        var bar = new Panel { Dock = DockStyle.Bottom, Height = Px(62) };
        var right = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Padding = new Padding(0, Px(14), 0, 0) };
        _launchParty.Location = new Point(0, Px(12));
        _addCharacter.Click += (_, _) => EditCharacter(null);
        _updateGame.Click += async (_, _) => await UpdateGameAsync();
        _tips.SetToolTip(_updateGame, "Download DDO's newest patch without the official launcher");
        _setupButton.Click += (_, _) => ShowSetupMenu(_setupButton);
        _detailsToggle = Ui.IconBtn(Icons.Info, "Show or hide the character details", (_, _) => { _cfg.ShowDetails = !_cfg.ShowDetails; Save(); FitParty(); });
        var more = Ui.IconBtn("\uE712", "More: edit, move, window spots, close games", (_, _) => { });
        more.Click += (_, _) => ShowMoreMenu(more);
        right.Controls.AddRange(new Control[] { _addCharacter, _updateGame, _setupButton, _detailsToggle, more });
        bar.Controls.Add(_launchParty);
        bar.Controls.Add(right);
        return bar;
    }

    Control BuildDetails()
    {
        RoundButton more = null!;
        more = Ui.IconBtn("\uE712", "More for this character", (_, _) => _chars.ContextMenuStrip!.Show(more, new Point(0, more.Height)));
        _details = new DetailsPanel(
            Ui.Btn("Play", async (_, _) => { if (Highlighted() is { } c) await LaunchManyAsync(new[] { c }); }, glyph: Icons.Play),
            Ui.Btn("Edit", (_, _) => { if (Highlighted() is { } c) EditCharacter(c); }, glyph: Icons.Edit),
            more) { Dock = DockStyle.Fill };
        _detailsWrap = new Panel { Dock = DockStyle.Right, Width = Px(300), Padding = new Padding(10, 0, 0, 0) };
        _detailsWrap.Controls.Add(_details);
        return _detailsWrap;
    }

    /// <summary>Fits the Party tab to its size: the details panel goes first when there's no room, then button labels.</summary>
    void FitParty()
    {
        int w = _pageParty.ClientSize.Width - _pageParty.Padding.Horizontal;
        if (w <= 0) return;
        bool room = w >= Px(730);
        _detailsWrap.Visible = _cfg.ShowDetails && room;
        _detailsToggle.Enabled = room;
        _detailsToggle.Active = _cfg.ShowDetails && room;
        _detailsToggle.Invalidate();
        _addCharacter.Text = w >= Px(600) ? "Add character" : "";
        _updateGame.Visible = w >= Px(860);   // it's in the ... menu too
        var name = _cfg.ActiveProfile.Length > 18 ? _cfg.ActiveProfile[..17] + "…" : _cfg.ActiveProfile;
        _setupButton.Text = w >= Px(700) ? "Window setup: " + name.Replace("&", "&&") : name.Replace("&", "&&");
        _columnsFor = -1;
        LayOutColumns();
    }

    /// <summary>Shares the list's width between the columns that matter most at this size. The rest are in the details panel and tooltips.</summary>
    void LayOutColumns()
    {
        int w = _chars.ClientSize.Width;
        if (w < 50 || w == _columnsFor || _chars.Columns.Count < 6) return;
        _columnsFor = w;
        // Character, Account, Server, Status, Tags and notes, Window
        int[] want = { 150, 125, 125, 190, 210, 190 };
        bool details = _detailsWrap.Visible;
        if (details || w < Px(980)) want[5] = 0;
        if (details && w < Px(820) || w < Px(700)) want[4] = 0;
        if (w < Px(470)) want[1] = 0;
        int sum = want.Sum(), last = Array.FindLastIndex(want, x => x > 0), left = w;
        _chars.BeginUpdate();
        for (int i = 0; i < want.Length; i++)
        {
            int cw = want[i] == 0 ? 0 : i == last ? left : w * want[i] / sum;
            left -= cw;
            if (_chars.Columns[i].Width != cw) _chars.Columns[i].Width = cw;
        }
        _chars.EndUpdate();
    }

    /// <summary>Cells the list draws itself: tags as pills, and how many more timers someone has.</summary>
    bool PaintPartyCell(Graphics g, ListViewItem item, int column, Rectangle r, Color text)
    {
        var c = (CharacterEntry)item.Tag!;
        if (column == 4 && c.Tags.Count > 0)
        {
            Badges.DrawTags(g, c.Tags, RosterSearch.NoteLine(c, _filter.Text.Trim()), r, text);
            return true;
        }
        if (column != 3 || item.SubItems[3].Tag is not int more || more < 1) return false;
        var count = $"+{more}";
        int w = Math.Min(Badges.PillWidth(count), r.Width), h = Theme.Small.Height + 7;
        var line = new Rectangle(r.X, r.Y, Math.Max(0, r.Width - w - 6), r.Height);
        const TextFormatFlags Flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        int tw = Math.Min(line.Width, TextRenderer.MeasureText(item.SubItems[3].Text, Theme.Body).Width);
        TextRenderer.DrawText(g, item.SubItems[3].Text, Theme.Body, new Rectangle(line.X, line.Y, tw, line.Height), text, Flags);
        Badges.Tag(g, count, new Rectangle(line.X + tw + 4, r.Y + (r.Height - h) / 2, w, h));
        return true;
    }

    void RefreshDetails()
    {
        if (_details == null) return;
        if (Highlighted() is not { } c) { _details.Display(null, ""); return; }
        var live = _cfg.LiveClients();
        bool playing = live.Any(r => r.CharacterId == c.Id);
        // Every raid this character has a timer for, soonest first; finished ones stay until you clear them on the Timers tab.
        var timers = _cfg.Timers.Where(t => t.CharacterId == c.Id).OrderBy(t => t.EndsUtc)
            .Select(t => (t.Name, t.Done ? "Ready" : GameTimer.Short(t.Left), t.Done)).ToList();
        var mode = WindowMode(c);
        var spot = Placement.Describe(c);
        if (spot != "") spot = char.ToUpper(spot[0]) + spot[1..];
        _details.Display(new CharacterDetails(c.DisplayName, GameLauncher.StripTag(ServerOf(c)), _cfg.FindAccount(c.AccountId)?.Username ?? "(missing)",
            _cfg.Accounts.FindIndex(a => a.Id == c.AccountId), c.Tags, playing, !playing && live.Any(r => r.AccountId == c.AccountId), timers,
            string.Join("\n", new[] { spot, mode }.Where(s => s != "")), c.Notes.Trim()), c.Id);
    }

    static string WindowMode(CharacterEntry c) => c.DisplayMode switch
    {
        DisplayMode.Windowed => c.WindowSize != "" ? $"Windowed {c.WindowSize}" : "Windowed",
        DisplayMode.FullScreenWindowed => "Fullscreen windowed",
        DisplayMode.FullScreen => "Fullscreen",
        _ => "",
    };

    static ContextMenuStrip NewMenu() => new() { Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()), BackColor = Theme.Surface, ForeColor = Theme.Text, Font = Theme.Body };

    /// <summary>A menu line. What it does runs after the menu has closed, so it can open windows safely.</summary>
    ToolStripMenuItem MenuLine(string text, Action a, bool enabled = true)
    {
        var i = new ToolStripMenuItem(text.Replace("&", "&&")) { ForeColor = Theme.Text, Enabled = enabled };
        i.Click += (_, _) => OnUi(a);
        return i;
    }

    void ShowMoreMenu(Control at)
    {
        _moreMenu?.Dispose();   // the last one; never while it's still closing
        var menu = _moreMenu = NewMenu();
        var c = Highlighted();
        var who = c == null ? "character" : c.DisplayName;
        menu.Items.Add(MenuLine($"Edit {who}...", () => { if (Highlighted() is { } x) EditCharacter(x); }, c != null));
        menu.Items.Add(MenuLine("Move up", () => MoveCharacter(-1), c != null));
        menu.Items.Add(MenuLine("Move down", () => MoveCharacter(1), c != null));
        menu.Items.Add(MenuLine($"Remove {who}...", RemoveCharacter, c != null));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuLine("Remember window spots", RememberSpots));
        menu.Items.Add(MenuLine("Update game", async () => await UpdateGameAsync(), _cts == null));
        menu.Items.Add(MenuLine("Close all games...", CloseAll));
        menu.Show(at, new Point(at.Width, 0), ToolStripDropDownDirection.AboveLeft);
    }

    // ---------- Adventure log ----------

    /// <summary>Something went wrong: say so, and open the log so the whole story is in view.</summary>
    void Problem(string msg)
    {
        Log(msg, problem: true);
        OpenLog();
    }

    /// <summary>Opens the log for now, without changing how you left it.</summary>
    void OpenLog() { if (InvokeRequired) OnUi(OpenLog); else SetLogOpen(true, save: false); }

    /// <summary>Opens the Adventure log, or folds it into the bar at the bottom.</summary>
    void SetLogOpen(bool open, bool save)
    {
        if (open == _split.Panel2Collapsed)
        {
            try
            {
                if (!open && !_logSqueezed) _logOpenHeight = Math.Max(120, _split.Height - _split.SplitterDistance - _split.SplitterWidth);
                _split.Panel2Collapsed = !open;
                if (open)
                {
                    _logSqueezed = false;
                    _split.SplitterDistance = Math.Max(_split.Panel1MinSize, _split.Height - _split.SplitterWidth - _logOpenHeight);
                    _log.SelectionStart = _log.TextLength; _log.ScrollToCaret();
                }
            }
            catch (InvalidOperationException) { }   // no room to move the divider
        }
        _status.LogOpen = open;
        SqueezeLog();
        if (save) { _cfg.LogOpen = open; Save(); }
    }

    /// <summary>In a short window the log gives up some of its height, so the Party list keeps a few rows. It gets it back when there's room.</summary>
    void SqueezeLog()
    {
        if (_split.Panel2Collapsed || WindowState == FormWindowState.Minimized) return;
        int now = _split.Height - _split.SplitterDistance - _split.SplitterWidth, room = Math.Max(100, _split.Height - _split.SplitterWidth - Px(300));
        if (!_logSqueezed && now <= room) return;
        if (!_logSqueezed) _logOpenHeight = now;
        _logSqueezed = room < _logOpenHeight;
        try { _split.SplitterDistance = Math.Max(_split.Panel1MinSize, _split.Height - _split.SplitterWidth - Math.Min(room, _logOpenHeight)); }
        catch (InvalidOperationException) { }
    }
}
