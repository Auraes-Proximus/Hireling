namespace DDOLauncher;

/// <summary>Copy diagnostics: a report about Hireling, with private things taken out, for bug reports.</summary>
sealed partial class MainForm
{
    /// <summary>Learns names as they're saved or logged, so a name you've since changed is still taken out of the log.</summary>
    readonly Redactor _redactor = new();

    Card BuildReportSection()
    {
        var box = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
        box.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(780, 0), Margin = new Padding(3, 2, 3, 8),
            Text = "Something not working? Press Copy diagnostics and paste it into your report. It has Hireling's version and settings, your Windows and .NET versions, the last error and the end of the Adventure log.\n" +
                   "Login names, character names, folders and passwords are taken out, and nothing is sent anywhere. Read it over before you post it.",
        });
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = Padding.Empty };
        var done = new Label { AutoSize = true, Tag = "muted", Margin = new Padding(8, 10, 3, 3), AccessibleRole = AccessibleRole.StatusBar };
        RoundButton copy = null!;
        copy = Ui.Btn("Copy diagnostics", async (_, _) =>
        {
            copy.Enabled = false;
            var said = await CopyDiagnosticsAsync();
            if (IsDisposed) return;
            done.Text = said; copy.Enabled = true;
            Log(said);
        }, glyph: Icons.Copy);
        row.Controls.Add(copy);
        row.Controls.Add(done);
        box.Controls.Add(row);
        return Ui.Section("Reporting a problem", Icons.Info, box);
    }

    async Task<string> CopyDiagnosticsAsync()
    {
        try
        {
            var (ocr, crashes) = await Task.Run(() => (WindowsOcr.Status(), Diagnostics.ReadCrashes()));
            if (IsDisposed) return "";
            Clipboard.SetText(DiagnosticsText(ocr, crashes));
            return "Diagnostics copied. Paste them into your report with Ctrl+V.";
        }
        catch (System.Runtime.InteropServices.ExternalException) { return "Couldn't copy: another program is using the clipboard. Try again."; }
    }

    string DiagnosticsText(string ocr, string crashes)
    {
        _redactor.Note(_cfg);
        _redactor.Note(_raids);
        _redactor.NoteWindowsUser(Environment.UserName, Path.GetFileName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), Environment.MachineName, Environment.UserDomainName);
        var screens = string.Join(", ", Placement.Monitors().Select((s, i) => $"monitor {i + 1} {s.Bounds.Width}x{s.Bounds.Height} at {s.Bounds.X},{s.Bounds.Y}{(s.Primary ? " (main)" : "")} DDO number {DisplayOutputs.NumberFor(s)}")) + $", Hireling at {DeviceDpi * 100 / 96}%";
        return Diagnostics.Build(_cfg, _redactor, Version, _log.Text, crashes, ocr, screens);
    }
}
