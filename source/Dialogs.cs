namespace DDOLauncher;

static class Ui
{
    public static Label Lbl(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 3, 3) };
    static readonly ToolTip Tips = new() { InitialDelay = 300 };

    public static RoundButton Btn(string text, EventHandler onClick, bool primary = false, string? glyph = null, bool quiet = false)
    {
        var b = new RoundButton { Text = text, Primary = primary, Glyph = glyph, Quiet = quiet };
        b.Click += onClick;
        return b;
    }

    /// <summary>Small square button with just an icon; the tooltip says what it does.</summary>
    public static RoundButton IconBtn(string glyph, string tip, EventHandler onClick)
    {
        var b = new RoundButton { Text = "", Glyph = glyph, Quiet = true, AccessibleName = tip };
        Tips.SetToolTip(b, tip);
        b.Click += onClick;
        return b;
    }

    /// <summary>A column of section cards that fills the width of a scrolling page.</summary>
    public static TableLayoutPanel Stack()
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Padding = new Padding(0, 4, 6, 8) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return t;
    }

    /// <summary>A rounded card with a gold title, holding <paramref name="content"/>.</summary>
    public static Card Section(string title, string glyph, Control content)
    {
        var card = new Card
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top,
            Padding = new Padding(18, 10, 18, 14), Margin = new Padding(0, 0, 0, 12),
        };
        content.Dock = DockStyle.Top;
        card.Controls.Add(content);
        card.Controls.Add(new SectionTitle(title, glyph));
        return card;
    }

    /// <summary>Label / control / extra grid whose label column is the same width in every card, so they line up.</summary>
    public static TableLayoutPanel FormGrid(int labelWidth = 200)
    {
        var t = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Padding = new Padding(0, 6, 0, 0), Margin = Padding.Empty };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, labelWidth));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        return t;
    }
    public static TableLayoutPanel Grid(int cols)
    {
        var t = new TableLayoutPanel { ColumnCount = cols, Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (int i = 1; i < cols; i++) t.ColumnStyles.Add(new ColumnStyle(i == 1 ? SizeType.Percent : SizeType.AutoSize, 100));
        return t;
    }
    public static FlowLayoutPanel OkCancel(Form f, Func<bool> onOk)
    {
        var ok = new RoundButton { Text = "Save", Primary = true, MinimumSize = new Size(96, 34) };
        var cancel = new RoundButton { Text = "Cancel", MinimumSize = new Size(96, 34), DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) => { if (onOk()) { f.DialogResult = DialogResult.OK; f.Close(); } };
        f.AcceptButton = ok; f.CancelButton = cancel;
        var p = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(10) };
        p.Controls.Add(cancel); p.Controls.Add(ok);
        return p;
    }
    public static void SetupDialog(Form f, string title, int width)
    {
        f.Text = title; f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MaximizeBox = false; f.MinimizeBox = false;
        f.StartPosition = FormStartPosition.CenterParent; f.AutoSize = true; f.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        f.MinimumSize = new Size(width, 0);
        Theme.DarkTitleBar(f);
        f.Load += (_, _) => Theme.Apply(f);
    }
}

