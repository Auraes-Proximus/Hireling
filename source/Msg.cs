namespace DDOLauncher;

/// <summary>Hireling's own message box. Works like Windows' one (Enter, Esc, Ctrl+C to copy, the usual sounds), but follows the colour theme.
/// Start-up and crash messages still use the Windows one, which also works when Hireling itself is in trouble.</summary>
static class Msg
{
    /// <param name="ok">What the main button says, such as "Delete". Empty = OK or Yes.</param>
    /// <param name="safe">Enter picks Cancel or No, for things you shouldn't do by accident.</param>
    public static DialogResult Show(IWin32Window? owner, string text, string title, MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None, string ok = "", bool safe = false)
    {
        using var f = new MsgForm(text, title, buttons, icon, ok, safe);
        var over = (owner as Control)?.FindForm();
        if (over is { Visible: true, IsDisposed: false } && over.WindowState != FormWindowState.Minimized)
        {
            f.TopMost = over.TopMost;
            return f.ShowDialog(over);
        }
        // Hireling is in the tray: come to the front by ourselves, or nobody would see the question.
        f.StartPosition = FormStartPosition.CenterScreen; f.TopMost = true; f.ShowInTaskbar = true;
        return f.ShowDialog();
    }
}

sealed class MsgForm : Form
{
    readonly Control _body, _row;

    public MsgForm(string text, string title, MessageBoxButtons buttons, MessageBoxIcon icon, string ok, bool safe)
    {
        Ui.SetupDialog(this, title, 360);
        ShowInTaskbar = false; ShowIcon = false; KeyPreview = true;
        AccessibleRole = AccessibleRole.Alert; AccessibleDescription = text;

        var body = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(18, 18, 22, 10) };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var (glyph, color, sound) = icon switch
        {
            MessageBoxIcon.Error => ("\uEA39", Theme.Bad, System.Media.SystemSounds.Hand),
            MessageBoxIcon.Warning => ("\uE7BA", Theme.Warn, System.Media.SystemSounds.Exclamation),
            MessageBoxIcon.Question => (Icons.Help, Theme.Muted, System.Media.SystemSounds.Question),
            MessageBoxIcon.Information => (Icons.Info, Theme.Muted, System.Media.SystemSounds.Asterisk),
            _ => ("", Theme.Muted, System.Media.SystemSounds.Beep),
        };
        if (glyph != "") body.Controls.Add(new GlyphMark(glyph, color), 0, 0);
        body.Controls.Add(new Label { Text = text, AutoSize = true, MaximumSize = new Size(Theme.Body.Height * 27, 0), Margin = new Padding(3, 5, 3, 3), UseMnemonic = false }, 1, 0);

        var row = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Bottom, AutoSize = true, WrapContents = false, Padding = new Padding(14, 8, 14, 14) };
        RoundButton Button(string label, DialogResult result, bool primary) => new() { Text = label, DialogResult = result, Primary = primary, MinimumSize = new Size(96, 34) };
        bool ask = buttons is MessageBoxButtons.OKCancel or MessageBoxButtons.YesNo, yesNo = buttons == MessageBoxButtons.YesNo;
        var main = Button(ok != "" ? ok : yesNo ? "Yes" : "OK", yesNo ? DialogResult.Yes : DialogResult.OK, ask);
        var other = ask ? Button(!yesNo ? "Cancel" : ok == "" ? "No" : "Not now", yesNo ? DialogResult.No : DialogResult.Cancel, false) : null;
        main.TabIndex = 0;
        if (other != null) { other.TabIndex = 1; row.Controls.Add(other); }
        row.Controls.Add(main);
        AcceptButton = safe && other != null ? other : main; CancelButton = other ?? main;

        Controls.Add(_body = body);
        Controls.Add(_row = row);
        ActiveControl = (Control)AcceptButton;
        Shown += (_, _) => { if (icon != MessageBoxIcon.None) sound.Play(); if (TopMost && Owner == null) WindowCycler.Activate(Handle); };
        KeyDown += (_, e) =>
        {
            if (e.KeyData != (Keys.Control | Keys.C)) return;
            try { Clipboard.SetText($"{title}\r\n\r\n{text.ReplaceLineEndings()}"); } catch (System.Runtime.InteropServices.ExternalException) { }
            e.Handled = true;
        };
    }

    /// <summary>The body is docked, so the window doesn't widen for it by itself: long texts would be cut off at the right.</summary>
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        int need = Math.Max(_body.GetPreferredSize(Size.Empty).Width, _row.GetPreferredSize(Size.Empty).Width) + Width - ClientSize.Width;
        if (need > MinimumSize.Width) MinimumSize = new Size(need, 0);
        if (Owner != null) CenterToParent(); else CenterToScreen();
    }

    /// <summary>The icon. Its colour is a meaning (red, amber), so it paints itself instead of being a label.</summary>
    sealed class GlyphMark : Control
    {
        readonly string _glyph; readonly Color _color;
        public GlyphMark(string glyph, Color color)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            SetStyle(ControlStyles.Selectable, false);
            _glyph = glyph; _color = color; TabStop = false;
            int s = Icons.Font(18f).Height + 4;
            Size = new Size(s, s); Margin = new Padding(0, 0, 12, 0);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.ParentFill(this));
            TextRenderer.DrawText(e.Graphics, _glyph, Icons.Font(18f), ClientRectangle, _color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}
