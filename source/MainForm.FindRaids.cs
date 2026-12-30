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
            var (found, notes) = await RaidFinder.FindAsync(_cfg, _raids, cts.Token);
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

    void LogFoundRaids(IReadOnlyList<FoundRaid> chosen)
    {
        // Characters who finished the same raid within half an hour of each other ran it together.
        foreach (var raid in chosen.GroupBy(f => f.Raid, StringComparer.OrdinalIgnoreCase))
        {
            var run = new List<FoundRaid>();
            foreach (var f in raid.OrderBy(f => f.FinishedUtc))
            {
                if (run.Count > 0 && f.FinishedUtc - run[^1].FinishedUtc > TimeSpan.FromMinutes(30)) { LogRun(run); run = new(); }
                run.Add(f);
            }
            LogRun(run);
        }
        Save(); RefreshTimers(); RefreshInGame();
    }

    void LogRun(List<FoundRaid> run)
    {
        // A run that's already in the history only gets its timer corrected.
        var fresh = run.Where(f => RaidFinder.AlreadyLogged(f, _raids) == null).ToList();
        if (fresh.Count > 0)
        {
            var who = fresh.Select(f => f.Character).ToList();
            var party = _cfg.Groups.FirstOrDefault(g => who.Select(c => c.Id).ToHashSet().SetEquals(g.CharacterIds))?.Name ?? "";
            LogRaid(run[0].Raid, who, fresh[^1].FinishedUtc, RaidNames.Lockout.TotalHours, party);
        }
        foreach (var f in run)
        {
            // Everyone keeps their own time. The game's list is exact, so it wins over any timer that's there.
            bool Mine(GameTimer t) => t.CharacterId == f.Character.Id && RaidNames.Same(t.Name, f.Raid);
            if (!f.FromGame && _cfg.Timers.Any(t => Mine(t) && t.EndsUtc > f.ReadyUtc.AddMinutes(30))) continue;
            _cfg.Timers.RemoveAll(Mine);
            PutTimer(f.Character.Id, f.Raid, (int)RaidNames.Lockout.TotalMinutes, f.FinishedUtc);
        }
        if (run.Except(fresh).Any(f => f.FromGame)) Log($"Timer corrected from the game: {run[0].Raid}.");
    }
}