sealed class AccountDialog : Form
{
    readonly TextBox _user = new() { Dock = DockStyle.Fill };
    readonly TextBox _pass = new() { Dock = DockStyle.Fill, UseSystemPasswordChar = true };
    readonly ComboBox _sub = new DarkComboBox() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(420, 0) };
    readonly Account _account;
    readonly Func<string, string, CancellationToken, Task<List<Subscription>>> _testLogin;

    sealed record SubItem(string Name, string Label) { public override string ToString() => Label; }

    public AccountDialog(Account account, Func<string, string, CancellationToken, Task<List<Subscription>>> testLogin)
    {
        _account = account; _testLogin = testLogin;
        Ui.SetupDialog(this, account.Username == "" ? "Add account" : "Edit account", 480);

        var g = Ui.Grid(3);
        var userField = Card.Field(_user); var passField = Card.Field(_pass);
        g.Controls.Add(Ui.Lbl("Login name"), 0, 0); g.Controls.Add(userField, 1, 0); g.SetColumnSpan(userField, 2);
        g.Controls.Add(Ui.Lbl("Password"), 0, 1); g.Controls.Add(passField, 1, 1); g.SetColumnSpan(passField, 2);
        g.Controls.Add(Ui.Lbl("Subscription"), 0, 2); g.Controls.Add(_sub, 1, 2);
        g.Controls.Add(Ui.Btn("Check login", async (_, _) => await CheckAsync(), glyph: Icons.Lock), 2, 2);
        g.Controls.Add(_status, 1, 3); g.SetColumnSpan(_status, 2);

        _user.Text = account.Username;
        if (account.HasPassword) _pass.PlaceholderText = "(saved - leave blank to keep)";
        _sub.Items.Add(new SubItem("", "Automatic (first DDO subscription)"));
        if (account.Subscription != "") _sub.Items.Add(new SubItem(account.Subscription, account.SubscriptionLabel == "" ? account.Subscription : account.SubscriptionLabel));
        _sub.SelectedIndex = _sub.Items.Count - 1;
        _status.Text = "Your password is encrypted with your Windows login and is only ever sent to DDO's own login server (over HTTPS).";
        _status.Tag = "muted";

        Controls.Add(g);
        Controls.Add(Ui.OkCancel(this, Save));
    }

    string Password => _pass.Text != "" ? _pass.Text : (_account.HasPassword ? _account.GetPassword() : "");

    async Task CheckAsync()
    {
        if (_user.Text.Trim() == "" || Password == "") { _status.Text = "Enter a login name and password first."; return; }
        _status.Text = "Logging in...";
        UseWaitCursor = true;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var subs = await _testLogin(_user.Text.Trim(), Password, cts.Token);
            var keep = (_sub.SelectedItem as SubItem)?.Name ?? "";
            _sub.Items.Clear();
            _sub.Items.Add(new SubItem("", "Automatic (first DDO subscription)"));
            foreach (var s in subs) _sub.Items.Add(new SubItem(s.Name, s.Label));
            _sub.SelectedIndex = Math.Max(0, _sub.Items.Cast<SubItem>().ToList().FindIndex(i => i.Name == keep));
            _status.Text = subs.Count switch
            {
                0 => "Login worked, but this account has no DDO subscription.",
                1 => "Login worked. One DDO subscription found.",
                _ => $"Login worked. {subs.Count} DDO subscriptions found: pick the one you play.",
            };
        }
        catch (Exception ex) { _status.Text = ex.Message; }
        finally { UseWaitCursor = false; }
    }

    bool Save()
    {
        if (_user.Text.Trim() == "") { _status.Text = "Login name is required."; return false; }
        if (Password == "") { _status.Text = "Password is required."; return false; }
        _account.Username = _user.Text.Trim();
        if (_pass.Text != "") _account.SetPassword(_pass.Text);
        var sel = _sub.SelectedItem as SubItem;
        _account.Subscription = sel?.Name ?? "";
        _account.SubscriptionLabel = sel?.Name == "" ? "" : sel?.Label ?? "";
        return true;
    }
}

