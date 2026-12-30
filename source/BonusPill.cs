using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace DDOLauncher;

/// <summary>Sidebar pill for DDO bonus days: gold while a bonus is running, quiet when one is coming, hidden otherwise.
/// Click it for the details and links to the official posts.</summary>
sealed class BonusPill : Control
{
    List<BonusInfo> _all = new();
    List<BonusInfo> _active = new(), _soon = new();
    string _label = "", _short = "";
    bool _hover;
    readonly ToolTip _tip = new() { InitialDelay = 200, AutoPopDelay = 20000 };
    ToolStripDropDown? _drop;
    long _closedAt;
    int _outsideTicks;
    readonly System.Windows.Forms.Timer _leaveTimer = new() { Interval = 100 };

    public IReadOnlyList<BonusInfo> Active => _active;

    public BonusPill()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand; Font = Theme.Body; Visible = false; Dock = DockStyle.Top; Height = Font.Height + 17;
        _leaveTimer.Tick += (_, _) => CheckMouseAway();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _leaveTimer.Dispose(); _tip.Dispose(); _drop?.Dispose(); }
        base.Dispose(disposing);
    }

    bool DropOpen => _drop is { IsDisposed: false, Visible: true };

    /// <summary>Hides the details once the mouse has been away from both the pill and the pop-up for half a second.</summary>
    void CheckMouseAway()
    {
        if (!DropOpen) { _leaveTimer.Stop(); return; }
        var p = Cursor.Position;
        var pill = RectangleToScreen(ClientRectangle); pill.Inflate(8, 8);
        var drop = _drop!.Bounds; drop.Inflate(16, 16);
        _outsideTicks = pill.Contains(p) || drop.Contains(p) ? 0 : _outsideTicks + 1;
        if (_outsideTicks >= 5) _drop.Close(ToolStripDropDownCloseReason.AppClicked);
    }

    bool _compact;
    public bool Compact { get => _compact; set { if (_compact != value) { _compact = value; Invalidate(); } } }
    /// <summary>There's a bonus running or coming. (Visible can't say: it's also false while the window is hidden.)</summary>
    public bool HasNews => _label != "";
    public event Action? NewsChanged;

    public void SetBonuses(List<BonusInfo> all) { _all = all; Refresh_(); }

    /// <summary>Re-works out what's running now (called every minute so it switches on and off by itself).</summary>
    public void Refresh_()
    {
        var now = DateTimeOffset.Now;
        _active = _all.Where(b => b.IsActive(now)).OrderBy(b => b.EffectiveEnd).ToList();
        _soon = _all.Where(b => b.IsUpcoming(now)).OrderBy(b => b.Start).ToList();
        if (_active.Count > 0)
        {
            var kinds = _active.SelectMany(b => b.Kinds).Distinct().Take(2).ToList();
            var first = _active[0];
            _label = "Bonus days" + (kinds.Count > 0 ? ": " + string.Join(", ", kinds) : "") +
                     (first.End != null ? $"  ·  ends {BonusFeed.When(first.EffectiveEnd, now)}" : "") +
                     (_active.Count > 1 ? $"  ·  {_active.Count} bonuses" : "");
            _short = kinds.Count > 0 ? "Bonus: " + string.Join(", ", kinds) : "Bonus days";
        }
        else if (_soon.Count > 0) { _label = $"Bonus starts {BonusFeed.When(_soon[0].Start, now)}"; _short = "Bonus soon"; }
        else _label = _short = "";
        Visible = _label != "";
        AccessibleName = _label;
        _tip.SetToolTip(this, _label == "" ? "" : _label + "\nClick for details, click again to hide them.");
        NewsChanged?.Invoke();
        Invalidate();
    }

    public string ShortText()
    {
        if (_active.Count == 0) return "";
        var kinds = _active.SelectMany(b => b.Kinds).Distinct().ToList();
        return "Bonus days on" + (kinds.Count > 0 ? ": " + string.Join(", ", kinds) : "");
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        // Click again to hide. The open pop-up closes itself on the mouse press, so a close just now means "toggle off".
        if (DropOpen) { _drop!.Close(ToolStripDropDownCloseReason.ItemClicked); return; }
        if (Environment.TickCount64 - _closedAt < 400) return;
        ShowDetails();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.ParentFill(this));
        if (_label == "") return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool on = _active.Count > 0;
        var pill = new RectangleF(0.5f, 2.5f, Width - 1.5f, Height - 5.5f);
        using (var path = Theme.Round(pill, 8))
        using (var b = new SolidBrush(on ? Color.FromArgb(_hover ? 70 : 48, Theme.Gold) : (_hover ? Theme.Field : Theme.Surface)))
        using (var p = new Pen(on ? Color.FromArgb(200, Theme.Gold) : Theme.Border))
        { g.FillPath(b, path); g.DrawPath(p, path); }
        var star = new Rectangle(_compact ? 0 : 10, 0, _compact ? Width : 18, Height);
        TextRenderer.DrawText(g, "\uE734", Icons.Font(9f), star, on ? Theme.Gold : Theme.Muted,   // FavoriteStar
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        int x = 12 + Font.Height + 9;
        if (!_compact)
            TextRenderer.DrawText(g, _short, Font, new Rectangle(x, 0, Width - x - 6, Height), on ? Theme.Text : Theme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
    }

    /// <summary>Drop-down card listing each bonus, when it ends (in this PC's time) and a link to the post.</summary>
    void ShowDetails()
    {
        var now = DateTimeOffset.Now;
        var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Theme.Surface, Padding = new Padding(14, 10, 14, 10) };
        void Add(BonusInfo b, bool running)
        {
            flow.Controls.Add(new Label { Text = b.Title, AutoSize = true, Font = Theme.Heading, ForeColor = Theme.Gold, Margin = new Padding(0, 6, 0, 2) });
            var when = running
                ? (b.End != null ? $"Running now, ends {BonusFeed.When(b.EffectiveEnd, now)}" : "Running now (no end date given)")
                : $"Starts {BonusFeed.When(b.Start, now)}" + (b.End != null ? $", ends {BonusFeed.When(b.EffectiveEnd, now)}" : "");
            flow.Controls.Add(new Label { Text = when, AutoSize = true, Font = Theme.BodyBold, ForeColor = running ? Theme.Good : Theme.Muted, Margin = new Padding(0, 0, 0, 2) });
            if (b.Summary != "")
                flow.Controls.Add(new Label { Text = b.Summary, AutoSize = true, MaximumSize = new Size(420, 0), ForeColor = Theme.Text, Font = Theme.Body, Margin = new Padding(0, 0, 0, 2) });
            if (Uri.TryCreate(b.Link, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && Gls.IsDdoHost(uri.Host))
            {
                var link = new LinkLabel { Text = "Read the post on ddo.com", AutoSize = true, LinkColor = Theme.Gold, ActiveLinkColor = Theme.Text, VisitedLinkColor = Theme.Gold, Font = Theme.Small, Margin = new Padding(0, 0, 0, 8) };
                link.LinkClicked += (_, _) => { try { Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true }); } catch { } };
                flow.Controls.Add(link);
            }
        }
        foreach (var b in _active) Add(b, true);
        foreach (var b in _soon) Add(b, false);
        flow.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(420, 0), ForeColor = Theme.Muted, Font = Theme.Note, Margin = new Padding(0, 6, 0, 0),
            Text = "From DDO's official launcher news. When a post gives a date but no time, Hireling counts the bonus as running to the end of that day, US Eastern time.",
        });
        var host = new ToolStripControlHost(flow) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = true };
        // Dispose the previous one here, never while it is still closing (that crashed in 0.11.0).
        _drop?.Dispose();
        var drop = _drop = new ToolStripDropDown { Padding = Padding.Empty, BackColor = Theme.Surface, Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()) };
        drop.Items.Add(host);
        drop.Closed += (_, _) => { _closedAt = Environment.TickCount64; _leaveTimer.Stop(); Invalidate(); };
        _outsideTicks = 0;
        _leaveTimer.Start();
        drop.Show(this, new Point(Width + 6, Height - flow.PreferredSize.Height));
    }
}
