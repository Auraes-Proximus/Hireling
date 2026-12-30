using System.Text.Json;
using System.Text.RegularExpressions;

namespace DDOLauncher;

/// <summary>Automatic copies of config.json, and moving settings between files.</summary>
static class ConfigBackup
{
    public const int Keep = 10;

    /// <summary>Hireling saves many times an hour (every launch, timer and setting), so a copy per save would push
    /// everything older than a few minutes out of the last ten. One per four hours of use reaches back days.</summary>
    public static readonly TimeSpan SaveGap = TimeSpan.FromHours(4);

    public static string Folder => Path.Combine(Path.GetDirectoryName(ConfigStore.ConfigPath)!, "backups");

    /// <summary>Our own backups, newest first. Other files in the folder are never listed or deleted.</summary>
    public static List<string> List(string folder)
    {
        if (!Directory.Exists(folder)) return new();
        return Directory.GetFiles(folder, "config-*.json")
            .Where(f => Regex.IsMatch(Path.GetFileName(f), @"^config-\d{8}-\d{6}-\d{3}\.json$", RegexOptions.IgnoreCase))
            .OrderByDescending(f => Path.GetFileNameWithoutExtension(f), StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Copies the settings file that's about to be replaced, unless the last copy is recent or the same. Never stops a save.</summary>
    public static void Before(string configPath, TimeSpan gap)
    {
        try { Copy(configPath, gap); } catch { }
    }

    /// <summary>Makes the copy; null if there was nothing (new) to copy. Throws if it can't be written.</summary>
    public static string? Copy(string configPath, TimeSpan gap)
    {
        if (!File.Exists(configPath)) return null;
        var folder = Path.Combine(Path.GetDirectoryName(configPath)!, "backups");
        var last = List(folder).FirstOrDefault();
        if (last != null && gap > TimeSpan.Zero && (DateTime.UtcNow - File.GetLastWriteTimeUtc(last)).Duration() < gap) return null;
        var text = File.ReadAllText(configPath);
        if (last != null && File.ReadAllText(last) == text) return null;
        ConfigStore.Parse(text);   // a damaged file must not push out a good copy
        Directory.CreateDirectory(folder);
        var at = DateTime.Now;
        string Name() => Path.Combine(folder, $"config-{at:yyyyMMdd-HHmmss-fff}.json");   // sorts by age
        while (File.Exists(Name())) at = at.AddMilliseconds(1);
        var target = Name();
        ConfigStore.WriteSafely(target, text);
        foreach (var old in List(folder).Skip(Keep)) try { File.Delete(old); } catch { }
        return target;
    }

    /// <summary>The newest backup that can still be read, for when config.json can't.</summary>
    public static (string Path, AppConfig Config)? NewestGood()
    {
        foreach (var f in List(Folder))
            try { return (f, ConfigStore.Parse(File.ReadAllText(f))); } catch { }
        return null;
    }

    // ---------- Export and import ----------

    /// <summary>Settings as text for a file you keep or share. Passwords are the only secret Hireling stores; login tickets are never saved.</summary>
    public static string Export(AppConfig cfg, bool withoutPasswords)
    {
        Profiles.Capture(cfg);
        var copy = ConfigStore.Parse(ConfigStore.ToJson(cfg));
        copy.Running.Clear();   // which games are open right now means nothing elsewhere
        if (withoutPasswords) foreach (var a in copy.Accounts) a.ProtectedPassword = "";
        return ConfigStore.ToJson(copy);
    }

    /// <summary>Reads an exported or backup file. Throws with a plain explanation if it isn't one.</summary>
    public static AppConfig ReadImport(string path)
    {
        string text = File.ReadAllText(path);
        try
        {
            using (var doc = JsonDocument.Parse(text))
            {
                var root = doc.RootElement;
                // "{}" is valid JSON too, and would wipe everything.
                if (root.ValueKind != JsonValueKind.Object || !IsList(root, nameof(AppConfig.Accounts)) || !IsList(root, nameof(AppConfig.Characters)))
                    throw new InvalidDataException("That file isn't Hireling settings.");
            }
            return ConfigStore.Parse(text);
        }
        catch (JsonException ex) { throw new InvalidDataException("That file is damaged or isn't Hireling settings.", ex); }
        static bool IsList(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array;
    }

    public sealed record Report(int KeptPasswords, int MissingPasswords, List<string> Notes);

    /// <summary>Replaces everything in <paramref name="live"/> with the imported settings, except what only makes sense on this PC.</summary>
    public static Report Apply(AppConfig live, AppConfig from)
    {
        var notes = new List<string>();
        int kept = 0, missing = 0;
        foreach (var a in from.Accounts)
        {
            // Passwords only unlock on the PC and Windows login that saved them.
            if (a.HasPassword) try { a.GetPassword(); continue; } catch { a.ProtectedPassword = ""; }
            var mine = live.Accounts.FirstOrDefault(x => x.HasPassword && x.Username.Equals(a.Username, StringComparison.OrdinalIgnoreCase));
            if (mine != null) { a.ProtectedPassword = mine.ProtectedPassword; kept++; } else missing++;
        }

        // Games that are open now stay known, under the imported ids, so nobody gets logged in twice.
        from.Running = live.Running;
        foreach (var r in from.Running)
        {
            var user = live.FindAccount(r.AccountId)?.Username;
            var acct = from.Accounts.FirstOrDefault(a => user != null && a.Username.Equals(user, StringComparison.OrdinalIgnoreCase));
            if (acct == null) continue;
            var name = live.FindCharacter(r.CharacterId)?.Name;
            r.CharacterId = (from.FindCharacter(r.CharacterId) ?? from.Characters.FirstOrDefault(c => c.AccountId == acct.Id && c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))?.Id ?? r.CharacterId;
            r.AccountId = acct.Id;
        }

        // A shared file must not be able to choose where Hireling's own updates come from.
        if (from.UpdateRepo != live.UpdateRepo) { from.UpdateRepo = live.UpdateRepo; notes.Add("Kept your own \"Get updates from\" setting."); }
        from.SeenNotice = live.SeenNotice;
        // Finding raids is something each person turns on for themselves.
        if (from.FindRaidsOnline && !live.FindRaidsOnline || from.FindRaidsInGame && !live.FindRaidsInGame)
            notes.Add("Finding raids stays as you had it. You can turn it on under Settings > Finding raids.");
        from.FindRaidsOnline = live.FindRaidsOnline;
        from.FindRaidsInGame = live.FindRaidsInGame;

        // Folders from another PC: keep the ones that work here.
        var known = live.Characters.SelectMany(c => new[] { c.GameDirectory, c.PrefsFile }).Append(live.GameDirectory).Append(live.LamanniaDirectory)
            .Where(p => p != "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool Usable(string p) => p == "" || known.Contains(p) || OnThisPc(p) && Directory.Exists(p);
        if (from.GameDirectory == "" || !Usable(from.GameDirectory))
        {
            if (from.GameDirectory != "") notes.Add($"The game folder in that file isn't on this PC, so yours was kept ({(live.GameDirectory == "" ? "none set" : live.GameDirectory)}).");
            from.GameDirectory = live.GameDirectory;
        }
        if (!Usable(from.LamanniaDirectory)) from.LamanniaDirectory = live.LamanniaDirectory;
        int dropped = 0, prefs = 0;
        foreach (var c in from.Characters)
        {
            if (!Usable(c.GameDirectory)) { c.GameDirectory = ""; dropped++; }
            if (c.PrefsFile != "" && !known.Contains(c.PrefsFile) && !SafePrefs(c.PrefsFile)) { c.PrefsFile = ""; prefs++; }
        }
        if (dropped > 0) notes.Add($"Cleared {dropped} character game folder(s) that don't exist on this PC.");
        if (prefs > 0) notes.Add($"Cleared {prefs} character preferences file(s): they have to be .ini files in a folder inside your Documents. You can pick them again under Edit character.");

        foreach (var p in typeof(AppConfig).GetProperties().Where(p => p.CanWrite)) p.SetValue(live, p.GetValue(from));
        return new Report(kept, missing, notes);
    }

    /// <summary>Launching a character can write to its preferences file, so an imported one may only be an .ini file inside Documents, where DDO keeps its own.</summary>
    internal static bool SafePrefs(string path)
    {
        try
        {
            var typed = Environment.ExpandEnvironmentVariables(path.Trim());
            if (!OnThisPc(typed)) return false;
            var full = Path.GetFullPath(typed);   // works out any ".." first
            var documents = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)).TrimEnd('\\') + "\\";
            return full.StartsWith(documents, StringComparison.OrdinalIgnoreCase) && full.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)
                && full.IndexOf(':', 2) < 0 && Directory.Exists(Path.GetDirectoryName(full));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { return false; }
    }

    /// <summary>A plain drive path like C:\Games. Network paths are out: just checking one can send your Windows login name to that server.</summary>
    static bool OnThisPc(string p) => Regex.IsMatch(p, @"^[A-Za-z]:[\\/]");
}