sealed class CharacterDialog : Form
{
    readonly TextBox _name = new() { Dock = DockStyle.Fill, PlaceholderText = "blank = stop at character select" };
    readonly ComboBox _account = new DarkComboBox() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ComboBox _server = new DarkComboBox() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown };
    readonly TextBox _title = new() { Dock = DockStyle.Fill, PlaceholderText = "blank = \"DDO - <character>\"" };
    readonly TextBox _prefs = new() { Dock = DockStyle.Fill, PlaceholderText = "advanced, optional: this character's own UserPreferences file" };
    readonly TextBox _dir = new() { Dock = DockStyle.Fill, PlaceholderText = "optional: other game folder (e.g. Lamannia)" };
    readonly ComboBox _mode = new DarkComboBox() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ComboBox _spot = new DarkComboBox() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ComboBox _monitor = new DarkComboBox() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly PlacementPreview _preview = new() { Dock = DockStyle.Fill, Margin = new Padding(3, 4, 3, 4) };
    readonly Label _spotNote = new() { AutoSize = true, Tag = "muted", MaximumSize = new Size(460, 0) };
    readonly TextBox _size = new() { Dock = DockStyle.Fill, PlaceholderText = "e.g. 1600x900 (windowed only; blank = keep)" };
    readonly TextBox _tags = new() { Dock = DockStyle.Fill, PlaceholderText = "optional, e.g. raid ready, needs TR (comma between)" };
    static readonly (DisplayMode Mode, string Label)[] Modes =
    {
        (DisplayMode.GameSetting, "Use my game setting"),
        (DisplayMode.Windowed, "Windowed"),
        (DisplayMode.FullScreenWindowed, "Fullscreen windowed (borderless)"),
        (DisplayMode.FullScreen, "Fullscreen"),
    };
    readonly TextBox _notes = new() { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, PlaceholderText = "optional: role, build, crafting, anything" };
    readonly Label _err = new() { AutoSize = true };
    readonly FoldHeader _windowPart = new("Window"), _advancedPart = new("Advanced");
    readonly CharacterEntry _ch;

    public CharacterDialog(CharacterEntry ch, AppConfig cfg, IEnumerable<string> servers)
    {
        _ch = ch;
        Ui.SetupDialog(this, ch.Name == "" && ch.AccountId == "" ? "Add character" : "Edit character", 560);
        var g = Ui.Grid(3);
        int r = 0;
        List<Control>? folded = null;   // what belongs to the part that's being filled in
        void Put(Control c, int column, int span = 1)
        {
            g.Controls.Add(c, column, r);
            if (span > 1) g.SetColumnSpan(c, span);
            if (folded != null) { c.Visible = false; folded.Add(c); }
        }
        void Row(string label, Control c, Control? extra = null)
        {
            if (c is TextBox) c = Card.Field(c);
            var l = Ui.Lbl(label); l.MinimumSize = new Size(Theme.Body.Height * 6, 0);   // so opening a part doesn't shift the fields
            Put(l, 0); Put(c, 1, extra == null ? 2 : 1);
            if (extra != null) Put(extra, 2);
            r++;
        }
        void Fold(FoldHeader head)
        {
            folded = null;
            Put(head, 0, 3); r++;
            var mine = folded = new List<Control>();
            head.Toggled += open => { SuspendLayout(); g.SuspendLayout(); foreach (var c in mine) c.Visible = open; g.ResumeLayout(); ResumeLayout(); };
        }
        Row("Character", _name);
        Row("Account", _account);
        Row("Server", _server);
        Row("Tags", _tags);
        var notes = Card.Field(_notes); notes.Height = 74;
        Row("Notes", notes);
        Fold(_windowPart);
        Row("Window mode", _mode);
        Row("Window size", _size);
        Row("Window spot", _spot);
        Row("Monitor", _monitor);
        Put(_preview, 1, 2); r++;
        Put(_spotNote, 1, 2); r++;
        Fold(_advancedPart);
        Row("Window title", _title);
        Row("Preferences file", _prefs, Ui.Btn("Browse...", (_, _) =>
        {
            using var d = new OpenFileDialog { Filter = "Preferences (*.ini)|*.ini|All files|*.*", CheckFileExists = false };
            var docs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Dungeons and Dragons Online");
            if (Directory.Exists(docs)) d.InitialDirectory = docs;
            if (d.ShowDialog(this) == DialogResult.OK) _prefs.Text = d.FileName;
        }));
        Row("Game folder", _dir, Ui.Btn("Browse...", (_, _) =>
        {
            using var d = new FolderBrowserDialog();
            if (d.ShowDialog(this) == DialogResult.OK) _dir.Text = d.SelectedPath;
        }));
        folded = null;
        Put(_err, 0, 3);

        foreach (var a in cfg.Accounts) _account.Items.Add(a);
        _account.SelectedItem = cfg.FindAccount(ch.AccountId) ?? cfg.Accounts.FirstOrDefault();
        _server.Items.Add("(default)");
        foreach (var s in servers) _server.Items.Add(s);
        _server.Text = ch.Server == "" ? "(default)" : ch.Server;

        foreach (var m in Modes) _mode.Items.Add(m.Label);
        _mode.SelectedIndex = Math.Max(0, Array.FindIndex(Modes, m => m.Mode == ch.DisplayMode));
        _size.Text = ch.WindowSize;
        foreach (var k in Placement.Kinds) _spot.Items.Add(k.Label);
        _spot.SelectedIndex = Math.Max(0, Array.FindIndex(Placement.Kinds, k => k.Kind == ch.Placement));
        var mons = Placement.Monitors();
        for (int i = 0; i < mons.Length; i++) _monitor.Items.Add(Placement.MonitorLabel(i, mons[i]));
        if (_monitor.Items.Count > 0) _monitor.SelectedIndex = Math.Min(Placement.MonitorOf(ch), _monitor.Items.Count - 1);

        void Sync()
        {
            var mode = Modes[Math.Max(0, _mode.SelectedIndex)].Mode;
            var kind = Placement.Kinds[Math.Max(0, _spot.SelectedIndex)].Kind;
            _size.Enabled = mode == DisplayMode.Windowed && kind == PlacementKind.None;
            _spot.Enabled = mode != DisplayMode.FullScreen;
            _monitor.Enabled = _spot.Enabled && kind is not (PlacementKind.None or PlacementKind.Custom);
            var custom = new Rectangle(_ch.X, _ch.Y, _ch.W, _ch.H);
            _preview.Target = !_spot.Enabled ? null
                : mode == DisplayMode.FullScreenWindowed && kind is not (PlacementKind.None or PlacementKind.Custom)
                    ? mons.ElementAtOrDefault(Math.Max(0, _monitor.SelectedIndex))?.Bounds
                    : Placement.Target(kind, Math.Max(0, _monitor.SelectedIndex), custom);
            _preview.Invalidate();
            var spot = kind == PlacementKind.None ? "" : _spot.Text + (_monitor.Enabled && mons.Length > 1 ? $", monitor {_monitor.SelectedIndex + 1}" : "");
            _windowPart.Summary = string.Join(", ", new[] { mode == DisplayMode.GameSetting ? "" : Modes[_mode.SelectedIndex].Label, _spot.Enabled ? spot : "" }.Where(x => x != "")) is { Length: > 0 } w ? w : "size and place on screen";
            _spotNote.Text = mode switch
            {
                DisplayMode.FullScreen => "Fullscreen windows can't be moved. Pick Windowed or Fullscreen windowed to choose a spot.",
                DisplayMode.FullScreenWindowed => "Fullscreen windowed: the game fills the chosen monitor.",
                _ when kind == PlacementKind.Custom && _ch.W == 0 => "No spot remembered yet. Launch the character, drag its window where you want it, then press \"Remember window spots\" on the Party tab.",
                _ when kind == PlacementKind.Custom => $"Remembered spot: {_ch.X},{_ch.Y}, {_ch.W}x{_ch.H}.",
                _ when mode == DisplayMode.GameSetting && kind != PlacementKind.None => "Works when the game runs windowed. Set Window mode to Windowed to be sure.",
                _ => "",
            };
        }
        _mode.SelectedIndexChanged += (_, _) => Sync();
        _spot.SelectedIndexChanged += (_, _) => Sync();
        _monitor.SelectedIndexChanged += (_, _) => Sync();
        Sync();
        _notes.Text = ch.Notes.ReplaceLineEndings();
        _name.Text = ch.Name; _tags.Text = string.Join(", ", ch.Tags); _title.Text = ch.WindowTitle; _prefs.Text = ch.PrefsFile; _dir.Text = ch.GameDirectory;
        var set = new[] { (_title, "window title"), (_prefs, "preferences file"), (_dir, "game folder") };
        _advancedPart.Summary = set.Any(x => x.Item1.Text != "") ? "own " + string.Join(", ", set.Where(x => x.Item1.Text != "").Select(x => x.Item2)) : "window title, preferences file, game folder";
        Controls.Add(g);
        Controls.Add(Ui.OkCancel(this, Save));
    }

    bool Save()
    {
        _err.ForeColor = Theme.Error;
        if (_account.SelectedItem is not Account a) { _err.Text = "Add an account first (Accounts tab)."; return false; }
        if (_name.Text.Trim().Contains(' ')) { _err.Text = "DDO character names have no spaces."; return false; }
        var size = _size.Text.Trim();
        if (size != "" && !System.Text.RegularExpressions.Regex.IsMatch(size, @"^\d{3,5}\s*[xX]\s*\d{3,5}$")) { _windowPart.Open = true; _err.Text = "Window size looks like 1600x900."; return false; }
        _ch.DisplayMode = Modes[Math.Max(0, _mode.SelectedIndex)].Mode;
        _ch.Placement = Placement.Kinds[Math.Max(0, _spot.SelectedIndex)].Kind;
        _ch.Monitor = Math.Max(0, _monitor.SelectedIndex);
        _ch.MonitorArea = Placement.Area(_ch.Monitor);
        _ch.WindowSize = size;
        _ch.Name = _name.Text.Trim();
        _ch.AccountId = a.Id;
        _ch.Server = _server.Text.Trim() is "(default)" or "" ? "" : _server.Text.Trim();
        _ch.WindowTitle = _title.Text.Trim();
        _ch.PrefsFile = _prefs.Text.Trim();
        _ch.GameDirectory = _dir.Text.Trim();
        _ch.Notes = _notes.Text.Trim();
        _ch.Tags = _tags.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return true;
    }
}

