namespace DDOLauncher;

/// <summary>"Ready-made layouts": pick a style and a screen size, change what you like, and watch the preview.</summary>
sealed class ReadyLayoutDialog : Form
{
    readonly ListBox _styles = new() { Dock = DockStyle.Top, BorderStyle = BorderStyle.None, IntegralHeight = false };
    readonly Label _hint = new() { AutoSize = false, Height = 40, Dock = DockStyle.Fill, Tag = "muted" };
    readonly ComboBox _size = new DarkComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown };
    readonly NumericUpDown _bars = new() { Minimum = 1, Maximum = DdoLayout.MaxBars, Width = 70 };
    readonly BarPicker _upright = new() { AccessibleName = "Upright bars" };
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
        Row("Upright bars", _upright);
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
        foreach (var n in new[] { _bars, _chats }) n.ValueChanged += (_, _) => OptionChanged();
        _upright.Changed += OptionChanged;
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
        _bars.Value = o.Bars; _upright.Bars = o.Bars; _upright.Set(o.Upright); _chats.Value = o.Chats;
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
        _upright.Bars = (int)_bars.Value;
        _chatSpot.Enabled = _chatSize.Enabled = _chats.Value > 0;
        Options = new ReadyOptions
        {
            Screen = s, Bars = (int)_bars.Value, Upright = _upright.Chosen, Arrangement = _arrangements[_arr.SelectedIndex],
            Chats = (int)_chats.Value, ChatSpot = ReadyLayouts.ChatSpots[_chatSpot.SelectedIndex].Value,
            ChatSize = ReadyLayouts.ChatSizes[_chatSize.SelectedIndex].Value, Party = ReadyLayouts.PartySpots[_party.SelectedIndex].Value,
            KeepCentral = _central.Checked,
        };
        Result = ReadyLayouts.Build("ready", Options);
        _preview.Layout = Result.Layout; _preview.Screen = s; _preview.Invalidate();
        var steps = string.Join(" ", new[] { ReadyLayouts.OpenSteps(Options), DdoLayout.TurnSteps([], Result.Layout.UprightBars()) }.Where(t => t != ""));
        _notes.Text = string.Join("\n", Result.Notes.Append(steps == "" ? "" : "The first time, in DDO: " + steps).Where(n => n != ""));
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

/// <summary>Twenty little numbered boxes, one per hotbar: click one to stand that bar upright. Arrow keys and Space work too.</summary>
sealed class BarPicker : Control
{
    const int Columns = 10;
    readonly SortedSet<int> _on = new();
    int _bars = DdoLayout.MaxBars, _focus = 2, _hover;

    /// <summary>Raised when you click a box, not when the program sets them.</summary>
    public event Action? Changed;

    public BarPicker()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Dock = DockStyle.Fill; TabStop = true; Margin = new Padding(3, 4, 3, 4);
        Height = (Theme.Note.Height + 9) * 2;
    }

    /// <summary>How many bars there are. Higher numbers are greyed out, but remembered in case you go back up.</summary>
    public int Bars { get => _bars; set { _bars = value; Invalidate(); } }
    public List<int> Chosen => _on.Where(Usable).ToList();
    public void Set(IEnumerable<int> bars) { _on.Clear(); _on.UnionWith(bars); Invalidate(); }

    bool Usable(int n) => n > 1 && n <= _bars;   // the main bar can't be turned

    RectangleF Cell(int n)
    {
        float w = Width / (float)Columns, h = Height / 2f;
        return new RectangleF((n - 1) % Columns * w + 1, (n - 1) / Columns * h + 1, w - 3, h - 3);
    }

    int At(Point p) => Enumerable.Range(1, DdoLayout.MaxBars).FirstOrDefault(n => Cell(n).Contains(p));

    void Toggle(int n)
    {
        if (!Usable(n)) return;
        if (!_on.Remove(n)) _on.Add(n);
        Invalidate(); Changed?.Invoke();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left || At(e.Location) is not (> 0 and var n)) return;
        _focus = n; Toggle(n);
    }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); var h = At(e.Location); if (h != _hover) { _hover = h; Cursor = Usable(h) ? Cursors.Hand : Cursors.Default; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = 0; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override bool IsInputKey(Keys k) => k is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(k);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int step = e.KeyCode switch { Keys.Left => -1, Keys.Right => 1, Keys.Up => -Columns, Keys.Down => Columns, _ => 0 };
        if (step != 0) { if (_focus + step is >= 1 and <= DdoLayout.MaxBars) _focus += step; Invalidate(); e.Handled = true; }
        else if (e.KeyCode == Keys.Space) { Toggle(_focus); e.Handled = true; }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Back);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        for (int n = 1; n <= DdoLayout.MaxBars; n++)
        {
            bool on = Usable(n) && _on.Contains(n);
            var r = Cell(n);
            using var path = Theme.Round(r, 4);
            using (var b = new SolidBrush(on ? Theme.Gold : Theme.Field)) g.FillPath(b, path);
            using (var p = new Pen(Usable(n) && (n == _hover || Focused && n == _focus) ? Theme.Gold : Theme.Border)) g.DrawPath(p, path);
            var text = on ? Theme.Back : Usable(n) ? Theme.Text : Color.FromArgb(110, Theme.Muted);
            TextRenderer.DrawText(g, n.ToString(), Theme.Note, Rectangle.Round(r), text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}
