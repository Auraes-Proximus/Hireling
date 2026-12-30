namespace DDOLauncher;

/// <summary>Find raids: optional, off by default. Suggests raids to log from DDO Audit and the game's /quest list.</summary>
sealed partial class MainForm
{
    readonly DarkCheckBox _raidsOnline = new() { Text = "Find recent raids on DDO Audit (ddoaudit.com)" };
    readonly DarkCheckBox _raidsInGame = new() { Text = "Read raid timers from the game's /quest list" };
    RoundButton _findRaids = null!;
    bool _findingRaids;

    RoundButton BuildFindRaidsButton()
    {
        _findRaids = Ui.Btn("Find raids...", async (_, _) => await FindRaidsAsync(), glyph: Icons.Search);
        _tips.SetToolTip(_findRaids, "Looks for raids your characters did and lets you pick which to log.");
        ShowFindRaidsButton();
        return _findRaids;
    }

    void ShowFindRaidsButton() => _findRaids.Visible = _cfg.FindRaidsOnline || _cfg.FindRaidsInGame;

    async Task FindRaidsAsync()
    {
        if (_findingRaids) return;
        if (_cfg.Characters.Count == 0) { Log("Add a character on the Party tab first."); return; }
        _findingRaids = true;
        _findRaids.Enabled = false;
        SetStatus("Looking for raids...");
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            var (found, notes) = await RaidFinder.FindAsync(_cfg, cts.Token);
            if (IsDisposed) return;
            SetStatus("");
            if (found.Count == 0)
            {
                MessageBox.Show(this, "No new raids found." + (notes.Count > 0 ? "\n\n" + string.Join("\n", notes) : " Any that turned up already have a timer."), "Find raids", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using var d = new FoundRaidsDialog(found, notes);
            if (d.ShowDialog(this) == DialogResult.OK) LogFoundRaids(d.Chosen);
        }
        catch (OperationCanceledException) { Log("Finding raids took too long. Try again later."); }
        catch (Exception ex) { Log($"Couldn't look for raids: {ex.Message}"); }
        finally
        {
            _findingRaids = false;
            if (!IsDisposed) { _findRaids.Enabled = true; SetStatus(""); }
        }
    }

    void LogFoundRaids(IReadOnlyList<FoundRaid> raids)
    {
        foreach (var f in raids)
        {
            _cfg.Timers.RemoveAll(t => t.CharacterId == f.Character.Id && RaidNames.Same(t.Name, f.Raid));
            _cfg.Timers.Add(new GameTimer { CharacterId = f.Character.Id, Name = f.Raid, Minutes = (int)RaidNames.Lockout.TotalMinutes, EndsUtc = f.ReadyUtc });
        }
        Save(); RefreshTimers(); RefreshInGame();
        Log($"Logged {raids.Count} raid{(raids.Count == 1 ? "" : "s")}.");
    }
}