sealed class TextPrompt : Form
{
    readonly TextBox _box = new() { Dock = DockStyle.Fill };
    public string Value => _box.Text.Trim();
    public TextPrompt(string title, string label, string initial = "")
    {
        Ui.SetupDialog(this, title, 380);
        var g = Ui.Grid(2);
        g.Controls.Add(Ui.Lbl(label), 0, 0); g.Controls.Add(Card.Field(_box), 1, 0);
        _box.Text = initial;
        Controls.Add(g);
        Controls.Add(Ui.OkCancel(this, () => Value != ""));
    }
}

/// <summary>Asks whether saved passwords go into an export. Leaving them out is the default.</summary>
sealed class ExportDialog : Form
{
    readonly DarkCheckBox _strip = new() { Text = "Leave out saved passwords (recommended)", Checked = true };
    public bool WithoutPasswords => _strip.Checked;

    public ExportDialog()
    {
        Ui.SetupDialog(this, "Export settings", 480);
        var g = new TableLayoutPanel { ColumnCount = 1, Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(12) };
        Label Text(string s) => new() { Text = s, AutoSize = true, MaximumSize = new Size(440, 0), Tag = "muted", Margin = new Padding(3, 2, 3, 8) };
        g.Controls.Add(Text("Saves your accounts, characters, notes, parties, window setups, timers and settings to a file. The raid history isn't included."));
        g.Controls.Add(_strip);
        g.Controls.Add(Text("Login names and character notes are always in the file, so only share it with people you trust. Passwords, if you include them, stay encrypted and only work on this PC with your Windows login."));
        Controls.Add(g);
        Controls.Add(Ui.OkCancel(this, () => true));
        if (AcceptButton is RoundButton ok) ok.Text = "Export...";
    }
}

