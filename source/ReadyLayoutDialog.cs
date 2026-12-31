namespace DDOLauncher;

/// <summary>"Ready-made layouts": pick a style and a screen size, change what you like, and watch the preview.</summary>
sealed class ReadyLayoutDialog : Form
{
    readonly ListBox _styles = new() { Dock = DockStyle.Top, BorderStyle = BorderStyle.None, IntegralHeight = false };
    readonly Label _hint = new() { AutoSize = false, Height = 40, Dock = DockStyle.Fill, Tag = "muted" };
    readonly ComboBox _size = new DarkComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown };
    readonly NumericUpDown _bars = new() { Minimum = 1, Maximum = DdoLayout.MaxBars, Width = 70 };
    readonly NumericUpDown _upright = new() { Minimum = 0, Maximum = ReadyLayouts.MaxUpright, Width = 70 };
    readonly NumericUpDown _chats = new() { Minimum = 0, Maximum = DdoLayout.MaxChats, Width = 70 };
    readonly ComboBox _arr = Pick(), _chatSpot = Pick(), _chatSize = Pick(), _party = Pick();
    readonly DarkCheckBox _central = new() { Text = "Keep near the middle (ultrawide)", Dock = DockStyle.Fill, Height = 28 };
    readonly TextBox _name = new() { Dock = DockStyle.Fill };
    readonly LayoutPreview _preview = new() { Dock = DockStyle.Fill, Empty = "Pick or type a size like 1920x1080." };
    readonly Label _notes = new() { Dock = DockStyle.Fill, AutoSize = false, Tag = "muted" };
    readonly BarArrangement[] _arrangements = LayoutRes.Arrangements.Where(a => a.Value != BarArrangement.KeepMine).Select(a => a.Value).ToArray();
    bool _filling, _nameEdited, _changed;

    public ReadyOptions Options { get; private set; } = new();
    public ReadyResult? Result { get; private set; }
    public string LayoutName => DdoLayout.SafeName(_name.Text);
    public bool OpenInGhost { get; private set; }

    static ComboBox Pick() => new DarkComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };

    public ReadyLayoutDialog(IEnumerable<string> sizes, string currentSize)
    {
        Ui.SetupDialog(this, "Ready-made layouts", 0);

        var g = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty };
        g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        int r = 0;
        void Wide(Control c) { g.Controls.Add(c, 0, r); g.SetColumnSpan(c, 2); r++; }
        void Row(string label, Control c) { g.Controls.Add(Ui.Lbl(label), 0, r); g.Controls.Add(c, 1, r); r++; }
        static Control Number(NumericUpDown n, string note = "")
        {
            var f = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty, WrapContents = false };
            f.Controls.Add(Card.Field(n, 80));
            if (note != "") f.Controls.Add(new Label { Text = note, AutoSize = true, Tag = "muted", Font = Theme.Note, Margin = new Padding(6, 9, 3, 0) });
            return f;
        }
        // The theme sets the row height when the window opens, so the list is sized after that: all styles, no scrolling.
        Load += (_, _) => _styles.Height = _styles.ItemHeight * ReadyLayouts.Styles.Length + 4;
        Wide(_styles); Wide(_hint);
        Row("Screen size", _size);
        Row("Hotbars", Number(_bars, "counting the main bar"));
        Row("Of those, upright", Number(_upright, "beside the others"));
        Row("Bars go", _arr);
        Row("Chat windows", Number(_chats));
        Row("Chat goes", _chatSpot);
        Row("Chat size", _chatSize);
        Row("Party goes", _party);
        Wide(_central);
        Row("Save as", Card.Field(_name));

        var right = new Card { Dock = DockStyle.Fill, Padding = new Padding(6), Fill = Theme.Surface, Margin = new Padding(10, 3, 3, 3) };
        right.Controls.Add(_preview);
        var body = new TableLayoutPanel { ColumnCount = 2, RowCount = 2, Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(10, 10, 10, 0) };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LogicalToDeviceUnits(350)));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LogicalToDeviceUnits(640)));
        body.Controls.Add(g, 0, 0); body.SetRowSpan(g, 2);
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, LogicalToDeviceUnits(84)));
        body.Controls.Add(right, 1, 0);
        _notes.Margin = new Padding(12, 6, 3, 0);
        body.Controls.Add(_notes, 1, 1);
        Controls.Add(body);
        body.MinimumSize = new Size(LogicalToDeviceUnits(350 + 640) + body.Padding.Horizontal, 0);
        MinimumSize = SizeFromClientSize(new Size(body.MinimumSize.Width, 0));

        var foot = Ui.OkCancel(this, () => Finish(ghost: false));
        if (AcceptButton is RoundButton ok) { ok.Text = "Save to DDO"; ok.Glyph = Icons.Save; }
        foot.Controls.Add(Ui.Btn("Fine-tune in ghost view", (_, _) => { if (Finish(ghost: true)) { DialogResult = DialogResult.OK; Close(); } }, glyph: "\uE890"));
        Controls.Add(foot);

        foreach (var s in ReadyLayouts.Styles) _styles.Items.Add(s.Name);
        foreach (var s in sizes) _size.Items.Add(s);
        foreach (var a in _arrangements) _arr.Items.Add(LayoutRes.Arrangements.First(x => x.Value == a).Label);
        foreach (var (_, label) in ReadyLayouts.ChatSpots) _chatSpot.Items.Add(label);
        foreach (var (_, label) in ReadyLayouts.ChatSizes) _chatSize.Items.Add(label);
        foreach (var (_, label) in ReadyLayouts.PartySpots) _party.Items.Add(label);
        _size.Text = currentSize;

        _styles.SelectedIndexChanged += (_, _) => UseStyle();
        _size.TextChanged += (_, _) => SizeChanged_();
        _size.SelectedIndexChanged += (_, _) => SizeChanged_();
        foreach (var n in new[] { _bars, _upright, _chats }) n.ValueChanged += (_, _) => OptionChanged();
        foreach (var c in new[] { _arr, _chatSpot, _chatSize, _party }) c.SelectedIndexChanged += (_, _) => OptionChanged();
        _central.CheckedChanged += (_, _) => SizeChanged_();
        _name.TextChanged += (_, _) => { if (!_filling) _nameEdited = true; };
        // A small window gets the small-window style to begin with.
        _styles.SelectedIndex = LayoutRes.Parse(currentSize) is { Width: <= 1366 } ? ReadyLayouts.Styles.Length - 1 : 0;
    }

    void UseStyle()
    {
        if (_styles.SelectedIndex < 0) return;
        var style = ReadyLayouts.Styles[_styles.SelectedIndex];
        var o = LayoutRes.Parse(_size.Text) is { } s && IsUsable(s) ? style.For(s, _central.Checked && ReadyLayouts.IsWide(s)) : style.Options;
        _changed = false;
        _filling = true;
        _hint.Text = style.Hint;
        _upright.Maximum = ReadyLayouts.MaxUpright;   // Rebuild lowers it to fit the number of bars
        _bars.Value = o.Bars; _upright.Value = o.Upright; _chats.Value = o.Chats;
        _arr.SelectedIndex = Array.IndexOf(_arrangements, o.Arrangement);
        _chatSpot.SelectedIndex = Array.FindIndex(ReadyLayouts.ChatSpots, x => x.Value == o.ChatSpot);
        _chatSize.SelectedIndex = Array.FindIndex(ReadyLayouts.ChatSizes, x => x.Value == o.ChatSize);
        _party.SelectedIndex = Array.FindIndex(ReadyLayouts.PartySpots, x => x.Value == o.Party);
        _filling = false;
        Rebuild();
    }

    static bool IsUsable(Size s) => s is { Width: >= 800 and <= 10000, Height: >= 600 and <= 6000 };

    /// <summary>A new screen size: fit the style to it again, unless you've already changed something yourself.</summary>
    void SizeChanged_()
    {
        if (_filling) return;
        if (_changed) Rebuild(); else UseStyle();
    }

    void OptionChanged()
    {
        if (_filling) return;
        _changed = true;
        Rebuild();
    }

    void Rebuild()
    {
        if (_filling || _styles.SelectedIndex < 0) return;
        var size = LayoutRes.Parse(_size.Text);
        if (size is not { } s || !IsUsable(s))
        {
            Result = null; _preview.Layout = null; _preview.Invalidate();
            _notes.Text = size == null ? "" : "Use a size between 800x600 and 10000x6000.";
            return;
        }
        _central.Enabled = ReadyLayouts.IsWide(s);
        _filling = true;   // lowering the limit can change the number
        _upright.Maximum = Math.Min(ReadyLayouts.MaxUpright, (int)_bars.Value - 1);
        _filling = false;
        _chatSpot.Enabled = _chatSize.Enabled = _chats.Value > 0;
        Options = new ReadyOptions
        {
            Screen = s, Bars = (int)_bars.Value, Upright = (int)_upright.Value, Arrangement = _arrangements[_arr.SelectedIndex],
            Chats = (int)_chats.Value, ChatSpot = ReadyLayouts.ChatSpots[_chatSpot.SelectedIndex].Value,
            ChatSize = ReadyLayouts.ChatSizes[_chatSize.SelectedIndex].Value, Party = ReadyLayouts.PartySpots[_party.SelectedIndex].Value,
            KeepCentral = _central.Checked,
        };
        Result = ReadyLayouts.Build("ready", Options);
        _preview.Layout = Result.Layout; _preview.Screen = s; _preview.Invalidate();
        _notes.Text = string.Join("\n", Result.Notes.Append(ReadyLayouts.BeforeLoading(Options)).Where(n => n != ""));
        if (!_nameEdited)
        {
            _filling = true;
            _name.Text = DdoLayout.SafeName($"H-{ReadyLayouts.Styles[_styles.SelectedIndex].Name.Replace(" ", "")}-{s.Width}x{s.Height}");
            _filling = false;
        }
    }

    bool Finish(bool ghost)
    {
        if (Result == null) { _notes.Text = "Pick or type a size like 1920x1080 first."; return false; }
        OpenInGhost = ghost;
        return true;
    }
}
