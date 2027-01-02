using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace DDOLauncher;

/// <summary>Draws a DDO layout as a little screen with its bars and windows.</summary>
sealed class LayoutPreview : Control
{
    public DdoLayout? Layout { get; set; }
    public Size Screen { get; set; } = new(1920, 1080);
    public bool ShowAll { get; set; }
    public string Empty { get; set; } = "";

    public LayoutPreview()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (Layout == null)
        {
            TextRenderer.DrawText(g, Empty, Theme.Body, ClientRectangle, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            return;
        }
        float aspect = (float)Screen.Width / Screen.Height;
        var area = new RectangleF(8, 8, Width - 16, Height - 30);
        float w = area.Width, h = w / aspect;
        if (h > area.Height) { h = area.Height; w = h * aspect; }
        var scr = new RectangleF(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h);

        using (var bg = new LinearGradientBrush(scr, Color.FromArgb(34, 40, 52), Color.FromArgb(22, 24, 30), 90f)) g.FillRectangle(bg, scr);
        // A little figure where your character stands.
        using (var fig = new SolidBrush(Color.FromArgb(40, 255, 255, 255)))
        {
            float fh = scr.Height * 0.18f, fx = scr.X + scr.Width / 2, fy = scr.Y + scr.Height * 0.62f;
            g.FillEllipse(fig, fx - fh * 0.12f, fy - fh, fh * 0.24f, fh * 0.24f);
            g.FillRectangle(fig, fx - fh * 0.14f, fy - fh * 0.74f, fh * 0.28f, fh * 0.74f);
        }
        using (var border = new Pen(Theme.Border, 1)) g.DrawRectangle(border, scr.X, scr.Y, scr.Width, scr.Height);

        using var small = new Font(Theme.Body.FontFamily, Math.Max(6.5f, Math.Min(9f, scr.Width / 70f)));
        var shared = Layout.SharedSpots();   // two looks of the same display: draw one
        var others = Layout.Elements.Where(el => el.W > 0 && el.H > 0 && !el.IsHotbar && !shared.ContainsKey(el.El) && (ShowAll || DdoLayout.IsHud(el.Id))).ToList();
        foreach (var el in others)
        {
            var r = Map(scr, el);
            using var fill = new SolidBrush(Color.FromArgb(60, 120, 140, 170));
            using var pen = new Pen(Color.FromArgb(150, 140, 160, 190));
            g.FillRectangle(fill, r); g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            if (r.Width > 26 && r.Height > 10)
                TextRenderer.DrawText(g, DdoLayout.Friendly(el.Id), small, Rectangle.Round(r), Theme.GlowText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
        foreach (var el in Layout.Elements.Where(el => el.IsHotbar && el.W > 0 && el.H > 0))
        {
            var r = Map(scr, el);
            using var fill = new SolidBrush(Color.FromArgb(el.Id == "ShortcutsBar" ? 200 : 150, Theme.Glow));
            g.FillRectangle(fill, r);
            using var slot = new Pen(Color.FromArgb(120, 20, 20, 20));
            if (el.IsVertical) { if (r.Height > 40) for (int i = 1; i < 10; i++) { var y = r.Y + r.Height * i / 10; g.DrawLine(slot, r.X, y, r.Right, y); } }
            else if (r.Width > 40) for (int i = 1; i < 10; i++) { var x = r.X + r.Width * i / 10; g.DrawLine(slot, x, r.Y, x, r.Bottom); }
            if (r.Height >= 7)
                TextRenderer.DrawText(g, el.BarLabel, small, Rectangle.Round(r), Color.FromArgb(20, 20, 20), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
        TextRenderer.DrawText(g, $"{Screen.Width} x {Screen.Height}", Theme.Small, new Rectangle(0, Height - 22, Width, 20), Theme.Muted, TextFormatFlags.HorizontalCenter);
    }

    static RectangleF Map(RectangleF scr, LayoutElement el) =>
        new(scr.X + el.X * scr.Width, scr.Y + el.Y * scr.Height, Math.Max(1, el.W * scr.Width), Math.Max(1, el.H * scr.Height));
}

/// <summary>The UI Layouts tab: see your DDO UI layouts and build new ones sized for any screen or window.</summary>
sealed class LayoutsPage : Panel
{
    readonly AppConfig _cfg;
    readonly Action<string> _log;
    readonly ListBox _list = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, IntegralHeight = false };
    readonly ComboBox _screen = new DarkComboBox() { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDown };
    readonly NumericUpDown _bars = new() { Minimum = 1, Maximum = DdoLayout.MaxBars, Value = 6, Width = 60 };
    readonly ListBox _arr = new() { Dock = DockStyle.Top, Height = 150, BorderStyle = BorderStyle.None, IntegralHeight = false };
    readonly Label _hint = new() { Dock = DockStyle.Top, Height = 52, Tag = "muted" };
    readonly DarkCheckBox _showAll = new() { Text = "Show every window", Dock = DockStyle.Top };
    readonly TextBox _name = new() { Dock = DockStyle.Fill };
    readonly Label _source = new() { Dock = DockStyle.Top, Height = 40, Tag = "muted" };
    readonly LayoutPreview _preview = new() { Dock = DockStyle.Fill, Empty = "" };
    List<DdoLayout> _layouts = new();
    DdoLayout? _built;
    bool _nameEdited, _filling, _keepBuilt, _ghostEdited;
    // For the steps shown after saving: which bars already stand upright in game, as far as we know, and what else to do first.
    SortedSet<int> _uprightInGame = new();
    string _openSteps = "";
    GhostForm? _ghost;
    Card _leftCard = null!, _midCard = null!;

    public LayoutsPage(AppConfig cfg, Action<string> log)
    {
        _cfg = cfg; _log = log;
        Dock = DockStyle.Fill; Padding = new Padding(16, 10, 16, 4); Visible = false;

        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 250));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Column 1: your layouts
        var left = _leftCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(10, 8, 10, 8), Margin = new Padding(0, 0, 8, 0) };
        var leftButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = true };
        leftButtons.Controls.Add(Ui.Btn("Ready-made layouts...", (_, _) => ReadyMade(), glyph: "\uE8A9"));
        leftButtons.Controls.Add(Ui.Btn("New layout...", (_, _) => NewLayout(), glyph: Icons.Add));
        leftButtons.Controls.Add(Ui.IconBtn(Icons.Edit, "Edit this layout in the ghost view", (_, _) => EditSelected()));
        leftButtons.Controls.Add(Ui.IconBtn(Icons.Delete, "Delete this layout", (_, _) => DeleteSelected()));
        leftButtons.Controls.Add(Ui.Btn("Import...", (_, _) => Import(), glyph: Icons.Import, quiet: true));
        leftButtons.Controls.Add(Ui.Btn("Export...", (_, _) => Export(), glyph: Icons.Export, quiet: true));
        leftButtons.Controls.Add(Ui.Btn("Open folder", (_, _) => OpenFolder(), glyph: Icons.Folder, quiet: true));
        left.Controls.Add(_list);
        left.Controls.Add(new Label { Text = "Start from your layout", Dock = DockStyle.Top, Height = 24, Tag = "heading" });
        left.Controls.Add(leftButtons);