/// <summary>Start or change a countdown: which character, what for, and how long.</summary>
sealed class TimerDialog : Form
{
    readonly ComboBox _char = new DarkComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly DarkComboBox _name = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly NumericUpDown _d = new() { Minimum = 0, Maximum = 30, Width = 56 };
    readonly NumericUpDown _h = new() { Minimum = 0, Maximum = 23, Width = 56 };
    readonly NumericUpDown _m = new() { Minimum = 0, Maximum = 59, Width = 56 };
    readonly Label _err = new() { AutoSize = true, ForeColor = Theme.Error };
    readonly Label _find = new() { AutoSize = true, Tag = "muted", Font = Theme.Note, Margin = new Padding(3, 0, 3, 2) };
    readonly AppConfig _cfg;
    readonly List<CharacterEntry> _chars;

    /// <summary>Built-in suggestions; the lengths you actually use are remembered and win.
    /// The raid length is a starting guess: check the time left in game and adjust it once.</summary>
    static readonly Dictionary<string, int> Defaults = new()
    {
        ["Raid timer"] = RaidLockout,
        ["Daily reward"] = 24 * 60,
    };

    /// <summary>Every raid locks you out for 2 days 18 hours after you take the end reward (DDO wiki, "Raid", Dec 2026).</summary>
    internal const int RaidLockout = (2 * 24 + 18) * 60;

    /// <summary>All raids listed on the DDO wiki "Raid" page, Dec 2026. Heroic Tempest's Spine is left out: it has no timer.</summary>
    internal static readonly string[] Raids =
    {
        "A Vision of Destruction", "Ascension Chamber", "Caught in the Web", "Defiler of the Just", "Den of Vipers",
        "Fire on Thunder Peak", "Fire Over Morgrave", "Hound of Xoriat", "Hunt or Be Hunted", "Killing Time",
        "Legendary Hound of Xoriat", "Legendary Lord of Blades", "Legendary Master Artificer", "Legendary Tempest's Spine",
        "Legendary Vision of Destruction", "Old Baba's Hut", "Plane of Night", "Project Nemesis", "Relentless",
        "Riding the Storm Out", "Skeletons in the Closet", "Temple of the Deathwyrm", "Terror of the Demon Lords",
        "The Chronoscope", "The Chronoscope (Legendary)", "The Codex and the Shroud", "The Curse of Strahd",
        "The Dryad and the Demigod", "The Fall of Truth", "The Legendary Shroud", "The Lord of Blades", "The Mark of Death", "The Master Artificer",
        "The Reaver's Fate", "The Shroud", "The Titan Awakes", "The Twilight Forge", "The Vault of Night",
        "Threats Old and New", "Too Hot to Handle", "Tower of Despair", "Zawabi's Revenge",
    };

