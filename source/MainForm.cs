using System.Diagnostics;

namespace DDOLauncher;

sealed partial class MainForm : Form
{
    readonly AppConfig _cfg;
    readonly GameLauncher _launcher;
    readonly GamePatcher _patcher;
    readonly StartupOptions _startup;
    List<string> _servers = new();
    CancellationTokenSource? _cts;

    // Pages
    readonly Panel _pageParty = new() { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 12, 4) };
    readonly Panel _pageAccounts = new() { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 12, 4), Visible = false };
    readonly Panel _pageHelp = new() { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 12, 4), Visible = false, AutoScroll = true };
    LayoutsPage _pageLayouts = null!;
    readonly Panel _pageSettings = new() { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 12, 4), Visible = false, AutoScroll = true };
    readonly List<(RoundButton Button, Panel Page)> _nav = new();

    // Party page
    readonly PartyListView _chars = new() { View = View.Details, CheckBoxes = true, FullRowSelect = true, Dock = DockStyle.Fill, HideSelection = false, MultiSelect = false };
    readonly ComboBox _groups = new DarkComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220, Margin = new Padding(3, 3, 6, 3) };
    readonly RoundButton _launchParty = new() { Primary = true, Glyph = Icons.Play, Font = Theme.Big, Margin = new Padding(3, 3, 12, 3), MinimumSize = new Size(200, 40) };
    readonly List<Button> _launchButtons = new();
    readonly List<Button> _rowButtons = new();
    readonly System.Windows.Forms.Timer _statusTimer = new() { Interval = 3000 };
    readonly System.Windows.Forms.Timer _serverTimer = new() { Interval = 60_000 };
    readonly ServerLight _light = new();
    readonly ServerLight _lamLight = new() { Prefix = "Lamannia" };
    readonly BonusPill _bonus = new() { Dock = DockStyle.Right };
    readonly RoundButton _updateHireling = new() { Text = "Update Hireling", Glyph = Icons.Download, Quiet = true, AutoSize = true, Margin = Padding.Empty, AccessibleName = "Update Hireling" };
    readonly System.Windows.Forms.Timer _updateTimer = new() { Interval = 6 * 60 * 60_000 };
    readonly ToolTip _tips = new() { InitialDelay = 300 };
    ContextMenuStrip? _serverMenu;
    readonly System.Windows.Forms.Timer _bonusFetchTimer = new() { Interval = 30 * 60_000 };
    readonly System.Windows.Forms.Timer _bonusTickTimer = new() { Interval = 60_000 };
    readonly HashSet<string> _bonusSeen = new();
    bool _bonusErrorLogged;
    bool _syncingTicks, _refreshingList;
    /// <summary>Ticked characters by id; kept here so a filter can hide rows without losing ticks.</summary>
    readonly HashSet<string> _ticked = new();
    readonly TextBox _filter = new() { PlaceholderText = "Search name, account, server, tag, note", AccessibleName = "Search characters" };
    readonly Label _filterCount = new() { AutoSize = true, Dock = DockStyle.Right, Tag = "muted", Visible = false, Padding = new Padding(4, 0, 0, 0) };
    readonly Label _filterClear = new() { Text = Icons.Close, AutoSize = true, Dock = DockStyle.Right, Tag = "muted", Visible = false, Cursor = Cursors.Hand, Padding = new Padding(4, 3, 0, 0), AccessibleName = "Clear search" };
    // Timers page
    readonly Panel _pageTimers = new() { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 12, 4), Visible = false };
    readonly HintListView _timers = new() { View = View.Details, FullRowSelect = true, Dock = DockStyle.Fill, HideSelection = false, MultiSelect = true };
    readonly System.Windows.Forms.Timer _timerTick = new() { Interval = 15_000 };
    // Tray and updates
    NotifyIcon _tray = null!;
    bool _exiting, _trayTipShown;
    readonly DarkCheckBox _trayBox = new() { Text = "Minimize to the system tray (by the clock)" };
    readonly DarkCheckBox _closeTrayBox = new() { Text = "Closing the window keeps Hireling running in the tray" };
    readonly DarkCheckBox _updatesBox = new() { Text = "Check for a new Hireling when it starts" };
    readonly TextBox _updateRepo = new() { PlaceholderText = "GitHub owner/name, e.g. YourName/Hireling" };
    // Accounts page
    readonly HintListView _accounts = new() { View = View.Details, FullRowSelect = true, Dock = DockStyle.Fill, HideSelection = false, MultiSelect = false };
    // Settings page
    readonly TextBox _gameDir = new() { Dock = DockStyle.Fill };
    readonly ComboBox _defaultServer = new DarkComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown };
    readonly DarkCheckBox _x64 = new() { Text = "Use the 64-bit client when available" };
    readonly DarkCheckBox _rename = new() { Text = "Rename game windows (\"DDO - <character>\")" };
    readonly DarkCheckBox _updateFirst = new() { Text = "Update the game before launching" };
    readonly DarkCheckBox _highRes = new() { Text = "Download high-resolution textures when updating" };
    readonly DarkCheckBox _bonusDays = new() { Text = "Show DDO bonus days next to the server lights" };
    readonly NumericUpDown _delay = new() { Minimum = 0, Maximum = 120, Width = 70 };
    readonly TextBox _language = new() { Width = 120 };
    readonly ComboBox _cycleKey = new DarkComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 240 };
    readonly DarkCheckBox _jumpKeys = new() { Text = "Ctrl+Alt+1 to 9 jumps straight to that game (Party list order)" };
    readonly ComboBox _raidKey = new DarkComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 240 };
    readonly ComboBox _onClose = new DarkComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 340 };
    static readonly (GameCloseAction Value, string Label)[] CloseChoices =
    {
        (GameCloseAction.AskIfCrashed, "Offer to log back in if it crashed"),
        (GameCloseAction.RelaunchIfCrashed, "Log back in automatically if it crashed"),
        (GameCloseAction.AskAlways, "Offer to log back in whenever a game closes"),
        (GameCloseAction.Nothing, "Do nothing"),
    };
    readonly ThemePicker _themes = new();
    readonly WindowCycler _cycler;
    DateTime _closingAllUntil;
    // Log + status
    readonly TextBox _log = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
    readonly AppStatusBar _status = new();
    readonly LogHeader _logHeader = new();
    SplitContainer _split = null!;
    Panel _logWrap = null!;
    int _logOpenHeight = 170;
    bool _logSqueezed;
    static readonly string Version = Application.ProductVersion.Split('+')[0];

    public MainForm(AppConfig cfg, StartupOptions startup)
    {
        _cfg = cfg; _startup = startup;
        _launcher = new GameLauncher(cfg, Log);
        _patcher = new GamePatcher(cfg, _launcher, Log, SetStatus);
        _cycler = new WindowCycler(cfg, Log) { OnLogRaid = () => OnUi(() => AskLogRaid(overGame: true)) };
        Text = "Hireling";
        Icon = Theme.AppIcon();
        Size = new Size(1060, 720);
        MinimumSize = new Size(760, 660);   // any lower and the Party list has no room
        StartPosition = FormStartPosition.CenterScreen;
        Theme.DarkTitleBar(this);

        var body = new Panel { Dock = DockStyle.Fill };
        _pageLayouts = new LayoutsPage(cfg, Log);
        body.Controls.Add(BuildHelpPage());
        body.Controls.Add(BuildTimersPage());
        body.Controls.Add(_pageLayouts);
        body.Controls.Add(BuildSettingsPage());
        body.Controls.Add(BuildAccountsPage());
        body.Controls.Add(BuildPartyPage());

        var split = _split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, FixedPanel = FixedPanel.Panel2, SplitterWidth = 4, BackColor = Theme.Back };
        split.Panel1.Controls.Add(body);
        _logWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 0, 12, 10) };
        var logCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 6, 8), Fill = Theme.LogBack };
        logCard.Controls.Add(_log);
        _logWrap.Controls.Add(logCard);
        split.Panel2.Controls.Add(_logWrap);
        split.Panel2.Controls.Add(_logHeader);
        _logHeader.Click += (_, _) => SetLogCollapsed(!_logHeader.Collapsed, save: true);

        Controls.Add(split);
        Controls.Add(_status);
        Controls.Add(new HeaderRule());
        Controls.Add(BuildNav());
        var banner = new Banner();
        banner.Controls.Add(_bonus);   // top-right of the header, clear of the tabs
        BuildUpdateButton(banner);
        Controls.Add(banner);
        DdoLayout.UseGameFolder(cfg.GameDirectory);

        Theme.Apply(this);
        _log.BackColor = Theme.LogBack; _log.ForeColor = Theme.Muted; _log.Font = Theme.Mono; _log.BorderStyle = BorderStyle.None;
        Theme.StyleListView(_chars, PartyBadge);
        Theme.StyleListView(_accounts);
        _status.RightText = $"Hireling v{Version}";

        Load += (_, _) =>
        {
            split.Panel2MinSize = _logHeader.Height;
            split.SplitterDistance = Math.Max(250, split.Height - _logOpenHeight);
            if (_cfg.LogCollapsed) SetLogCollapsed(true, save: false);
            split.Resize += (_, _) => SqueezeLog();
            SqueezeLog();
        };
        Shown += async (_, _) => await OnShownAsync();
        FormClosing += (_, e) =>
        {
            // Optional: the X hides to the tray. Exit from the tray menu, Windows shutting down, or an update still quit.
            if (_cfg.CloseToTray && !_exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                if (!_trayTipShown) { _trayTipShown = true; _tray.ShowBalloonTip(4000, "Hireling", "Still running here. Right-click the lantern and pick Exit Hireling to quit.", ToolTipIcon.Info); }
                return;
            }
            _cts?.Cancel();
        };
        FormClosed += (_, _) =>
        {
            foreach (var t in new[] { _statusTimer, _serverTimer, _bonusFetchTimer, _bonusTickTimer, _timerTick, _updateTimer }) t.Dispose();
            _serverMenu?.Dispose(); _setupMenu?.Dispose(); _tips.Dispose();
            _tray.Visible = false; _tray.ContextMenuStrip?.Dispose(); _tray.Dispose();
        };
        BuildTray();
        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized && _cfg.MinimizeToTray && !_exiting)
            {
                Hide();
                if (!_trayTipShown) { _trayTipShown = true; _tray.ShowBalloonTip(4000, "Hireling", "Still running here. Double-click to open, right-click for quick actions.", ToolTipIcon.Info); }
            }
        };
        _timerTick.Tick += (_, _) => TickTimers();
        _timerTick.Start();

        RefreshCharacters(); RefreshAccounts(); RefreshGroups(); LoadSettingsUi(); UpdateButtons();
        _statusTimer.Tick += (_, _) => RefreshInGame();
        _statusTimer.Start();
        _serverTimer.Tick += async (_, _) => await RefreshServerLightAsync();
        _serverTimer.Start();
        _bonusFetchTimer.Tick += async (_, _) => await RefreshBonusesAsync();
        _bonusFetchTimer.Start();
        _bonusTickTimer.Tick += (_, _) => { _bonus.Refresh_(); UpdateBonusStatus(); };
        _bonusTickTimer.Start();
        _light.MouseUp += (_, e) => ShowServerMenu(e.Location);
        _lamLight.MouseUp += async (_, _) => { _lamLight.SetChecking(); await RefreshLamanniaAsync(); };
        _lamLight.Visible = _cfg.ShowLamannia;
    }

    // ---------- Layout ----------

    Control BuildNav()
    {
        var holder = new Panel { Dock = DockStyle.Top, Height = 48 };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 4), WrapContents = false };
        _light.Dock = DockStyle.Right;
        _lamLight.Dock = DockStyle.Right;
        holder.Controls.Add(bar);
        holder.Controls.Add(_lamLight);
        holder.Controls.Add(_light);
        void Add(string text, string glyph, Panel page)
        {
            var b = new RoundButton { Text = text, Glyph = glyph, IsTab = true, Margin = new Padding(0, 0, 4, 0), MinimumSize = new Size(96, 38), Padding = new Padding(16, 4, 16, 4), Font = Theme.Heading };
            b.Click += (_, _) => ShowPage(page);
            _nav.Add((b, page));
            bar.Controls.Add(b);
        }
        Add("Party", Icons.Party, _pageParty);
        Add("Accounts", Icons.Account, _pageAccounts);
        Add("UI Layouts", Icons.Screen, _pageLayouts);
        Add("Timers", "\uE916", _pageTimers);
        Add("Settings", Icons.Settings, _pageSettings);
        Add("Help", Icons.Help, _pageHelp);
        bar.HandleCreated += (_, _) => ShowPage(_pageParty);
        // On a narrow window, tabs shrink to just their icons (the name shows as a tip) so none get hidden.
        foreach (var (b, _) in _nav) { b.Tag = b.Text; _tips.SetToolTip(b, b.Text); }
        void Fit()
        {
            int lights = holder.Controls.Cast<Control>().Where(c => c != bar && c.Visible).Sum(c => c.Width);
            int room = holder.ClientSize.Width - lights - bar.Padding.Horizontal;
            int full = _nav.Sum(n => n.Button.SizeFor((string)n.Button.Tag!, new Size(96, 38)).Width + n.Button.Margin.Horizontal);
            bool compact = full > room;
            foreach (var (b, _) in _nav)
            {
                var want = compact ? "" : (string)b.Tag!;
                if (b.Text != want) { b.Text = want; b.MinimumSize = new Size(compact ? 48 : 96, 38); }
            }
        }
        holder.Resize += (_, _) => Fit();
        holder.Layout += (_, e) => { if (e.AffectedControl != bar) Fit(); };
        return holder;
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

    static Label Hint(string text) => new() { Text = text, Dock = DockStyle.Top, AutoSize = false, Height = 40, Tag = "muted", Padding = new Padding(2, 4, 2, 0) };

    Panel BuildPartyPage()
    {
        var page = _pageParty;
        _chars.Columns.Add("Character", 190);
        _chars.Columns.Add("Account", 150);
        _chars.Columns.Add("Server", 150);
        _chars.Columns.Add("Status", 150);
        _chars.Columns.Add("Tags and notes", 170);
        _chars.ShowItemToolTips = true;   // the full notes
        _chars.Columns.Add("Window", 200);
        _chars.EmptyText = "No characters yet.\nAdd your DDO logins on the Accounts tab, then press Add character below.";
        _chars.EmptyGlyph = Icons.Party;
        _chars.DoubleClick += async (_, _) => { if (Highlighted() is { } c) await LaunchManyAsync(new[] { c }); };
        _chars.ItemChecked += (_, e) => OnTicked(e.Item);
        _chars.SelectedIndexChanged += (_, _) => UpdateButtons();

        var menu = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()), BackColor = Theme.Surface, ForeColor = Theme.Text, Font = Theme.Body };
        menu.Items.Add("Play just this character", null, async (_, _) => { if (Highlighted() is { } c) await LaunchManyAsync(new[] { c }); });
        menu.Items.Add("Edit...", null, (_, _) => { if (Highlighted() is { } c) EditCharacter(c); });
        menu.Items.Add("Start a timer...", null, (_, _) => { if (Highlighted() is { } c) StartTimer(c.Id); });
        menu.Items.Add("Remove", null, (_, _) => RemoveCharacter());
        menu.Items.Add(new ToolStripSeparator());
        var onlyServer = menu.Items.Add("", null, (_, _) => { if (Highlighted() is { } c) _filter.Text = RosterSearch.Only("server", GameLauncher.StripTag(ServerOf(c))); });
        var onlyAccount = menu.Items.Add("", null, (_, _) => { if (Highlighted() is { } c && _cfg.FindAccount(c.AccountId) is { } a) _filter.Text = RosterSearch.Only("account", a.Username); });
        var everyone = menu.Items.Add("Show everyone", null, (_, _) => _filter.Text = "");
        menu.Opening += (_, _) =>
        {
            var c = Highlighted();
            var server = c == null ? "" : GameLauncher.StripTag(ServerOf(c));
            var account = c == null ? "" : _cfg.FindAccount(c.AccountId)?.Username ?? "";
            onlyServer.Text = $"Show only {server.Replace("&", "&&")}"; onlyServer.Available = server != "";
            onlyAccount.Text = $"Show only account {account.Replace("&", "&&")}"; onlyAccount.Available = account != "";
            everyone.Enabled = _filter.Text.Trim() != "";
        };
        _chars.ContextMenuStrip = menu;
        _chars.MouseDown += (_, e) => { if (e.Button == MouseButtons.Right && _chars.HitTest(e.Location).Item is { } it) it.Selected = true; };

        var hint = Hint("Tick the box next to each character you want to bring, then press Launch party (one character per account).  " +
                        "To play a single character, double-click it, or right-click > Play just this character.");

        var partyBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 2, 0, 6), WrapContents = true };
        partyBar.Controls.Add(new Label { Text = "Saved party", AutoSize = true, Margin = new Padding(0, 9, 8, 0), Tag = "heading" });
        partyBar.Controls.Add(_groups);
        _groups.SelectedIndexChanged += (_, _) => CheckGroupMembers();
        partyBar.Controls.Add(Ui.Btn("Save ticked as party...", (_, _) => SaveGroup(), glyph: Icons.Save));
        partyBar.Controls.Add(Ui.Btn("Delete party", (_, _) => DeleteGroup(), glyph: Icons.Delete, quiet: true));
        var filterField = Card.Field(_filter, 310);
        _filterClear.Font = Icons.Font(7.5f);
        _filterClear.Click += (_, _) => { _filter.Text = ""; _filter.Focus(); };
        _tips.SetToolTip(_filterClear, "Show everyone (Esc)");
        filterField.Controls.Add(_filterCount);
        filterField.Controls.Add(_filterClear);
        filterField.Margin = new Padding(18, 3, 3, 3);
        partyBar.Controls.Add(filterField);
        _filter.TextChanged += (_, _) => RefreshCharacters();

        // While launching or updating, this button becomes "Stop".
        _launchParty.Click += async (_, _) =>
        {
            if (_cts != null) { _cts.Cancel(); Log("Stopping..."); return; }
            await LaunchManyAsync(TickedList());
        };

        // Row actions sit right under the list; they act on the highlighted character.
        var rowBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = true, Padding = new Padding(0, 6, 0, 0) };
        rowBar.Controls.Add(Ui.Btn("Add character...", (_, _) => EditCharacter(null), glyph: Icons.Add));
        foreach (var b in new[]
                 {
                     Ui.Btn("Edit...", (_, _) => { if (Highlighted() is { } c) EditCharacter(c); }, glyph: Icons.Edit),
                     Ui.Btn("Remove", (_, _) => RemoveCharacter(), glyph: Icons.Delete, quiet: true),
                     Ui.IconBtn(Icons.Up, "Move up in the list", (_, _) => MoveCharacter(-1)),
                     Ui.IconBtn(Icons.Down, "Move down in the list", (_, _) => MoveCharacter(1)),
                 })
        { _rowButtons.Add(b); rowBar.Controls.Add(b); }
        AddSetupPicker(rowBar);

        // Main actions: launch on the left, game maintenance on the right.
        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2, Padding = new Padding(0, 10, 0, 4) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var right = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right | AnchorStyles.Top, Margin = new Padding(0, 4, 0, 0) };
        var update = Ui.Btn("Update game", async (_, _) => await UpdateGameAsync(), glyph: Icons.Download);
        _launchButtons.Add(update);
        right.Controls.Add(update);
        right.Controls.Add(Ui.Btn("Remember window spots", (_, _) => RememberSpots(), glyph: Icons.Pin, quiet: true));
        right.Controls.Add(Ui.Btn("Close all games", (_, _) => CloseAll(), glyph: Icons.Close, quiet: true));
        bottom.Controls.Add(_launchParty, 0, 0);
        bottom.Controls.Add(right, 1, 0);

        var listCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(4, 6, 4, 6) };
        listCard.Controls.Add(_chars);
        page.Controls.Add(listCard);
        page.Controls.Add(partyBar);
        page.Controls.Add(hint);
        page.Controls.Add(rowBar);
        page.Controls.Add(bottom);
        page.Resize += (_, _) => hint.Visible = page.Height >= 340 && page.Width >= 860;   // in a small window the list needs the room more
        return page;
    }

    Panel BuildAccountsPage()
    {
        var page = _pageAccounts;
        _accounts.Columns.Add("Login name", 220);
        _accounts.Columns.Add("Subscription", 300);
        _accounts.Columns.Add("Password", 110);
        _accounts.DoubleClick += (_, _) => { if (_accounts.SelectedItems.Count > 0) EditAccount((Account)_accounts.SelectedItems[0].Tag!); };
        var hint = Hint("Your DDO logins. Passwords are encrypted with your Windows account and only sent to DDO's login server.");
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 8, 0, 4) };
        bottom.Controls.Add(Ui.Btn("Add account...", (_, _) => EditAccount(null), glyph: Icons.Add));
        bottom.Controls.Add(Ui.Btn("Edit...", (_, _) => { if (_accounts.SelectedItems.Count > 0) EditAccount((Account)_accounts.SelectedItems[0].Tag!); }, glyph: Icons.Edit));
        bottom.Controls.Add(Ui.Btn("Remove", (_, _) => RemoveAccount(), glyph: Icons.Delete, quiet: true));
        _accounts.EmptyText = "No accounts yet.\nPress Add account to add your DDO login.";
        _accounts.EmptyGlyph = Icons.Account;
        var accCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(4, 6, 4, 6) };
        accCard.Controls.Add(_accounts);
        page.Controls.Add(accCard);
        page.Controls.Add(hint);
        page.Controls.Add(bottom);
        return page;
    }

    Panel BuildSettingsPage()
    {
        var page = _pageSettings;
        var stack = Ui.Stack();

        // Each card is a label / control / extra grid; notes sit under their setting.
        TableLayoutPanel g = null!;
        int r = 0;
        TableLayoutPanel NewGrid() { r = 0; return g = Ui.FormGrid(); }
        void Note(string text)
        {
            var n = new Label { AutoSize = true, MaximumSize = new Size(580, 0), Tag = "muted", Font = Theme.Small, Margin = new Padding(3, 0, 3, 10), Text = text };
            g.Controls.Add(n, 1, r++); g.SetColumnSpan(n, 2);
        }
        void Row(string label, Control c, Control? extra = null)
        {
            g.Controls.Add(Ui.Lbl(label), 0, r); g.Controls.Add(c, 1, r);
            if (extra != null) g.Controls.Add(extra, 2, r);
            r++;
        }
        void Check(DarkCheckBox cb) { g.Controls.Add(cb, 1, r); g.SetColumnSpan(cb, 2); r++; }
        static FlowLayoutPanel Fixed(Control c) { var f = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty, WrapContents = false }; f.Controls.Add(c); return f; }

        // Game
        NewGrid();
        var dirButtons = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty, WrapContents = false };
        dirButtons.Controls.Add(Ui.Btn("Browse...", (_, _) =>
        {
            using var d = new FolderBrowserDialog { SelectedPath = _gameDir.Text };
            if (d.ShowDialog(this) == DialogResult.OK) { _gameDir.Text = d.SelectedPath; SaveSettings(); }
        }, glyph: Icons.Folder));
        dirButtons.Controls.Add(Ui.Btn("Find", (_, _) =>
        {
            var found = GameFinder.Find();
            if (found != null) { _gameDir.Text = found; SaveSettings(); Log($"Found DDO in {found}"); }
            else Log("Couldn't find DDO automatically. Use Browse to pick the folder that has ddo.launcherconfig in it.");
        }, glyph: Icons.Search, quiet: true));
        Row("DDO game folder", Card.Field(_gameDir), dirButtons);
        Row("Client language", Fixed(Card.Field(_language, 160)));
        Check(_x64);
        Note("Faster and uses more memory. Leave on unless the game crashes.");
        Check(_updateFirst);
        Note("Checks for a game patch each time you launch. Slower start, never out of date.");
        Check(_highRes);
        Check(_bonusDays);
        Note("Reads DDO's official launcher news (the same feed the official launcher shows) every 30 minutes and lights up while a bonus is running.");
        stack.Controls.Add(Ui.Section("Game", Icons.Game, g));

        // Appearance
        NewGrid();
        var themeHint = new Label { AutoSize = true, Tag = "muted", Margin = new Padding(3, 0, 3, 6), Text = "Pick a color theme. It changes right away and is remembered." };
        foreach (var c in new Control[] { themeHint, _themes }) { g.Controls.Add(c, 0, r++); g.SetColumnSpan(c, 3); }
        stack.Controls.Add(Ui.Section("Appearance", "\uE790", g));   // Color

        // Launching
        NewGrid();
        Row("Default server", _defaultServer, Ui.Btn("Refresh list", async (_, _) => await LoadServersAsync(refresh: true), glyph: Icons.Refresh, quiet: true));
        Note("Used for any character that doesn't name its own server.");
        Row("Seconds between launches", Fixed(Card.Field(_delay, 90)));
        Note("Wait between each character in a party, so the logins don't trip over each other.");
        Check(_rename);
        Note("So you can tell the game windows apart on the taskbar.");
        stack.Controls.Add(Ui.Section("Launching", Icons.Rocket, g));

        // Hotkeys
        NewGrid();
        _cycleKey.Items.AddRange(HotkeyChoice.Cycle);
        Row("Next game window key", Fixed(_cycleKey));
        Note("Press it in any game window to jump to the next one. Add Shift to go back. It only works while a DDO window is in front, so Ctrl+Tab still works normally in your browser. Hireling has to stay open (minimized is fine).");
        Check(_jumpKeys);
        Note("Ctrl+Alt+1 is the first game in your Party list that's running, Ctrl+Alt+2 the second, and so on.");
        _raidKey.Items.AddRange(HotkeyChoice.LogRaid);
        Row("Log raid key", Fixed(_raidKey));
        Note("Press it in a game window after a raid: a small window opens with everyone who's in game ticked, and Enter starts all their timers.");
        stack.Controls.Add(Ui.Section("Hotkeys", Icons.Keyboard, g));

        // When a game closes
        NewGrid();
        _onClose.Items.AddRange(CloseChoices.Select(c => (object)c.Label).ToArray());
        Row("When a game closes", Fixed(_onClose));
        Note("A crash is a game that closes with an error. Closing games yourself or with Close all games never asks.");
        stack.Controls.Add(Ui.Section("When a game closes", Icons.Shield, g));

        // Finding raids
        NewGrid();
        Check(_raidsOnline);
        Note("Adds a Find raids button to the Timers tab. When you press it, Hireling sends your character and server names to DDO Audit, a free fan site, and shows the raids it saw them leave in the last 66 hours. It can't tell whether you finished one.");
        Check(_raidsInGame);
        Note("Type /quest in game, then press Find raids. Hireling takes a picture of each game window it started and reads the timers in the chat, on this PC only. It doesn't read the game's memory. DDO's Code of Conduct doesn't allow third-party tools without permission, so turning this on is your choice.");
        stack.Controls.Add(Ui.Section("Finding raids", Icons.Search, g));

        // Tray and updates
        NewGrid();
        Check(_trayBox);
        Check(_closeTrayBox);
        Note("Minimizing hides Hireling by the clock instead of the taskbar. Double-click the lantern there to open it; right-click it to launch a party, see the server, or close games. If you tick the second box, the X does the same and you quit from the lantern's menu (Exit Hireling).");
        Check(_updatesBox);
        Row("Get updates from", Card.Field(_updateRepo), Ui.Btn("Check now", async (_, _) => await CheckForUpdateAsync(UpdateCheck.Asked), glyph: Icons.Refresh, quiet: true));
        Note("The GitHub page Hireling's new versions are published on, as owner/name. Leave blank to use the one built in" + (Updater.DefaultRepo == "" ? " (none yet)." : $" ({Updater.DefaultRepo})."));
        stack.Controls.Add(Ui.Section("Tray and updates", Icons.Download, g));

        // Your data
        var data = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
        data.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(760, 0), Margin = new Padding(3, 0, 3, 8), Tag = "muted",
            Text = $"Settings and accounts are stored in:\n{ConfigStore.ConfigPath}\n\nPasswords are encrypted with your Windows account (DPAPI), so the file is useless on another PC or Windows user.",
        });
        data.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(760, 0), Margin = new Padding(3, 0, 3, 10), Tag = "muted", Font = Theme.Mono,
            Text = "Hireling.exe --party \"Raid team\" [--exit]\nHireling.exe --char Name [--char Other] [--exit]\nHireling.exe --update",
        });
        var tools = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = Padding.Empty };
        tools.Controls.Add(Ui.Btn("Open settings folder", (_, _) =>
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Path.GetDirectoryName(ConfigStore.ConfigPath)}\"") { UseShellExecute = true }), glyph: Icons.Folder, quiet: true));
        tools.Controls.Add(Ui.Btn("Import from DDO-ML...", (_, _) => ImportDdoMl(), glyph: Icons.Import, quiet: true));
        data.Controls.Add(tools);
        data.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(760, 0), Margin = new Padding(3, 12, 3, 8), Tag = "muted",
            Text = $"Hireling keeps your last {ConfigBackup.Keep} settings backups, made as you use it (at most one every few hours) and before every import. Export makes a file you can keep or share; passwords are left out unless you say otherwise.",
        });
        data.Controls.Add(BuildBackupTools());
        stack.Controls.Add(Ui.Section("Your data and command line", Icons.Data, data));

        foreach (Control c in new Control[] { _defaultServer, _delay, _language, _gameDir })
            c.Leave += (_, _) => SaveSettings();
        _cycleKey.SelectedIndexChanged += (_, _) => { SaveSettings(); if (!_loadingSettings) _cycler.Register(Handle); };
        _raidKey.SelectedIndexChanged += (_, _) => { SaveSettings(); if (!_loadingSettings) _cycler.Register(Handle, quiet: true); };
        _jumpKeys.CheckedChanged += (_, _) => { SaveSettings(); if (!_loadingSettings) _cycler.Register(Handle); };
        _onClose.SelectedIndexChanged += (_, _) => SaveSettings();
        _themes.Picked += id => { _cfg.Theme = id; Theme.Use(id); Save(); };
        _updateRepo.Leave += (_, _) => SaveSettings();
        foreach (var cb in new[] { _x64, _rename, _updateFirst, _highRes, _trayBox, _closeTrayBox, _updatesBox })
            cb.CheckedChanged += (_, _) => SaveSettings();
        foreach (var cb in new[] { _raidsOnline, _raidsInGame })
            cb.CheckedChanged += (_, _) => { SaveSettings(); ShowFindRaidsButton(); };
        _bonusDays.CheckedChanged += async (_, _) =>
        {
            SaveSettings();
            if (_loadingSettings) return;
            if (_cfg.ShowBonusDays) await RefreshBonusesAsync();
            else { _bonus.SetBonuses(new()); UpdateBonusStatus(); }
        };
        _defaultServer.SelectedIndexChanged += (_, _) => { if (_defaultServer.SelectedItem is string s) { _defaultServer.Text = s; SaveSettings(); } };
        page.Controls.Add(stack);
        return page;
    }

    public const string Disclaimer =
        "Hireling is a free, unofficial fan-made tool. It is not made, endorsed or supported by Standing Stone Games or Daybreak Game Company. " +
        "Dungeons & Dragons Online and DDO are trademarks of their respective owners; Dungeons & Dragons is a trademark of Wizards of the Coast.\n\n" +
        "Hireling only does what the official launcher does (logs in, picks a server, starts and patches the game) plus things outside the game " +
        "(window placement, hotkeys, UI layout files, timers and a raid log). It never reads the game's memory or changes the game. Optional extras that look at a picture of the game window are off unless you turn them on.\n\n" +
        "It is provided as is, without any warranty. Use it at your own risk; you are responsible for following DDO's Terms of Service and Code of Conduct.";

    Panel BuildHelpPage()
    {
        var page = _pageHelp;
        var stack = Ui.Stack();
        Label Body(string text) => new() { Text = text, AutoSize = true, MaximumSize = new Size(780, 0), Margin = new Padding(3, 8, 3, 2) };
        void Section(string title, string glyph, string body) => stack.Controls.Add(Ui.Section(title, glyph, Body(body)));

        Section("Getting started", Icons.Info,
            "1.  Settings: check the DDO game folder (press Find).\n2.  Accounts: add each DDO account and its password.\n3.  Party: Add character for each character you play (name, account, server).\n4.  Tick the characters you want and press Launch party.");
        stack.Controls.Add(BuildReportSection());
        Section("Party", Icons.Party,
            "Tick = in the next launch. Click a row just to highlight it for Edit or Remove.\nDouble-click a character (or right-click > Play just this character) to play only that one.\nOne character per account at a time: ticking a second one on the same account unticks the first.\nSave ticked as party keeps a group you launch often.");

        // Shortcuts, drawn as keycaps.
        var keys = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
        keys.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        keys.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        void Key(string combo, string what)
        {
            keys.Controls.Add(new KeyCaps(combo));
            keys.Controls.Add(new Label { Text = what, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 4, 3, 4) });
        }
        Key("Ctrl+Tab", "Next game window");
        Key("Ctrl+Shift+Tab", "Previous game window");
        Key("Ctrl+Alt+1 – 9", "Jump straight to that game (Party list order)");
        var keyNote = new Label
        {
            AutoSize = true, MaximumSize = new Size(780, 0), Tag = "muted", Margin = new Padding(3, 8, 3, 0),
            Text = "These only work while a DDO window is in front, so other programs keep their shortcuts. Change the key in Settings. Hireling must stay open; minimized is fine.",
        };
        keys.Controls.Add(keyNote); keys.SetColumnSpan(keyNote, 2);
        stack.Controls.Add(Ui.Section("Switching between games", Icons.Keyboard, keys));

        Section("Windows", Icons.Screen,
            "Edit a character to choose windowed or full-screen windowed, its size and where it goes (a monitor half, quarter, etc.).\nMove your game windows where you like them and press Remember window spots to keep those spots.\nWindow setup (under the Party list) keeps several arrangements, such as one for two monitors and one for a laptop. The ... button saves the current one under a new name, renames or deletes it. Changing a character's window or pressing Remember window spots changes the setup you're on. The screen button moves games that are already open.");
        Section("UI Layouts", Icons.Screen,
            "New layout... asks how many hotbars and chat windows you want, then opens the ghost view so you can drag them where you like.\nDouble-click a saved layout (or use the pencil) to edit it in the ghost view; the bin button deletes it to the Recycle Bin after asking.\nOr pick one of your saved DDO layouts, a screen or window size, and how many hotbars and where.\nSave to DDO, then in game type the load command (it's copied for you), e.g. /ui layout load H-1920x1080-center2\nTo save your current in-game UI first: /ui layout save MyUI");
        Section("Updating the game", Icons.Download, "Update game patches DDO without the official launcher. Close all game windows first.");
        Section("Server lights", Icons.Info, "Green = up, amber = queue or busy, red = down, grey = closed. Click the light to choose which server it shows.");
        Section("Timers", "\uE916", "Start a countdown for a raid timer, a daily reward or anything else: Timers tab > Start timer, or right-click a character on the Party tab. Enter the time left as the game shows it; Hireling remembers the length for next time. The Party list shows each character's next timer, and you get a notification when one is done.");
        Section("Raid log", Icons.Party, "After a raid, press Log raid on the Timers tab (or right-click the lantern by the clock). Whoever is in game is already ticked, or your ticked party if no game is open. Enter starts everyone's timer and adds the run to your raid history. You can also set a key for it under Settings > Hotkeys, to press while you're in the game.\nNext unlocks shows who can raid now, who comes off timer when, and when each saved party is complete again. Copy for Discord puts that in a message where everyone sees the times in their own time zone.");
        Section("Finding raids", Icons.Search, "Optional, and off until you turn it on under Settings > Finding raids. Find raids on the Timers tab then suggests raids to log, and you tick the ones that are right. It can ask DDO Audit (a fan site) which raids your characters left recently, or read the list you get by typing /quest in game.");
        Section("Backups", Icons.Save, "Hireling keeps your last 10 settings backups by itself, and offers the newest if the settings file ever gets damaged. Under Settings > Your data you can restore one, export your settings to a file (without passwords unless you ask), or import a file. An import backs up what you have first.");
        Section("Search, tags and notes", Icons.Search, "Type in the search box on the Party tab (Ctrl+F) to show only characters whose name, account, server, tags or notes match; Esc shows everyone again. Several words all have to match, in any order. To look in one place, type server:thrane, account:, name:, tag: or note:, or right-click a character and pick Show only.\nEach server has its own color in the list, and the dot shows which characters share an account.\nGive characters tags (Edit character > Tags), like \"raid ready\" or \"needs TR\". Notes are for anything longer; the Party list shows the first line, and hovering shows the rest. Ticked characters stay ticked while hidden.");
        Section("Tray and updates", Icons.Download, "Minimizing sends Hireling to the system tray (by the clock); right-click the lantern there for quick actions. To get the newest Hireling, press Update Hireling at the top right; it lights up when there's a new one. It downloads, installs and restarts by itself, and your accounts and settings are kept.");
        Section("Bonus days", Icons.Info, "When DDO has bonus days (extra XP, loot and so on), a colored pill appears next to the server lights with what's on and when it ends, in your time. Click it for details and a link to the official post. It reads DDO's official launcher news every 30 minutes; turn it off under Settings > Game.");
        Section("Colors", "\uE790", "Pick a color theme under Settings > Appearance. Lantern is the original look.");
        Section("If a game crashes", Icons.Shield, "Hireling offers to log that character back in. Change this under Settings > When a game closes.");
        Section("Your passwords", Icons.Lock, "Stored encrypted with your Windows login (DPAPI) and only ever sent to DDO's own login servers over HTTPS. Copying Hireling's settings file to another PC or user won't reveal them.");
        Section("Legal", Icons.Info, Disclaimer);
        var credit = new Label
        {
            AutoSize = true, Tag = "muted", Margin = new Padding(3, 4, 3, 8),
            Text = $"Hireling {Version}  ·  created by Tempus of Shadowdale",
        };
        stack.Controls.Add(credit);
        page.Controls.Add(stack);
        return page;
    }

    /// <summary>Only one ticked character per account: ticking another on the same account unticks the first.</summary>
    void OnTicked(ListViewItem item)
    {
        if (_refreshingList) return;
        var ch = (CharacterEntry)item.Tag!;
        if (!item.Checked) { _ticked.Remove(ch.Id); UpdateButtons(); return; }
        if (!_ticked.Add(ch.Id) || _syncingTicks) { UpdateButtons(); return; }
        // Includes characters hidden by the filter.
        foreach (var otherId in _ticked.Where(id => id != ch.Id).ToList())
        {
            var oc = _cfg.FindCharacter(otherId);
            if (oc == null || oc.AccountId != ch.AccountId) continue;
            _ticked.Remove(otherId);
            _syncingTicks = true;
            try { foreach (ListViewItem other in _chars.Items) if (((CharacterEntry)other.Tag!).Id == otherId) other.Checked = false; }
            finally { _syncingTicks = false; }
            var acct = _cfg.FindAccount(ch.AccountId)?.Username ?? "that account";
            Log($"Unticked {oc.DisplayName}: {ch.DisplayName} uses the same account ({acct}), and an account can only play one character at a time.");
        }
        UpdateButtons();
    }

    /// <summary>Ticked characters in Party list order (hidden ones included).</summary>
    List<CharacterEntry> TickedList() => _cfg.Characters.Where(c => _ticked.Contains(c.Id)).ToList();

    /// <summary>The server a character plays on, also when it's the default one.</summary>
    string ServerOf(CharacterEntry c) => c.Server == "" ? _cfg.DefaultServer : c.Server;

    /// <summary>Colours in the Party list: a pill for the server, and a dot for the account once there's more than one.</summary>
    Badge? PartyBadge(ListViewItem item, int column)
    {
        var c = (CharacterEntry)item.Tag!;
        if (column == 2 && ServerOf(c) is { Length: > 0 } server)
            return new Badge(GameLauncher.StripTag(server), Badges.ServerGroup(server), After: c.Server == "" ? "default" : "");
        if (column == 1 && _cfg.Accounts.Count > 1 && _cfg.Accounts.FindIndex(a => a.Id == c.AccountId) is >= 0 and var i)
            return new Badge(item.SubItems[1].Text, i, Dot: true);
        return null;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.F) && _pageParty.Visible) { _filter.Focus(); _filter.SelectAll(); return true; }
        if (keyData == Keys.Escape && _filter.Focused && _filter.Text != "") { _filter.Text = ""; return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>Updates the Status column from the clients this launcher started.</summary>
    void RefreshInGame()
    {
        var live = _cfg.LiveClients();
        foreach (ListViewItem item in _chars.Items)
        {
            var c = (CharacterEntry)item.Tag!;
            string text = live.Any(r => r.CharacterId == c.Id) ? "● In game"
                : live.Any(r => r.AccountId == c.AccountId) ? "Account busy" : TimerText(c.Id);
            if (item.SubItems[3].Text != text) item.SubItems[3].Text = text;
        }
        int n = live.Select(r => r.CharacterId).Distinct().Count();
        foreach (var b in _runningButtons) b.Enabled = n > 0;
        _status.RightText = (n == 0 ? "No games running" : n == 1 ? "1 game running" : $"{n} games running") + $"   ·   Hireling v{Version}";
    }

    void UpdateButtons()
    {
        var n = _ticked.Count;
        var busy = _cts != null;
        _launchParty.Text = busy ? "Stop" : n == 0 ? "Launch party" : $"Launch party ({n})";
        _launchParty.Glyph = busy ? Icons.Stop : Icons.Play;
        _launchParty.Enabled = busy || n > 0;
        _launchParty.Invalidate();
        foreach (var b in _launchButtons) b.Enabled = !busy;
        foreach (var b in _rowButtons) b.Enabled = Highlighted() != null;
    }

    void SetBusy(bool busy)
    {
        if (!busy) { _cts?.Dispose(); _cts = null; }
        UpdateButtons();
    }

    // ---------- Startup ----------

    async Task OnShownAsync()
    {
        _redactor.Note(_startup);
        Log($"Hireling {Version}");
        if (!_cfg.SeenNotice)
        {
            MessageBox.Show(this, Disclaimer + "\n\nYou can read this again any time on the Help tab.", "About Hireling", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _cfg.SeenNotice = true; Save();
        }
        if (string.IsNullOrWhiteSpace(_cfg.GameDirectory))
        {
            var found = GameFinder.Find();
            if (found != null) { _cfg.GameDirectory = found; _gameDir.Text = found; DdoLayout.UseGameFolder(found); Save(); Log($"Found DDO in {found}"); }
            else Log("Set your DDO game folder in Settings first.");
        }
        if (_cfg.Accounts.Count == 0) Log("Getting started: add your accounts on the Accounts tab, then add characters on the Party tab.");

        var serversTask = LoadServersAsync(refresh: false);
        // Started from a shortcut to launch or patch: just light the button up, don't put a question in the way.
        if (_cfg.CheckForUpdates) _ = CheckForUpdateAsync(_startup.HasWork || _startup.Update ? UpdateCheck.Quiet : UpdateCheck.Offer);
        async Task BonusesAfterServers() { await serversTask; await RefreshBonusesAsync(); }
        _ = BonusesAfterServers();   // not awaited here: a launch from a shortcut shouldn't wait for the news feed

        if (_startup.Update)
        {
            await serversTask;
            var updated = await UpdateGameAsync();
            if (updated && _startup.ExitAfter && !_startup.HasWork) { await Task.Delay(1500); Close(); return; }
        }

        if (_startup.HasWork)
        {
            await serversTask;
            List<CharacterEntry> list = new();
            if (_startup.Group != null)
            {
                var g = _cfg.Groups.FirstOrDefault(x => x.Name.Equals(_startup.Group, StringComparison.OrdinalIgnoreCase));
                if (g == null) Log($"No saved party named '{_startup.Group}'.");
                else list.AddRange(g.CharacterIds.Select(_cfg.FindCharacter).OfType<CharacterEntry>());
            }
            foreach (var name in _startup.Characters)
            {
                var c = _cfg.Characters.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (c == null) Log($"No character named '{name}'.");
                else list.Add(c);
            }
            var ok = await LaunchManyAsync(list);
            if (ok && _startup.ExitAfter) { await Task.Delay(1500); Close(); }
        }
    }

    async Task LoadServersAsync(bool refresh)
    {
        if (string.IsNullOrWhiteSpace(_cfg.GameDirectory)) return;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            var svc = await _launcher.GetServicesAsync(_cfg.GameDirectory, cts.Token, refresh);
            // Hide the retired 32-bit "[Old]" worlds.
            _servers = svc.Datacenter.Worlds.Select(w => w.Name)
                .Where(n => !n.EndsWith("[Old]", StringComparison.OrdinalIgnoreCase))
                .OrderBy(n => n).ToList();
            var cur = _defaultServer.Text;
            _defaultServer.Items.Clear();
            foreach (var s in _servers) _defaultServer.Items.Add(s);
            _defaultServer.Text = cur;
            if (refresh || string.IsNullOrWhiteSpace(_cfg.DefaultServer))
                Log($"Servers: {string.Join(", ", _servers)}");
            if (string.IsNullOrWhiteSpace(_cfg.DefaultServer)) Log("Pick a default server in Settings.");
            _ = RefreshServerLightAsync();
        }
        catch (Exception ex) { Log($"Couldn't load the server list: {ex.Message}"); _light.SetUnknown("Can't reach DDO's servers"); }
    }

    /// <summary>Checks every current server; the light shows the default one, the tooltip shows all.</summary>
    async Task RefreshServerLightAsync()
    {
        _ = RefreshLamanniaAsync();
        if (string.IsNullOrWhiteSpace(_cfg.GameDirectory)) { _light.SetUnknown("Set the game folder in Settings"); return; }
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var svc = await _launcher.GetServicesAsync(_cfg.GameDirectory, cts.Token);
            var worlds = svc.Datacenter.Worlds.Where(w => !w.Name.EndsWith("[Old]", StringComparison.OrdinalIgnoreCase)).OrderBy(w => w.Name).ToList();
            var results = await Task.WhenAll(worlds.Select(w => Gls.GetWorldHealthAsync(w, svc.Local.DataCenterServiceUrl, cts.Token)));
            var shown = string.IsNullOrWhiteSpace(_cfg.StatusServer) ? _cfg.DefaultServer : _cfg.StatusServer;
            var main = results.FirstOrDefault(h => GameLauncher.StripTag(h.Name).Equals(GameLauncher.StripTag(shown), StringComparison.OrdinalIgnoreCase))
                       ?? results.FirstOrDefault();
            _light.SetHealth(main, results);
        }
        catch (Exception) { _light.SetUnknown("Can't reach DDO's servers"); }
    }

    /// <summary>Click on the light: choose which server it shows, or check now.</summary>
    void ShowServerMenu(Point at)
    {
        _serverMenu?.Dispose();   // the last one; never while it's still closing
        var menu = _serverMenu = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()), BackColor = Theme.Surface, ForeColor = Theme.Text, Font = Theme.Body, ShowCheckMargin = true };
        menu.Items.Add(new ToolStripLabel("Show this server:") { ForeColor = Theme.Muted });
        var shown = string.IsNullOrWhiteSpace(_cfg.StatusServer) ? _cfg.DefaultServer : _cfg.StatusServer;
        foreach (var s in _servers)
        {
            var item = new ToolStripMenuItem(s) { Checked = GameLauncher.StripTag(s).Equals(GameLauncher.StripTag(shown), StringComparison.OrdinalIgnoreCase), ForeColor = Theme.Text };
            var name = s;
            item.Click += async (_, _) => { _cfg.StatusServer = name; Save(); _light.SetChecking(); await RefreshServerLightAsync(); };
            menu.Items.Add(item);
        }
        menu.Items.Add(new ToolStripSeparator());
        var lam = new ToolStripMenuItem("Show Lamannia light") { Checked = _cfg.ShowLamannia, ForeColor = Theme.Text };
        lam.Click += async (_, _) => { _cfg.ShowLamannia = !_cfg.ShowLamannia; _lamLight.Visible = _cfg.ShowLamannia; Save(); if (_cfg.ShowLamannia) await RefreshLamanniaAsync(); };
        menu.Items.Add(lam);
        var now = new ToolStripMenuItem("Check now") { ForeColor = Theme.Text };
        now.Click += async (_, _) => { _light.SetChecking(); await RefreshServerLightAsync(); };
        menu.Items.Add(now);
        menu.Show(_light, at);
    }

    /// <summary>Lamannia (the test server) has its own login service; it's usually closed between previews.</summary>
    async Task RefreshLamanniaAsync()
    {
        if (!_cfg.ShowLamannia) return;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            LocalLauncherConfig local;
            if (!string.IsNullOrWhiteSpace(_cfg.LamanniaDirectory) && Directory.Exists(_cfg.LamanniaDirectory))
                local = LocalLauncherConfig.Read(_cfg.LamanniaDirectory);
            else
                local = new LocalLauncherConfig("https://gls-lm.ddo.com/GLS.DataCenterServer/Service.asmx", "DDO", new());
            var dc = await Gls.GetDatacenterAsync(local, cts.Token);
            var results = await Task.WhenAll(dc.Worlds.Select(w => Gls.GetWorldHealthAsync(w, local.DataCenterServiceUrl, cts.Token)));
            if (results.Length == 0) { _lamLight.SetUnknown("Lamannia: closed"); return; }
            // Best state across Lamannia's worlds.
            var best = results.OrderBy(h => h.State).First();
            _lamLight.SetHealth(best with { Name = "Lamannia" }, results);
        }
        catch (Exception) { _lamLight.SetUnknown("Lamannia: unreachable"); }
    }

    // ---------- Launching ----------

    async Task<bool> LaunchManyAsync(IReadOnlyList<CharacterEntry> list)
    {
        if (_cts != null) { Log("Already launching; wait or press Stop."); return false; }
        if (list.Count == 0) { Log("Nothing to launch. Tick some characters (or pick a saved party) first."); return false; }

        // One login per account: a second login kicks the first client off.
        var seen = new HashSet<string>();
        var todo = new List<CharacterEntry>();
        foreach (var c in list)
        {
            if (seen.Add(c.AccountId)) todo.Add(c);
            else Log($"Skipping {c.DisplayName}: that account is already in this party (one character per account at a time).");
        }

        if (_cfg.UpdateBeforeLaunch && !await UpdateGameAsync(todo.Select(_launcher.GameDirFor)))
        {
            Log("Not launching because the update didn't finish.");
            return false;
        }

        _cts = new CancellationTokenSource();
        SetBusy(true);
        bool allOk = true, serversOk = true;
        try
        {
            for (int i = 0; i < todo.Count; i++)
            {
                try
                {
                    var proc = await _launcher.LaunchAsync(todo[i], _cts.Token, retry: serversOk);
                    serversOk = true;
                    WatchForClose(proc, todo[i]);
                    if (i < todo.Count - 1 && _cfg.LaunchDelaySeconds > 0)
                        await Task.Delay(TimeSpan.FromSeconds(_cfg.LaunchDelaySeconds), _cts.Token);
                }
                catch (OperationCanceledException) { Log("Cancelled."); allOk = false; break; }
                catch (Exception ex)
                {
                    Log($"{todo[i].DisplayName}: {ex.Message}"); allOk = false;
                    // Still down after all those tries: ask once for each of the rest instead of piling on.
                    if (ex is LauncherException { Transient: true }) serversOk = false;
                }
            }
        }
        finally
        {
            SetBusy(false);
        }
        return allOk;
    }

    /// <summary>Updates the main game folder plus any other folders characters use (e.g. Lamannia).</summary>
    async Task<bool> UpdateGameAsync(IEnumerable<string>? dirs = null)
    {
        if (_cts != null) { Log("Busy; wait or press Stop."); return false; }
        var list = (dirs ?? _cfg.Characters.Select(_launcher.GameDirFor).Prepend(_cfg.GameDirectory))
            .Where(d => !string.IsNullOrWhiteSpace(d)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (list.Count == 0) { Log("Set your DDO game folder in Settings first."); return false; }
        if (WindowTools.CountClients() > 0) { Log("Close all DDO game windows before updating."); return false; }

        _cts = new CancellationTokenSource();
        SetBusy(true);
        try
        {
            foreach (var dir in list)
                if (!await _patcher.PatchAsync(dir, _cts.Token)) return false;
            return true;
        }
        catch (OperationCanceledException) { Log("Update cancelled."); return false; }
        catch (Exception ex) { Log($"Update failed: {ex.Message}"); return false; }
        finally
        {
            SetStatus("");
            SetBusy(false);
        }
    }

    /// <summary>Reads DDO's official launcher news feed and updates the bonus pill. Quiet if it can't be reached.</summary>
    async Task RefreshBonusesAsync()
    {
        if (!_cfg.ShowBonusDays) { _bonus.SetBonuses(new()); UpdateBonusStatus(); return; }
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var url = BonusFeed.FallbackUrl;
            if (!string.IsNullOrWhiteSpace(_cfg.GameDirectory))
            {
                try
                {
                    var svc = await _launcher.GetServicesAsync(_cfg.GameDirectory, cts.Token);
                    if (svc.Remote.TryGetValue("URL.NewsFeed", out var u) && Uri.TryCreate(u, UriKind.Absolute, out _)) url = u;
                }
                catch { }
            }
            var xml = await Gls.GetTextAsync(url, cts.Token);
            var bonuses = BonusFeed.Parse(xml);
            if (!_cfg.ShowBonusDays) return;
            _bonus.SetBonuses(bonuses);
            _bonusErrorLogged = false;
            UpdateBonusStatus();
        }
        catch (Exception ex)
        {
            if (!_bonusErrorLogged) Log($"Couldn't check DDO bonus days right now ({ex.Message}). Will try again later.");
            _bonusErrorLogged = true;
        }
    }

    /// <summary>Status bar note while a bonus runs, and a log line the first time each one is seen running.</summary>
    void UpdateBonusStatus()
    {
        var text = _bonus.ShortText();
        _status.IdleText = text == "" ? "Ready" : "Ready   ·   " + text;
        var now = DateTimeOffset.Now;
        foreach (var b in _bonus.Active)
        {
            if (!_bonusSeen.Add(b.Link + b.Title)) continue;
            var ends = b.End != null ? $", ends {BonusFeed.When(b.EffectiveEnd, now)}" : "";
            Log($"Bonus days: {b.Title}{ends}. {b.Summary}");
        }
    }

    /// <summary>In a short window the log gives up some of its height, so the Party list keeps a few rows. It gets it back when there's room.</summary>
    void SqueezeLog()
    {
        if (_logHeader.Collapsed || WindowState == FormWindowState.Minimized) return;
        int now = _split.Height - _split.SplitterDistance - _split.SplitterWidth, room = Math.Max(100, _split.Height - _split.SplitterWidth - 390);
        if (!_logSqueezed && now <= room) return;
        if (!_logSqueezed) _logOpenHeight = now;
        _logSqueezed = room < _logOpenHeight;
        try { _split.SplitterDistance = Math.Max(_split.Panel1MinSize, _split.Height - _split.SplitterWidth - Math.Min(room, _logOpenHeight)); }
        catch (InvalidOperationException) { }
    }

    /// <summary>Folds the Adventure log down to its header (or opens it again).</summary>
    void SetLogCollapsed(bool collapsed, bool save)
    {
        try
        {
            if (collapsed)
            {
                if (!_logHeader.Collapsed && !_logSqueezed) _logOpenHeight = Math.Max(120, _split.Height - _split.SplitterDistance - _split.SplitterWidth);
                _logWrap.Visible = false;
                _split.SplitterDistance = Math.Max(_split.Panel1MinSize, _split.Height - _split.SplitterWidth - _logHeader.Height);
                _split.IsSplitterFixed = true;
            }
            else
            {
                _split.IsSplitterFixed = false;
                _logWrap.Visible = true;
                _split.SplitterDistance = Math.Max(250, _split.Height - _split.SplitterWidth - _logOpenHeight);
            }
        }
        catch (InvalidOperationException) { }
        _logHeader.Collapsed = collapsed;
        SqueezeLog();
        if (save) { _cfg.LogCollapsed = collapsed; Save(); }
    }

    void SetStatus(string text)
    {
        if (InvokeRequired) { OnUi(() => SetStatus(text)); return; }
        _status.Message = text;
    }

    /// <summary>Saves where each running character's window is right now as its launch spot.</summary>
    void RememberSpots()
    {
        int n = 0;
        foreach (var rc in _cfg.LiveClients())
        {
            var ch = _cfg.FindCharacter(rc.CharacterId);
            if (ch == null) continue;
            var h = WindowTools.FindGameWindow(rc.Pid);
            if (h == IntPtr.Zero) continue;
            var r = WindowTools.VisibleBounds(h);
            if (r.Width < 200 || r.Height < 150) continue;
            ch.Placement = PlacementKind.Custom;
            ch.X = r.X; ch.Y = r.Y; ch.W = r.Width; ch.H = r.Height;
            if (ch.DisplayMode is DisplayMode.GameSetting or DisplayMode.FullScreen) ch.DisplayMode = DisplayMode.Windowed;
            Log($"{ch.DisplayName}: will open at {r.X},{r.Y}, {r.Width}x{r.Height} (windowed).");
            n++;
        }
        if (n > 0 && _cfg.Profiles.Count > 1) Log($"Saved in the window setup '{_cfg.ActiveProfile}'.");
        if (n == 0) { Log("No game windows from Hireling are open. Launch your characters, drag their windows where you want them, then press this again."); return; }
        Save(); RefreshCharacters();
    }

    void ImportDdoMl()
    {
        using var d = new OpenFileDialog { Title = "Find your DDO-ML settings (ddo-ml.xml)", Filter = "DDO-ML settings (ddo-ml.xml)|ddo-ml.xml|XML files (*.xml)|*.xml", FileName = "ddo-ml.xml" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var r = DdoMlImport.Import(d.FileName, _cfg);
            Save(); RefreshAccounts(); RefreshCharacters(); RefreshGroups(); LoadSettingsUi();
            Log($"Imported from DDO-ML: {r.Accounts} new account(s), {r.Characters} new character(s), {r.Parties} new saved part{(r.Parties == 1 ? "y" : "ies")}.");
            foreach (var n in r.Notes) Log("  " + n);
            if (r.PasswordsMissing > 0) Log($"  {r.PasswordsMissing} account(s) had no readable password. Open them on the Accounts tab and type the password.");
            Log("  DDO-ML can stay where it is; Hireling copied what it needs.");
        }
        catch (Exception ex) { Log($"Couldn't import that file: {ex.Message}"); }
    }

    void CloseAll()
    {
        var count = WindowTools.CountClients();
        if (count == 0) { Log("No DDO clients running."); return; }
        if (MessageBox.Show(this, $"Close all {count} DDO game windows?", "Close game windows", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        _closingAllUntil = DateTime.UtcNow.AddMinutes(2);
        Log($"Asked {WindowTools.CloseAllClients()} DDO clients to close.");
    }

    // ---------- Hotkeys and crash relaunch ----------

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _cycler.Register(Handle, quiet: true);
        // Games started before Hireling was (re)opened: keep watching them too.
        foreach (var rc in _cfg.LiveClients().ToList())
        {
            var ch = _cfg.Characters.FirstOrDefault(c => c.Id == rc.CharacterId);
            if (ch == null) continue;
            try { WatchForClose(Process.GetProcessById(rc.Pid), ch); } catch { }
        }
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        _cycler.Unregister();
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WindowCycler.WM_HOTKEY && _cycler.Handle((int)m.WParam)) return;
        base.WndProc(ref m);
    }

    void WatchForClose(Process proc, CharacterEntry ch)
    {
        var started = DateTime.UtcNow;
        try
        {
            proc.EnableRaisingEvents = true;
            proc.Exited += (_, _) =>
            {
                int code;
                try { code = proc.ExitCode; } catch { code = int.MinValue; }
                proc.Dispose();
                OnUi(() => OnGameClosed(ch, code, DateTime.UtcNow - started));
            };
        }
        catch { proc.Dispose(); /* can't watch this one; no relaunch offer */ }
    }

    void OnGameClosed(CharacterEntry ch, int code, TimeSpan ran)
    {
        RefreshInGame();
        bool crashed = code != 0 && code != int.MinValue;
        Log($"{ch.DisplayName}: game closed after {(int)ran.TotalMinutes} min (exit code {(code == int.MinValue ? "unknown" : $"0x{code:X}")}){(crashed ? ", looks like a crash" : "")}.");
        if (DateTime.UtcNow < _closingAllUntil) return;
        if (!_cfg.Characters.Contains(ch)) return;
        if (_cfg.LiveClients().Any(r => r.AccountId == ch.AccountId)) return; // account already back in game
        if (ran < TimeSpan.FromSeconds(45)) { if (crashed) Log($"{ch.DisplayName}: closed right after starting, so not relaunching. Check the log above."); return; }

        switch (_cfg.OnGameClose)
        {
            case GameCloseAction.Nothing: return;
            case GameCloseAction.AskIfCrashed when !crashed: return;
            case GameCloseAction.RelaunchIfCrashed when !crashed: return;
            case GameCloseAction.RelaunchIfCrashed:
                Log($"{ch.DisplayName}: logging back in.");
                _ = RelaunchAsync(ch);
                return;
        }
        var what = crashed ? "closed unexpectedly" : "closed";
        if (MessageBox.Show(this, $"{ch.DisplayName}'s game {what}.\n\nLog {ch.DisplayName} back in?", "Hireling",
                MessageBoxButtons.YesNo, crashed ? MessageBoxIcon.Warning : MessageBoxIcon.Question) == DialogResult.Yes)
            _ = RelaunchAsync(ch);
    }

    async Task RelaunchAsync(CharacterEntry ch)
    {
        for (int i = 0; i < 600 && _cts != null; i++) await Task.Delay(1000); // wait for any launch/update in progress
        await LaunchManyAsync(new[] { ch });
    }

    // ---------- Characters ----------

    CharacterEntry? Highlighted() => _chars.SelectedItems.Count > 0 ? (CharacterEntry)_chars.SelectedItems[0].Tag! : null;

    void RefreshCharacters()
    {
        // One tick per account, also when a saved party or an edited character put two on the same one. The first in the list wins, as at launch.
        var one = TickedList().DistinctBy(c => c.AccountId).Select(c => c.Id).ToHashSet();
        _ticked.IntersectWith(one);
        var selId = Highlighted()?.Id;
        var filter = _filter.Text.Trim();
        _refreshingList = true;
        _chars.BeginUpdate();
        _chars.Items.Clear();
        foreach (var c in _cfg.Characters)
        {
            var acct = _cfg.FindAccount(c.AccountId)?.Username ?? "(missing)";
            if (filter != "" && !RosterSearch.Matches(c, acct, ServerOf(c), filter)) continue;
            var title = c.WindowTitle != "" ? c.WindowTitle : $"DDO - {(c.Name != "" ? c.Name : acct)}";
            var mode = c.DisplayMode switch
            {
                DisplayMode.Windowed => c.WindowSize != "" ? $"Windowed {c.WindowSize}" : "Windowed",
                DisplayMode.FullScreenWindowed => "Fullscreen windowed",
                DisplayMode.FullScreen => "Fullscreen",
                _ => "",
            };
            var spot = Placement.Describe(c);
            var window = string.Join("  ·  ", new[] { title, mode, spot }.Where(x => x != ""));
            var firstLine = RosterSearch.NoteLine(c, filter);
            var tags = string.Join("  ·  ", new[] { string.Join(", ", c.Tags), firstLine == "" ? "" : "✎ " + firstLine }.Where(x => x != ""));
            var item = new ListViewItem(new[] { c.DisplayName, acct, c.Server == "" ? "(default)" : c.Server, "", tags, window }) { Tag = c, ToolTipText = c.Notes, Checked = _ticked.Contains(c.Id), Selected = c.Id == selId };
            _chars.Items.Add(item);
        }
        _chars.EndUpdate();
        _refreshingList = false;
        int shown = _chars.Items.Count, hidden = _ticked.Count(id => !_chars.Items.Cast<ListViewItem>().Any(i => ((CharacterEntry)i.Tag!).Id == id));
        _filterCount.Text = $"{shown} of {_cfg.Characters.Count}";
        _tips.SetToolTip(_filterCount, hidden == 0 ? "" : $"{hidden} ticked character{(hidden == 1 ? " is" : "s are")} hidden by the search, and still in the launch.");
        _filterCount.Visible = _filterClear.Visible = filter != "";
        _chars.EmptyText = filter != "" && _cfg.Characters.Count > 0
            ? $"No characters match \"{filter}\"."
            : "No characters yet.\nAdd your DDO logins on the Accounts tab, then press Add character below.";
        RefreshInGame();
        UpdateButtons();
    }

    void EditCharacter(CharacterEntry? existing)
    {
        if (_cfg.Accounts.Count == 0) { Log("Add an account on the Accounts tab first."); return; }
        var c = existing ?? new CharacterEntry();
        using var d = new CharacterDialog(c, _cfg, _servers);
        if (d.ShowDialog(this) != DialogResult.OK) return;
        if (existing == null) _cfg.Characters.Add(c);
        Save(); RefreshCharacters();
    }

    void RemoveCharacter()
    {
        if (Highlighted() is not { } c) return;
        if (MessageBox.Show(this, $"Remove {c.DisplayName}?", "Remove", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
        _cfg.Characters.Remove(c);
        _ticked.Remove(c.Id);
        _cfg.Timers.RemoveAll(t => t.CharacterId == c.Id);
        foreach (var g in _cfg.Groups) g.CharacterIds.Remove(c.Id);
        Save(); RefreshCharacters(); RefreshTimers();
    }

    void MoveCharacter(int delta)
    {
        if (Highlighted() is not { } c) return;
        // The next one you can see: with a filter on, hidden characters in between are skipped.
        var row = _chars.SelectedItems[0].Index + delta;
        if (row < 0 || row >= _chars.Items.Count) return;
        var j = _cfg.Characters.IndexOf((CharacterEntry)_chars.Items[row].Tag!);
        _cfg.Characters.Remove(c);
        _cfg.Characters.Insert(j, c);
        Save(); RefreshCharacters();
        if (_chars.SelectedItems.Count > 0) _chars.EnsureVisible(_chars.SelectedItems[0].Index);
    }

    // ---------- Groups ----------

    void RefreshGroups(string? select = null)
    {
        var cur = select ?? (_groups.SelectedItem as LaunchGroup)?.Name;
        _groups.Items.Clear();
        foreach (var g in _cfg.Groups) _groups.Items.Add(g);
        var idx = _cfg.Groups.FindIndex(g => g.Name == cur);
        _groups.SelectedIndex = idx >= 0 ? idx : (_groups.Items.Count > 0 ? 0 : -1);
    }

    void CheckGroupMembers()
    {
        if (_groups.SelectedItem is not LaunchGroup g) return;
        _ticked.Clear();
        foreach (var id in g.CharacterIds) _ticked.Add(id);
        RefreshCharacters();
    }

    void SaveGroup()
    {
        var ids = TickedList().Select(c => c.Id).ToList();
        if (ids.Count == 0) { Log("Tick the characters for the party first."); return; }
        using var p = new TextPrompt("Save party", "Party name", (_groups.SelectedItem as LaunchGroup)?.Name ?? "");
        if (p.ShowDialog(this) != DialogResult.OK) return;
        var g = _cfg.Groups.FirstOrDefault(x => x.Name.Equals(p.Value, StringComparison.OrdinalIgnoreCase));
        if (g == null) { g = new LaunchGroup { Name = p.Value }; _cfg.Groups.Add(g); }
        g.CharacterIds = ids;
        Save(); RefreshGroups(g.Name);
        Log($"Saved party '{g.Name}' ({ids.Count} characters).");
    }

    void DeleteGroup()
    {
        if (_groups.SelectedItem is not LaunchGroup g) return;
        if (MessageBox.Show(this, $"Delete party '{g.Name}'? (The characters stay.)", "Delete party", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
        _cfg.Groups.Remove(g); Save(); RefreshGroups();
    }

    // ---------- Accounts ----------

    void RefreshAccounts()
    {
        _accounts.Items.Clear();
        foreach (var a in _cfg.Accounts)
            _accounts.Items.Add(new ListViewItem(new[] { a.Username, a.Subscription == "" ? "Automatic" : (a.SubscriptionLabel != "" ? a.SubscriptionLabel : a.Subscription), a.HasPassword ? "saved" : "missing" }) { Tag = a });
    }

    void EditAccount(Account? existing)
    {
        var a = existing ?? new Account();
        using var d = new AccountDialog(a, (u, p, ct) => _launcher.TestLoginAsync(u, p, _cfg.GameDirectory, ct));
        if (d.ShowDialog(this) != DialogResult.OK) return;
        if (existing == null) _cfg.Accounts.Add(a);
        Save(); RefreshAccounts(); RefreshCharacters();
    }

    void RemoveAccount()
    {
        if (_accounts.SelectedItems.Count == 0) return;
        var a = (Account)_accounts.SelectedItems[0].Tag!;
        var uses = _cfg.Characters.Count(c => c.AccountId == a.Id);
        if (MessageBox.Show(this, $"Remove account '{a.Username}'{(uses > 0 ? $" and its {uses} character entries" : "")}?", "Remove account", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
        _cfg.Accounts.Remove(a);
        var gone = _cfg.Characters.Where(c => c.AccountId == a.Id).Select(c => c.Id).ToHashSet();
        _cfg.Characters.RemoveAll(c => gone.Contains(c.Id));
        _cfg.Timers.RemoveAll(t => gone.Contains(t.CharacterId));
        foreach (var g in _cfg.Groups) g.CharacterIds.RemoveAll(gone.Contains);
        Save(); RefreshAccounts(); RefreshCharacters(); RefreshTimers();
    }

    // ---------- Settings ----------

    bool _loadingSettings;

    void LoadSettingsUi()
    {
        _loadingSettings = true;
        _gameDir.Text = _cfg.GameDirectory;
        _defaultServer.Text = _cfg.DefaultServer;
        _x64.Checked = _cfg.Prefer64Bit;
        _rename.Checked = _cfg.RenameWindows;
        _updateFirst.Checked = _cfg.UpdateBeforeLaunch;
        _highRes.Checked = _cfg.PatchHighRes;
        _bonusDays.Checked = _cfg.ShowBonusDays;
        _trayBox.Checked = _cfg.MinimizeToTray;
        _closeTrayBox.Checked = _cfg.CloseToTray;
        _updatesBox.Checked = _cfg.CheckForUpdates;
        _updateRepo.Text = _cfg.UpdateRepo;
        _raidsOnline.Checked = _cfg.FindRaidsOnline;
        _raidsInGame.Checked = _cfg.FindRaidsInGame;
        _delay.Value = Math.Clamp(_cfg.LaunchDelaySeconds, 0, 120);
        _language.Text = _cfg.Language;
        _cycleKey.SelectedItem = HotkeyChoice.Find(_cfg.CycleHotkey);
        _jumpKeys.Checked = _cfg.JumpHotkeys;
        _raidKey.SelectedItem = HotkeyChoice.FindLogRaid(_cfg.RaidLogHotkey);
        _onClose.SelectedIndex = Math.Max(0, Array.FindIndex(CloseChoices, c => c.Value == _cfg.OnGameClose));
        _themes.Show(_cfg.Theme);
        Theme.Use(_cfg.Theme);
        _loadingSettings = false;
    }

    void SaveSettings()
    {
        if (_loadingSettings) return;
        var dirChanged = !string.Equals(_cfg.GameDirectory, _gameDir.Text.Trim(), StringComparison.OrdinalIgnoreCase);
        _cfg.GameDirectory = _gameDir.Text.Trim();
        var serverChanged = _cfg.DefaultServer != _defaultServer.Text.Trim();
        _cfg.DefaultServer = _defaultServer.Text.Trim();
        _cfg.Prefer64Bit = _x64.Checked;
        _cfg.RenameWindows = _rename.Checked;
        _cfg.UpdateBeforeLaunch = _updateFirst.Checked;
        _cfg.PatchHighRes = _highRes.Checked;
        _cfg.ShowBonusDays = _bonusDays.Checked;
        _cfg.MinimizeToTray = _trayBox.Checked;
        _cfg.CloseToTray = _closeTrayBox.Checked;
        _cfg.CheckForUpdates = _updatesBox.Checked;
        _cfg.UpdateRepo = _updateRepo.Text.Trim();
        _cfg.FindRaidsOnline = _raidsOnline.Checked;
        _cfg.FindRaidsInGame = _raidsInGame.Checked;
        _cfg.LaunchDelaySeconds = (int)_delay.Value;
        _cfg.Language = _language.Text.Trim() == "" ? "English" : _language.Text.Trim();
        if (_cycleKey.SelectedItem is HotkeyChoice hk) _cfg.CycleHotkey = hk.Label;
        _cfg.JumpHotkeys = _jumpKeys.Checked;
        if (_raidKey.SelectedItem is HotkeyChoice rk) _cfg.RaidLogHotkey = rk.Key == Keys.None ? "" : rk.Label;
        if (_onClose.SelectedIndex >= 0) _cfg.OnGameClose = CloseChoices[_onClose.SelectedIndex].Value;
        Save();
        if (dirChanged) DdoLayout.UseGameFolder(_cfg.GameDirectory);
        if (dirChanged && _cfg.GameDirectory != "") _ = LoadServersAsync(refresh: true);
        if (serverChanged) RefreshCharacters();   // the default server shows in the list
    }

    void Save()
    {
        _redactor.Note(_cfg);
        try { ConfigStore.Save(_cfg); }
        catch (Exception ex) { Log($"Couldn't save settings: {ex.Message}"); }
    }

    /// <summary>Runs this on the window's thread, or not at all if the window is closing.</summary>
    void OnUi(Action a)
    {
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        try { BeginInvoke(a); }
        catch (InvalidOperationException) { }   // it closed in between (ObjectDisposedException is one of these too)
    }

    const int LogMax = 60_000, LogKeep = 40_000;

    void Log(string msg)
    {
        if (InvokeRequired) { OnUi(() => Log(msg)); return; }
        if (_log.IsDisposed) return;
        _redactor.Note(_cfg);
        if (_log.TextLength > LogMax)
        {
            // Left in the tray for days: drop the oldest lines.
            var text = _log.Text;
            int cut = text.IndexOf('\n', text.Length - LogKeep);
            _log.Text = text[(cut + 1)..];
        }
        _log.AppendText($"[{DateTime.Now:HH:mm:ss}] {msg}{Environment.NewLine}");
    }
}
