namespace DDOLauncher;

/// <summary>Window setups, and settings backup, export and import.</summary>
sealed partial class MainForm
{
    readonly ComboBox _setups = new DarkComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190, Margin = new Padding(3, 3, 3, 3) };
    readonly List<Button> _runningButtons = new();
    ContextMenuStrip? _setupMenu;
    bool _fillingSetups, _applyingSpots;

    // ---------- Window setups ----------

    void AddSetupPicker(FlowLayoutPanel bar)
    {
        // One group, so the row wraps before it instead of through it.
        var group = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        group.Controls.Add(new Label { Text = "Window setup", AutoSize = true, Margin = new Padding(18, 9, 8, 0), Tag = "heading" });
        group.Controls.Add(_setups);
        var more = Ui.IconBtn("\uE712", "Save, rename or delete window setups", (_, _) => { });
        more.Click += (_, _) => ShowSetupMenu(more);
        group.Controls.Add(more);
        var move = Ui.IconBtn(Icons.Screen, "Move the open games to this setup's spots now", async (_, _) => await ApplySpotsAsync());
        _runningButtons.Add(move);
        group.Controls.Add(move);
        bar.Controls.Add(group);
        _setups.SelectedIndexChanged += (_, _) => { if (!_fillingSetups && _setups.SelectedItem is string s) SwitchSetup(s); };
        RefreshSetups();
    }

    void RefreshSetups()
    {
        _fillingSetups = true;
        _setups.Items.Clear();
        foreach (var p in _cfg.Profiles) _setups.Items.Add(p.Name);
        _setups.SelectedItem = _cfg.ActiveProfile;
        _fillingSetups = false;
    }

    void SwitchSetup(string name)
    {
        if (name == _cfg.ActiveProfile) return;
        Profiles.Switch(_cfg, name);
        Save(); RefreshSetups(); RefreshCharacters();
        Log($"Window setup: {_cfg.ActiveProfile}. Games you launch from now on use it" +
            (_cfg.LiveClients().Count > 0 ? "; press the screen button next to it to move the ones already open." : "."));
    }

    void ShowSetupMenu(Control at)
    {
        _setupMenu?.Dispose();
        var menu = _setupMenu = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()), BackColor = Theme.Surface, ForeColor = Theme.Text, Font = Theme.Body };
        menu.Items.Add("Save as new setup...", null, (_, _) => OnUi(SaveSetupAs));
        menu.Items.Add("Rename...", null, (_, _) => OnUi(RenameSetup));
        menu.Items.Add(new ToolStripMenuItem("Delete", null, (_, _) => OnUi(DeleteSetup)) { Enabled = _cfg.Profiles.Count > 1 });
        menu.Show(at, new Point(0, at.Height));
    }

    void SaveSetupAs()
    {
        using var p = new TextPrompt("Save window setup", "Setup name");
        if (p.ShowDialog(this) != DialogResult.OK) return;
        if (Profiles.Find(_cfg, p.Value) is { } old && MessageBox.Show(this, $"Replace the window setup '{old.Name}' with the spots you have now?", "Save window setup", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        Profiles.SaveAs(_cfg, p.Value);
        Save(); RefreshSetups();
        Log($"Window setup '{_cfg.ActiveProfile}' saved. Changes to window spots now go into it; your other setups stay as they are.");
    }

    void RenameSetup()
    {
        using var p = new TextPrompt("Rename window setup", "New name", _cfg.ActiveProfile);
        if (p.ShowDialog(this) != DialogResult.OK) return;
        if (!Profiles.Rename(_cfg, p.Value)) { Log($"There's already a window setup called '{p.Value}'."); return; }
        Save(); RefreshSetups();
    }

    void DeleteSetup()
    {
        if (MessageBox.Show(this, $"Delete the window setup '{_cfg.ActiveProfile}'? (Your characters stay.)", "Delete window setup", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        if (!Profiles.DeleteActive(_cfg)) return;
        Save(); RefreshSetups(); RefreshCharacters();
        Log($"Window setup: {_cfg.ActiveProfile}.");
    }

    /// <summary>Moves every open game to its character's spot, with the same off-screen check as at launch.</summary>
    async Task ApplySpotsAsync()
    {
        if (_applyingSpots) return;
        _applyingSpots = true;
        try
        {
            int moved = 0;
            var stay = new List<string>();
            foreach (var rc in _cfg.LiveClients())
            {
                if (_cfg.FindCharacter(rc.CharacterId) is not { } ch) continue;
                if (GameLauncher.PlacementFor(ch) is not { } spot) { stay.Add(ch.DisplayName); continue; }
                // Not on this thread: a game that's busy loading can take a while to answer.
                if (await Task.Run(() => WindowTools.MoveNow(rc.Pid, spot))) moved++; else stay.Add(ch.DisplayName);
            }
            if (moved > 0) Log($"Moved {moved} game window{(moved == 1 ? "" : "s")} to the '{_cfg.ActiveProfile}' spots. A change between windowed and fullscreen only shows the next time you launch.");
            if (stay.Count > 0) Log($"Left where they are: {string.Join(", ", stay)} (no window spot in this setup, fullscreen, or no window yet).");
            if (moved + stay.Count == 0) Log("No games from Hireling are open.");
        }
        finally { _applyingSpots = false; }
    }

    // ---------- Backup, export, import ----------

    Control BuildBackupTools()
    {
        var tools = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = Padding.Empty };
        tools.Controls.Add(Ui.Btn("Export settings...", (_, _) => ExportSettings(), glyph: Icons.Export, quiet: true));
        tools.Controls.Add(Ui.Btn("Import settings...", (_, _) => ImportSettings(null), glyph: Icons.Import, quiet: true));
        tools.Controls.Add(Ui.Btn("Restore a backup...", (_, _) => ImportSettings(ConfigBackup.Folder), glyph: Icons.Refresh, quiet: true));
        return tools;
    }

    void ExportSettings()
    {
        using var ask = new ExportDialog();
        if (ask.ShowDialog(this) != DialogResult.OK) return;
        using var d = new SaveFileDialog { Title = "Export Hireling settings", Filter = "Hireling settings (*.json)|*.json", FileName = $"Hireling-settings-{DateTime.Now:yyyy-MM-dd}.json" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        // Portable mode keeps the live settings next to the exe, one click away in this window.
        if (Path.GetFullPath(d.FileName).Equals(Path.GetFullPath(ConfigStore.ConfigPath), StringComparison.OrdinalIgnoreCase)) { Log("That's Hireling's own settings file. Pick another name for the export."); return; }
        try
        {
            ConfigStore.WriteSafely(d.FileName, ConfigBackup.Export(_cfg, ask.WithoutPasswords));
            Log($"Settings exported to {d.FileName} {(ask.WithoutPasswords ? "without passwords. Login names and notes are in it, so only share it with people you trust." : "with your passwords, which only work on this PC and Windows login.")}");
        }
        catch (Exception ex) { Log($"Couldn't export: {ex.Message}"); }
    }

    void ImportSettings(string? folder)
    {
        if (_cts != null) { Log("Hireling is busy launching or updating. Try again when it's done."); return; }
        if (folder != null && ConfigBackup.List(folder).Count == 0) { Log("There are no automatic backups yet. Hireling makes them as you use it."); return; }
        using var d = new OpenFileDialog { Title = folder == null ? "Import Hireling settings" : "Pick a backup (the name is its date and time)", Filter = "Hireling settings (*.json)|*.json" };
        if (folder != null) d.InitialDirectory = folder;
        if (d.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var from = ConfigBackup.ReadImport(d.FileName);
            if (MessageBox.Show(this, $"Replace your current settings with this file?\n\n{from.Accounts.Count} accounts, {from.Characters.Count} characters, {from.Groups.Count} saved parties, {from.Timers.Count} timers\n\n" +
                    "What you have now is backed up first, so you can go back with Restore a backup.", "Import settings", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            ImportNow(from);
        }
        catch (Exception ex)
        {
            Log($"Nothing was imported: {ex.Message}");
            MessageBox.Show(this, $"Nothing was changed.\n\n{ex.Message}", "Import settings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    void ImportNow(AppConfig from)
    {
        // If the current settings can't be saved and backed up, stop here with nothing changed.
        ConfigStore.Save(_cfg);
        ConfigBackup.Copy(ConfigStore.ConfigPath, TimeSpan.Zero);
        var r = ConfigBackup.Apply(_cfg, from);
        ConfigStore.Save(_cfg);

        _ticked.Clear();
        _filter.Text = "";
        LoadSettingsUi(); RefreshAccounts(); RefreshSetups(); RefreshGroups(); RefreshCharacters(); RefreshTimers();
        _lamLight.Visible = _cfg.ShowLamannia;
        SetLogCollapsed(_cfg.LogCollapsed, save: false);
        _cycler.Register(Handle, quiet: true);
        DdoLayout.UseGameFolder(_cfg.GameDirectory);
        _ = LoadServersAsync(refresh: true);
        _ = RefreshBonusesAsync();
        Log($"Settings imported: {_cfg.Accounts.Count} accounts, {_cfg.Characters.Count} characters, {_cfg.Groups.Count} saved parties. Your previous settings are in {ConfigBackup.Folder}");
        if (r.KeptPasswords > 0) Log($"  Kept the password you already had for {r.KeptPasswords} account(s).");
        if (r.MissingPasswords > 0) Log($"  {r.MissingPasswords} account(s) need a password. Open them on the Accounts tab and type it.");
        foreach (var n in r.Notes) Log("  " + n);
    }
}