        // Column 2: options
        var mid = _midCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(10, 8, 10, 8), Margin = new Padding(0, 0, 8, 0), AutoScroll = true };
        var nameRow = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 1, AutoSize = true };
        nameRow.Controls.Add(new Label { Text = "Save as", AutoSize = true, Tag = "heading", Margin = new Padding(0, 6, 0, 2) });
        nameRow.Controls.Add(Card.Field(_name));
        var saveRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Margin = Padding.Empty, Padding = new Padding(0, 6, 0, 0) };
        saveRow.Controls.Add(Ui.Btn("Save to DDO", (_, _) => SaveToDdo(), primary: true, glyph: Icons.Save));
        saveRow.Controls.Add(Ui.Btn("Copy load command", (_, _) => CopyCommand(), glyph: Icons.Copy));
        var barsRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Margin = Padding.Empty };
        barsRow.Controls.Add(new Label { Text = "Hotbars", AutoSize = true, Margin = new Padding(0, 8, 8, 0) });
        barsRow.Controls.Add(Card.Field(_bars, 70));
        var how = new Label
        {
            Dock = DockStyle.Top, Height = 64, Tag = "muted", Padding = new Padding(0, 6, 0, 0),
            Text = "Save to DDO puts it in your layouts folder. Then in game type the load command (it's copied for you) and press Enter.",
        };
        // Docked Top controls stack in reverse order of adding: the last one here ends up at the top.
        foreach (var c in new Control[] { how, saveRow, nameRow, _showAll, _hint, _arr,
                     new Label { Text = "Bar arrangement", Dock = DockStyle.Top, Height = 24, Tag = "heading", Padding = new Padding(0, 6, 0, 0) },
                     barsRow, _screen,
                     new Label { Text = "Screen or window size", Dock = DockStyle.Top, Height = 22, Tag = "heading" }, _source })
            mid.Controls.Add(c);

        // Column 3: preview
        var right = new Card { Dock = DockStyle.Fill, Padding = new Padding(6), Fill = Theme.Surface };
        right.Controls.Add(_preview);
        var ghostRow = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = false, Padding = new Padding(4, 4, 4, 2) };
        ghostRow.Controls.Add(Ui.Btn("Open ghost view", (_, _) => OpenGhost(), glyph: "\uE890"));
        ghostRow.Controls.Add(new Label { Text = "Line it up on screen as if you were in game: drag, resize, then Save to DDO.", AutoSize = true, Tag = "muted", Margin = new Padding(6, 10, 3, 0) });
        right.Controls.Add(ghostRow);

        grid.Controls.Add(left, 0, 0); grid.Controls.Add(mid, 1, 0); grid.Controls.Add(right, 2, 0);
        Controls.Add(grid);
        Controls.Add(new PageHeader("UI Layouts"));

        foreach (var a in LayoutRes.Arrangements) _arr.Items.Add(a.Label);
        _arr.SelectedIndex = 0;
        _list.SelectedIndexChanged += (_, _) => { if (!_filling) OnSourceChanged(); };
        _list.DoubleClick += (_, _) => EditSelected();
        _list.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) { DeleteSelected(); e.Handled = true; } };
        var menu = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()), BackColor = Theme.Surface, ForeColor = Theme.Text, Font = Theme.Body };
        menu.Items.Add("Edit in ghost view", null, (_, _) => EditSelected());
        menu.Items.Add("Delete...", null, (_, _) => DeleteSelected());
        _list.ContextMenuStrip = menu;
        _list.MouseDown += (_, e) => { if (e.Button == MouseButtons.Right) { var i = _list.IndexFromPoint(e.Location); if (i >= 0) _list.SelectedIndex = i; } };
        _screen.SelectedIndexChanged += (_, _) => Rebuild();
        _screen.TextChanged += (_, _) => { if (_screen.SelectedIndex < 0) Rebuild(); };
        _bars.ValueChanged += (_, _) => Rebuild();
        _arr.SelectedIndexChanged += (_, _) => Rebuild();
        _showAll.CheckedChanged += (_, _) => { _preview.ShowAll = _showAll.Checked; _preview.Invalidate(); };
        _name.TextChanged += (_, _) => { if (!_filling) _nameEdited = true; };
        VisibleChanged += (_, _) => { if (Visible) Reload(); };
    }

    public void Reload()
    {
        var keep = (_list.SelectedItem as string);
        _layouts = DdoLayout.LoadAll(_log);
        _filling = true;
        _list.Items.Clear();
        foreach (var l in _layouts) _list.Items.Add(l.Name);
        var idx = keep == null ? -1 : _list.Items.IndexOf(keep);
        _list.SelectedIndex = idx >= 0 ? idx : _list.Items.Count > 0 ? 0 : -1;
        _filling = false;
        FillScreens();
        OnSourceChanged();
    }

    void FillScreens()
    {
        var keep = _screen.Text;
        _screen.Items.Clear();
        var mons = Placement.Monitors();
        for (int i = 0; i < mons.Length; i++)
            _screen.Items.Add($"{mons[i].Bounds.Width}x{mons[i].Bounds.Height}  (monitor {i + 1}, full screen)");
        foreach (var c in _cfg.Characters.Where(c => LayoutRes.Parse(c.WindowSize) != null).GroupBy(c => c.WindowSize.Trim()))
            _screen.Items.Add($"{c.Key}  ({string.Join(", ", c.Select(x => x.DisplayName).Take(3))} window)");
        foreach (var s in LayoutRes.Common) _screen.Items.Add($"{s.Width}x{s.Height}");
        _screen.Text = string.IsNullOrWhiteSpace(keep) ? (string)_screen.Items[0] : keep;
    }

    DdoLayout? Source => _list.SelectedIndex >= 0 && _list.SelectedIndex < _layouts.Count ? _layouts[_list.SelectedIndex] : null;

    Size SourceSize(DdoLayout l) => l.DetectResolution() ?? System.Windows.Forms.Screen.PrimaryScreen!.Bounds.Size;

    void OnSourceChanged()
    {
        var src = Source;
        if (src == null)
        {
            _source.Text = "";
            _preview.Layout = null;
            _preview.Empty = Directory.Exists(DdoLayout.Folder)
                ? "No saved layouts yet.\n\nPress Ready-made layouts... to start from one of ours,\nor arrange your UI in game and type\n/ui layout save MyUI"
                : $"Couldn't find your DDO layouts folder:\n{DdoLayout.Folder}\n\nPress Ready-made layouts... to start from one of ours,\nor in game type /ui layout save MyUI once to create it.";
            _preview.Invalidate();
            return;
        }
        var det = src.DetectResolution();
        _source.Text = det is { } d ? $"\"{src.Name}\" was saved at about {d.Width}x{d.Height}." : $"\"{src.Name}\": couldn't tell its screen size; assuming your main monitor.";
        Rebuild();
    }

    void Rebuild()
    {
        var src = Source;
        if (src == null || _keepBuilt) return;
        if (_ghostEdited && _ghost == null)
            _log("Started the layout over from your options; moves made in the ghost view were dropped (Save to DDO first to keep them).");
        _ghostEdited = false;
        var target = LayoutRes.Parse(_screen.Text);
        var arr = LayoutRes.Arrangements[Math.Max(0, _arr.SelectedIndex)];
        _hint.Text = arr.Hint;
        _bars.Enabled = arr.Value != BarArrangement.KeepMine;
        if (target is not { } t) { _preview.Layout = null; _preview.Empty = "Type a size like 1920x1080."; _preview.Invalidate(); return; }

        _uprightInGame = src.UprightBars(); _openSteps = "";
        _built = src.Clone(src.Name);
        _built.FitTo(SourceSize(src), t);
        _built.ArrangeHotbars(t, arr.Value, (int)_bars.Value);
        _preview.Layout = _built; _preview.Screen = t; _preview.Invalidate();
        _ghost?.SetLayout(_built, t);

        if (!_nameEdited)
        {
            _filling = true;
            _name.Text = DdoLayout.SafeName($"H-{t.Width}x{t.Height}-{ShortArr(arr.Value)}");
            _filling = false;
        }
    }

    static string ShortArr(BarArrangement a) => a switch
    {
        BarArrangement.CenterTwoColumns => "center2", BarArrangement.CenterOneColumn => "center1", BarArrangement.CenterThreeColumns => "center3",
        BarArrangement.Split => "split", BarArrangement.BottomLeft => "left", BarArrangement.BottomRight => "right", BarArrangement.RightEdge => "edge",
        _ => "fit",
    };

    string Command => $"/ui layout load {DdoLayout.SafeName(_name.Text)}";

    void SaveToDdo()
    {
        if (_built == null) { _log("Pick a layout to start from first."); return; }
        var name = DdoLayout.SafeName(_name.Text);
        if (name != _name.Text) { _filling = true; _name.Text = name; _filling = false; }
        var path = Path.Combine(DdoLayout.Folder, name + ".layout");
        if (File.Exists(path) && Msg.Show(_ghost ?? (IWin32Window)this, $"There's already a layout called \"{name}\". Replace it?", "Save layout",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question, ok: "Replace") != DialogResult.OK) return;
        try
        {
            if (File.Exists(path)) File.Copy(path, path + ".bak", overwrite: true);
            _built.Save(name);
            CopyCommand();
            _log($"Saved layout \"{name}\". In game, type {Command} (copied) and press Enter.");
            // Refresh the list, but keep the layout being edited (don't rebuild it from its source).
            _keepBuilt = true;
            try { Reload(); } finally { _keepBuilt = false; }
            ShowSteps();
        }
        catch (Exception ex) { _log($"Couldn't save the layout: {ex.Message}"); }
    }

    /// <summary>After saving: what to do in game first, if this layout needs anything. Shown once per layout, not on every save.</summary>
    void ShowSteps()
    {
        if (_built == null) return;
        var upright = _built.UprightBars();
        var steps = new List<string>();
        if (_openSteps != "") steps.Add(_openSteps);
        if (DdoLayout.TurnSteps(_uprightInGame, upright) is { Length: > 0 } turn) steps.Add(turn);
        if (steps.Count == 0) return;
        _openSteps = ""; _uprightInGame = upright;
        steps.Add($"Type {Command} in the chat and press Enter. It's copied, so you can paste it.");
        var text = string.Join("\n\n", steps.Select((s, i) => $"{i + 1}. {s}"));
        foreach (var s in steps.Take(steps.Count - 1)) _log("In DDO first: " + s);
        Msg.Show(_ghost ?? (IWin32Window)this, $"Saved. Now, in DDO:\n\n{text}\n\nLoading a layout moves your bars and windows, but can't open or turn them.", "Load your layout", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    /// <summary>Opens the ghost view on the layout as built from the current options.</summary>
    void OpenGhost()
    {
        if (_ghost != null) { _ghost.Activate(); return; }
        if (_built == null || LayoutRes.Parse(_screen.Text) is not { } size) { _log("Pick a layout and a screen size first."); return; }
        _ghost = new GhostForm(_built, size, _showAll.Checked, () => SaveToDdo(), UseSize);
        _ghost.Changed += () => { _ghostEdited = true; _preview.Invalidate(); };
        _ghost.FormClosed += (_, _) =>
        {
            _ghost = null;
            _leftCard.Enabled = _midCard.Enabled = true;
            _preview.Invalidate();
            if (_ghostEdited) _log("Ghost view closed. Your changes are in the preview; press Save to DDO to keep them.");
        };
        _leftCard.Enabled = _midCard.Enabled = false;   // changing options would start the layout over
        _ghost.Show();
        _log("Ghost view open. Drag windows and hotbars where you want them, then press Save to DDO on its toolbar.");
    }

    /// <summary>Opens the chosen saved layout exactly as it is (no resizing or bar arranging) in the ghost view.
    /// Save to DDO then replaces it, keeping the old file as .layout.bak.</summary>
    void EditSelected()
    {
        if (_ghost != null) { _ghost.Activate(); return; }
        if (Source is not { } src) { _log("Pick a layout to edit first."); return; }
        var size = SourceSize(src);
        _keepBuilt = true;
        try
        {
            _screen.Text = $"{size.Width}x{size.Height}";
            _filling = true; _name.Text = src.Name; _filling = false; _nameEdited = true;
        }
        finally { _keepBuilt = false; }
        _uprightInGame = src.UprightBars(); _openSteps = "";
        _built = src.Clone(src.Name);
        _ghostEdited = true;
        _preview.Layout = _built; _preview.Screen = size; _preview.Invalidate();
        _log($"Editing \"{src.Name}\" ({size.Width}x{size.Height}). Save to DDO replaces it; the old version is kept as {src.Name}.layout.bak.");
        OpenGhost();
    }

    /// <summary>Deletes the chosen layout after asking. It goes to the Recycle Bin, so it can be got back.</summary>
    void DeleteSelected()
    {
        if (_ghost != null) { _log("Close the ghost view before deleting a layout."); return; }
        if (Source is not { FilePath: { } path } src || !File.Exists(path)) { _log("Pick a saved layout to delete first."); return; }
        if (Msg.Show(this, $"Delete the layout \"{src.Name}\"?\n\nIt goes to the Recycle Bin, so you can restore it from there if you change your mind.",
                "Delete layout", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, ok: "Delete", safe: true) != DialogResult.OK) return;
        try
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            _log($"Deleted layout \"{src.Name}\" (it's in the Recycle Bin).");
            _built = null; _ghostEdited = false;
            Reload();
        }
        catch (Exception ex) { _log($"Couldn't delete \"{src.Name}\": {ex.Message}"); }
    }

    /// <summary>Builds a brand-new layout from a few questions, then opens it in the ghost view to arrange.</summary>
    void NewLayout()
    {
        if (_ghost != null) { _ghost.Activate(); return; }
        var sizes = _screen.Items.Cast<object>().Select(o => o.ToString() ?? "").ToList();
        using var d = new NewLayoutDialog(_layouts, sizes, _screen.Text);
        if (d.ShowDialog(this) != DialogResult.OK) return;
        var from = d.CopyFrom;
        var layout = DdoLayout.CreateNew(d.LayoutName, d.ScreenSize, from, from == null ? d.ScreenSize : SourceSize(from), d.Bars, d.Chats, d.Arrangement);
        _keepBuilt = true;
        try
        {
            _screen.Text = $"{d.ScreenSize.Width}x{d.ScreenSize.Height}";
            _filling = true; _name.Text = d.LayoutName; _filling = false; _nameEdited = true;
            _bars.Value = Math.Clamp(d.Bars, (int)_bars.Minimum, (int)_bars.Maximum);
        }
        finally { _keepBuilt = false; }
        _uprightInGame = from?.UprightBars() ?? new(); _openSteps = "";
        _built = layout;
        _ghostEdited = true;   // so changing options later says it started over
        _preview.Layout = layout; _preview.Screen = d.ScreenSize; _preview.Invalidate();
        _log($"New layout \"{d.LayoutName}\": {d.Bars} hotbars, {d.Chats} chat windows" + (from != null ? $", other windows from \"{from.Name}\"." : "."));
        OpenGhost();
    }

    /// <summary>Pick one of our complete layouts, adjust it, then save it or fine-tune it in the ghost view.</summary>
    void ReadyMade()
    {
        if (_ghost != null) { _ghost.Activate(); return; }
        // A game that's open tells us its exact size, so those come first.
        var sizes = WindowTools.GameAreas().Select(a => $"{a.Area.Width}x{a.Area.Height}  ({a.Title}, open now)")
            .Concat(_screen.Items.Cast<object>().Select(o => o.ToString() ?? "")).ToList();
        using var d = new ReadyLayoutDialog(sizes, sizes.Count > 0 ? sizes[0] : _screen.Text);
        if (d.ShowDialog(this) != DialogResult.OK || d.Result is not { } made) return;
        var size = d.Options.Screen;
        _keepBuilt = true;
        try
        {
            _screen.Text = $"{size.Width}x{size.Height}";
            _filling = true; _name.Text = d.LayoutName; _filling = false; _nameEdited = true;
            _bars.Value = Math.Clamp(d.Options.Bars, (int)_bars.Minimum, (int)_bars.Maximum);
        }
        finally { _keepBuilt = false; }
        _uprightInGame = new(); _openSteps = ReadyLayouts.OpenSteps(d.Options);
        _built = made.Layout;
        _ghostEdited = true;   // so changing options later says it started over
        _preview.Layout = _built; _preview.Screen = size; _preview.Invalidate();
        if (d.OpenInGhost) OpenGhost(); else SaveToDdo();
    }

    /// <summary>From the ghost view: rebuild the layout for a game window's real size.</summary>
    void UseSize(Size s)
    {
        _screen.Text = $"{s.Width}x{s.Height}";
        Rebuild();
    }

    void CopyCommand()
    {
        try { Clipboard.SetText(Command); _log($"Copied: {Command}"); }
        catch (Exception ex) { _log($"Couldn't copy: {ex.Message}"); }
    }

    void Import()
    {
        using var d = new OpenFileDialog { Filter = "DDO layouts (*.layout)|*.layout|All files|*.*", Multiselect = true, Title = "Import DDO layouts" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        Directory.CreateDirectory(DdoLayout.Folder);
        foreach (var f in d.FileNames)
        {
            try
            {
                var l = DdoLayout.Load(f); // make sure it's a real layout
                var name = DdoLayout.SafeName(l.Name);
                var dest = Path.Combine(DdoLayout.Folder, name + ".layout");
                for (int i = 2; File.Exists(dest); i++) dest = Path.Combine(DdoLayout.Folder, $"{name}{i}.layout");
                File.Copy(f, dest);
                _log($"Imported layout \"{Path.GetFileNameWithoutExtension(dest)}\".");
            }
            catch (Exception ex) { _log($"Couldn't import {Path.GetFileName(f)}: {ex.Message}"); }
        }
        Reload();
    }

    void Export()
    {
        if (_built == null) { _log("Pick a layout first."); return; }
        using var d = new SaveFileDialog { Filter = "DDO layout (*.layout)|*.layout", FileName = DdoLayout.SafeName(_name.Text) + ".layout", Title = "Export layout to share" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        try { _built.SaveAs(d.FileName); _log($"Exported layout to {d.FileName}."); }
        catch (Exception ex) { _log($"Couldn't export: {ex.Message}"); }
    }

    void OpenFolder()
    {
        Directory.CreateDirectory(DdoLayout.Folder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{DdoLayout.Folder}\"") { UseShellExecute = true });
    }
}

/// <summary>"New layout": name, screen size, how many hotbars and chat windows, and which layout to copy the other windows from.</summary>
sealed class NewLayoutDialog : Form
{
    readonly TextBox _name = new() { Dock = DockStyle.Fill };
    readonly ComboBox _size = new DarkComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown };
    readonly NumericUpDown _bars = new() { Minimum = 1, Maximum = DdoLayout.MaxBars, Value = 6, Width = 70 };
    readonly NumericUpDown _chats = new() { Minimum = 0, Maximum = DdoLayout.MaxChats, Value = 2, Width = 70 };
    readonly ComboBox _arr = new DarkComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ComboBox _from = new DarkComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly Label _err = new() { AutoSize = true, ForeColor = Theme.Error, Margin = new Padding(3, 4, 3, 0) };
    readonly List<DdoLayout> _layouts;
    bool _nameEdited, _filling;

    public string LayoutName => DdoLayout.SafeName(_name.Text);
    public Size ScreenSize { get; private set; }
    public int Bars => (int)_bars.Value;
    public int Chats => (int)_chats.Value;
    public BarArrangement Arrangement => LayoutRes.Arrangements[Math.Max(0, _arr.SelectedIndex)].Value;
    public DdoLayout? CopyFrom => _from.SelectedIndex > 0 ? _layouts[_from.SelectedIndex - 1] : null;

    public NewLayoutDialog(List<DdoLayout> layouts, IEnumerable<string> sizes, string currentSize)
    {
        _layouts = layouts;
        Ui.SetupDialog(this, "New UI layout", 560);
        var g = Ui.Grid(3);
        int r = 0;
        void Row(string label, Control c, string? note = null)
        {
            g.Controls.Add(Ui.Lbl(label), 0, r); g.Controls.Add(c, 1, r);
            if (note != null) g.Controls.Add(new Label { Text = note, AutoSize = true, Tag = "muted", Font = Theme.Note, Anchor = AnchorStyles.Left, Margin = new Padding(6, 8, 3, 3) }, 2, r);
            else g.SetColumnSpan(c, 2);
            r++;
        }
        Row("Name", Card.Field(_name));
        Row("Screen or window size", _size);
        var bars = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty }; bars.Controls.Add(Card.Field(_bars, 80));
        Row("Hotbars", bars, $"counting the main bar (up to {DdoLayout.MaxBars})");
        var chats = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty }; chats.Controls.Add(Card.Field(_chats, 80));
        Row("Chat windows", chats, $"up to {DdoLayout.MaxChats}");
        Row("Start bars as", _arr);
        Row("Other windows from", _from);
        var note = new Label
        {
            AutoSize = true, MaximumSize = new Size(520, 0), Tag = "muted", Font = Theme.Note, Margin = new Padding(3, 6, 3, 3),
            Text = "Map, party, quest tracker and the rest are copied from that layout. The ghost view opens next so you can drag everything where you want it. " +
                   "A layout only places windows: turn hotbars and chat windows on or off in game.",
        };
        g.Controls.Add(note, 1, r); g.SetColumnSpan(note, 2); r++;
        g.Controls.Add(_err, 1, r); g.SetColumnSpan(_err, 2);
        Controls.Add(g);
        Controls.Add(Ui.OkCancel(this, Validate_));
        if (AcceptButton is RoundButton ok) { ok.Text = "Arrange in ghost view"; ok.Glyph = "\uE890"; ok.MinimumSize = new Size(96, 34); }

        foreach (var s in sizes) _size.Items.Add(s);
        _size.Text = currentSize;
        foreach (var a in LayoutRes.Arrangements.Where(a => a.Value != BarArrangement.KeepMine)) _arr.Items.Add(a.Label);
        _arr.SelectedIndex = 0;
        _from.Items.Add("Nothing (just hotbars and chat)");
        foreach (var l in layouts) _from.Items.Add(l.Name);
        _from.SelectedIndex = layouts.Count > 0 ? 1 : 0;
        // Prefer the layout you changed most recently.
        var newest = layouts.Select((l, i) => (l, i)).Where(x => x.l.FilePath != null && File.Exists(x.l.FilePath))
            .OrderByDescending(x => File.GetLastWriteTimeUtc(x.l.FilePath!)).FirstOrDefault();
        if (newest.l != null) _from.SelectedIndex = newest.i + 1;

        void AutoName()
        {
            if (_nameEdited) return;
            var s = LayoutRes.Parse(_size.Text);
            _filling = true;
            _name.Text = s is { } z ? $"H-New-{z.Width}x{z.Height}" : "H-New";
            _filling = false;
        }
        _size.TextChanged += (_, _) => AutoName();
        _size.SelectedIndexChanged += (_, _) => AutoName();
        _name.TextChanged += (_, _) => { if (!_filling) _nameEdited = true; };
        AutoName();
    }

    bool Validate_()
    {
        if (LayoutRes.Parse(_size.Text) is not { } s || s.Width < 640 || s.Height < 480) { _err.Text = "Pick or type a size like 1920x1080."; return false; }
        if (_name.Text.Trim() == "") { _err.Text = "Give the layout a name."; return false; }
        ScreenSize = s;
        return true;
    }
}
