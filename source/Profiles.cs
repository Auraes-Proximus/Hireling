namespace DDOLauncher;

/// <summary>
/// Named window setups ("Dual monitor raid", "Laptop"). The active setup's spots are the ones on the characters,
/// so launching and "Remember window spots" work exactly as before; switching swaps them with the stored ones.
/// </summary>
static class Profiles
{
    public const string DefaultName = "Default";

    public static PlacementProfile? Find(AppConfig cfg, string name) =>
        cfg.Profiles.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Settings from before window setups existed: what's there becomes "Default".</summary>
    public static void EnsureOne(AppConfig cfg)
    {
        cfg.Profiles.RemoveAll(p => string.IsNullOrWhiteSpace(p.Name));
        cfg.Profiles = cfg.Profiles.DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (Find(cfg, cfg.ActiveProfile) is { } active) { cfg.ActiveProfile = active.Name; return; }
        // The spots on the characters belong to no stored setup, so keep them as one of their own.
        var name = DefaultName;
        for (int i = 2; Find(cfg, name) != null; i++) name = $"{DefaultName} {i}";
        cfg.Profiles.Insert(0, new PlacementProfile { Name = name });
        cfg.ActiveProfile = name;
        Capture(cfg);
    }

    /// <summary>Copies the characters' current window choices into the active setup.</summary>
    public static void Capture(AppConfig cfg)
    {
        if (Find(cfg, cfg.ActiveProfile) is { } p) p.Spots = cfg.Characters.DistinctBy(c => c.Id).ToDictionary(c => c.Id, WindowSpot.From);
    }

    /// <summary>Makes another setup active. A character it doesn't know yet keeps the window choices it has.</summary>
    public static void Switch(AppConfig cfg, string name)
    {
        if (Find(cfg, name) is not { } to) return;
        Capture(cfg);
        Load(cfg, to);
    }

    static void Load(AppConfig cfg, PlacementProfile to)
    {
        cfg.ActiveProfile = to.Name;
        foreach (var c in cfg.Characters)
            if (to.Spots.TryGetValue(c.Id, out var s)) s.ApplyTo(c);
    }

    /// <summary>Saves the current spots under a name and makes that the active setup. The one you were on keeps its spots too.</summary>
    public static void SaveAs(AppConfig cfg, string name)
    {
        Capture(cfg);
        if (Find(cfg, name) is { } old) name = old.Name; else cfg.Profiles.Add(new PlacementProfile { Name = name });
        cfg.ActiveProfile = name;
        Capture(cfg);
    }

    public static bool Rename(AppConfig cfg, string name)
    {
        if (Find(cfg, cfg.ActiveProfile) is not { } p) return false;
        if (Find(cfg, name) is { } other && other != p) return false;
        p.Name = cfg.ActiveProfile = name;
        return true;
    }

    /// <summary>Deletes the active setup and switches to the first one left. The last one can't be deleted.</summary>
    public static bool DeleteActive(AppConfig cfg)
    {
        if (cfg.Profiles.Count < 2 || Find(cfg, cfg.ActiveProfile) is not { } p) return false;
        cfg.Profiles.Remove(p);
        Load(cfg, cfg.Profiles[0]);
        return true;
    }
}