    /// <summary>Every raid A to Z (ignoring "The").</summary>
    public static IEnumerable<string> AllRaids() => Raids.OrderBy(SortKey, StringComparer.OrdinalIgnoreCase);

    static string SortKey(string s) => s.StartsWith("The ") ? s[4..] : s.StartsWith("A ") ? s[2..] : s;

    public string CharacterId => _chars.ElementAtOrDefault(_char.SelectedIndex)?.Id ?? "";
    public string TimerName => _name.Text.Trim();
    public int Minutes => (int)(_d.Value * 24 * 60 + _h.Value * 60 + _m.Value);

    public TimerDialog(AppConfig cfg, string? characterId, string name = "", int minutes = 0)
    {
        _cfg = cfg;
        _chars = cfg.Characters.ToList();
        Ui.SetupDialog(this, "Timer", 480);
        var g = Ui.Grid(2);
        g.Controls.Add(Ui.Lbl("Character"), 0, 0); g.Controls.Add(_char, 1, 0);
        g.Controls.Add(Ui.Lbl("Raid"), 0, 1); g.Controls.Add(_name, 1, 1);
        var len = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        foreach (var (box, unit) in new[] { (_d, "days"), (_h, "hours"), (_m, "minutes") })
        {
            len.Controls.Add(Card.Field(box, 70));
            len.Controls.Add(new Label { Text = unit, AutoSize = true, Margin = new Padding(2, 9, 10, 0) });
        }
        g.Controls.Add(Ui.Lbl("Time left"), 0, 2); g.Controls.Add(len, 1, 2);
        var note = new Label
        {
            AutoSize = true, MaximumSize = new Size(380, 0), Tag = "muted", Font = Theme.Note, Margin = new Padding(3, 4, 3, 4),
            Text = "Pick from the list, or type part of a raid name to jump to it. A raid locks you out for 2 days 18 hours after you take the end reward; if you start the timer later, enter the time /quest shows. Lengths you change are remembered per name.",
        };
        g.Controls.Add(note, 1, 3);
        g.Controls.Add(_err, 1, 4);
        g.Controls.Add(_find, 1, 5);
        Controls.Add(g);
        Controls.Add(Ui.OkCancel(this, Validate_));
        if (AcceptButton is RoundButton ok) ok.Text = "Start";

        foreach (var c in _chars) _char.Items.Add($"{c.DisplayName}  ({cfg.FindAccount(c.AccountId)?.Username ?? "?"})");
        _char.SelectedIndex = Math.Max(0, _chars.FindIndex(c => c.Id == characterId));
        foreach (var n in AllRaids()) _name.Items.Add(n);
        _name.JumpAsYouType = true;
        _name.MaxDropDownItems = 14;
        _name.SelectedIndexChanged += (_, _) => FillLength();
        // An existing timer keeps its name even if it isn't in the list any more.
        if (name != "" && _name.Items.Cast<string>().All(i => !i.Equals(name, StringComparison.OrdinalIgnoreCase))) _name.Items.Insert(0, name);
        // A new timer starts blank: you pick the raid.
        _name.SelectedIndex = name == "" ? -1 : _name.Items.Cast<string>().ToList().FindIndex(i => i.Equals(name, StringComparison.OrdinalIgnoreCase));
        _name.SearchChanged += (_, _) => _find.Text = _name.SearchText == "" ? "" : "Finding: " + _name.SearchText;
        if (minutes > 0) SetLength(minutes);
    }

    void FillLength()
    {
        var n = _name.Text.Trim();
        var known = _cfg.TimerPresets.FirstOrDefault(p => p.Key.Equals(n, StringComparison.OrdinalIgnoreCase));
        if (known.Key != null) SetLength(known.Value);
        else if (Defaults.TryGetValue(n, out var d)) SetLength(d);
        else if (Raids.Contains(n, StringComparer.OrdinalIgnoreCase)) SetLength(RaidLockout);
    }

    void SetLength(int minutes)
    {
        _d.Value = Math.Min(_d.Maximum, minutes / (24 * 60));
        _h.Value = minutes / 60 % 24;
        _m.Value = minutes % 60;
    }

    bool Validate_()
    {
        if (_chars.Count == 0) { _err.Text = "Add a character on the Party tab first."; return false; }
        if (TimerName == "") { _err.Text = "Pick a raid."; return false; }
        if (Minutes <= 0) { _err.Text = "Set how long it runs."; return false; }
        return true;
    }
}
