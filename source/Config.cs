using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DDOLauncher;

public sealed class AppConfig
{
    public int ConfigVersion { get; set; }
    public string GameDirectory { get; set; } = "";
    public bool Prefer64Bit { get; set; } = true;
    public string DefaultServer { get; set; } = "";
    public string Language { get; set; } = "English";
    public int LaunchDelaySeconds { get; set; } = 8;
    public bool RenameWindows { get; set; } = true;
    public bool UpdateBeforeLaunch { get; set; } = false;
    public bool PatchHighRes { get; set; } = true;
    /// <summary>Server shown on the status light. Empty = the default server.</summary>
    public string StatusServer { get; set; } = "";
    public bool ShowLamannia { get; set; } = true;
    public string CycleHotkey { get; set; } = "Ctrl+Tab";
    public bool JumpHotkeys { get; set; } = true;
    public bool SeenNotice { get; set; }
    /// <summary>The Adventure log is open. Folded into the bar at the bottom otherwise.</summary>
    public bool LogOpen { get; set; }
    /// <summary>Show the details of the highlighted character next to the Party list.</summary>
    public bool ShowDetails { get; set; } = true;
    /// <summary>Colour theme (a Palette Id). Empty = the default, Lantern.</summary>
    public string Theme { get; set; } = "";
    public bool ShowBonusDays { get; set; } = true;
    public bool MinimizeToTray { get; set; } = true;
    public bool CloseToTray { get; set; }
    public bool CheckForUpdates { get; set; } = true;
    /// <summary>GitHub "owner/repository" to look for new versions in. Empty = use the one built into Hireling.</summary>
    public string UpdateRepo { get; set; } = "";
    /// <summary>Let Find raids ask ddoaudit.com about your characters. Off unless you turn it on.</summary>
    public bool FindRaidsOnline { get; set; }
    /// <summary>Let Find raids read the /quest list from a picture of the game window. Off unless you turn it on.</summary>
    public bool FindRaidsInGame { get; set; }
    public List<GameTimer> Timers { get; set; } = new();
    /// <summary>Timer names you've used, with their length in minutes, offered next time.</summary>
    public Dictionary<string, int> TimerPresets { get; set; } = new();
    public GameCloseAction OnGameClose { get; set; } = GameCloseAction.AskIfCrashed;
    /// <summary>Optional Lamannia (test server) install folder.</summary>
    public string LamanniaDirectory { get; set; } = "";
    public List<Account> Accounts { get; set; } = new();
    public List<CharacterEntry> Characters { get; set; } = new();
    public List<LaunchGroup> Groups { get; set; } = new();
    /// <summary>Named window setups. The active one's spots live on the characters themselves; the others wait here.</summary>
    public List<PlacementProfile> Profiles { get; set; } = new();
    public string ActiveProfile { get; set; } = "";
    /// <summary>Key that opens "Log raid" while a game is in front. Empty = off.</summary>
    public string RaidLogHotkey { get; set; } = "";
    public List<RunningClient> Running { get; set; } = new();

    /// <summary>Live clients only (drops ones that have closed). A copy, so it's safe to loop over.</summary>
    public List<RunningClient> LiveClients()
    {
        Running.RemoveAll(r => !r.IsAlive());
        return Running.ToList();
    }

    public Account? FindAccount(string id) => Accounts.FirstOrDefault(a => a.Id == id);
    public CharacterEntry? FindCharacter(string id) => Characters.FirstOrDefault(c => c.Id == id);
}

public sealed class Account
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Username { get; set; } = "";
    /// <summary>Password encrypted with Windows DPAPI (current user), base64.</summary>
    public string ProtectedPassword { get; set; } = "";
    /// <summary>GLS subscription Name to use. Empty = the account's only/first DDO subscription.</summary>
    public string Subscription { get; set; } = "";
    public string SubscriptionLabel { get; set; } = "";

    [JsonIgnore] public bool HasPassword => !string.IsNullOrEmpty(ProtectedPassword);

    public string GetPassword() => Secret.Unprotect(ProtectedPassword);
    public void SetPassword(string plain) => ProtectedPassword = Secret.Protect(plain);

    public override string ToString() => Username;
}

public sealed class CharacterEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>Character name to log straight into. Empty = stop at character select.</summary>
    public string Name { get; set; } = "";
    public string AccountId { get; set; } = "";
    /// <summary>Server name. Empty = the default server from Settings.</summary>
    public string Server { get; set; } = "";
    /// <summary>Game window title. Empty = "DDO - name".</summary>
    public string WindowTitle { get; set; } = "";
    /// <summary>Optional UserPreferences.ini to use (window size/position per client).</summary>
    public string PrefsFile { get; set; } = "";
    /// <summary>Optional game folder override (e.g. a Lamannia install).</summary>
    public string GameDirectory { get; set; } = "";
    /// <summary>Window mode for this character; GameSetting leaves the preferences file alone.</summary>
    public DisplayMode DisplayMode { get; set; } = DisplayMode.GameSetting;
    /// <summary>Windowed size like "1600x900" (only used with Windowed). Empty = keep.</summary>
    public string WindowSize { get; set; } = "";
    /// <summary>Where to put the game window after launch (windowed mode).</summary>
    public PlacementKind Placement { get; set; } = PlacementKind.None;
    /// <summary>Monitor number (0 = first, left to right) for the preset placements.</summary>
    public int Monitor { get; set; }
    /// <summary>Where that monitor is ("x,y,width,height"). The number alone changes meaning when a monitor is added or moved.</summary>
    public string MonitorArea { get; set; } = "";
    /// <summary>Exact window rectangle (screen pixels) for PlacementKind.Custom.</summary>
    public int X { get; set; }
    public int Y { get; set; }
    public int W { get; set; }
    public int H { get; set; }

    /// <summary>Your own labels, e.g. "raid ready", "needs TR".</summary>
    public List<string> Tags { get; set; } = new();
    /// <summary>Anything you want to remember about this character. Can be several lines.</summary>
    public string Notes { get; set; } = "";

    [JsonIgnore] public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "(character select)" : Name;
}

/// <summary>One character's window choices, as kept in a window setup.</summary>
public sealed class WindowSpot
{
    public DisplayMode DisplayMode { get; set; }
    public string WindowSize { get; set; } = "";
    public PlacementKind Placement { get; set; }
    public int Monitor { get; set; }
    public string MonitorArea { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    public int W { get; set; }
    public int H { get; set; }

    public static WindowSpot From(CharacterEntry c) => new()
    {
        DisplayMode = c.DisplayMode, WindowSize = c.WindowSize, Placement = c.Placement, Monitor = c.Monitor, MonitorArea = c.MonitorArea, X = c.X, Y = c.Y, W = c.W, H = c.H,
    };

    public void ApplyTo(CharacterEntry c)
    {
        c.DisplayMode = DisplayMode; c.WindowSize = WindowSize; c.Placement = Placement; c.Monitor = Monitor; c.MonitorArea = MonitorArea;
        c.X = X; c.Y = Y; c.W = W; c.H = H;
    }
}

/// <summary>A named window setup, e.g. "Dual monitor raid": a window spot for each character.</summary>
public sealed class PlacementProfile
{
    public string Name { get; set; } = "";
    /// <summary>Character id to window spot.</summary>
    public Dictionary<string, WindowSpot> Spots { get; set; } = new();
}

/// <summary>A countdown you start yourself (raid timer, daily quest, etc.).</summary>
public sealed class GameTimer
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string CharacterId { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime EndsUtc { get; set; }
    /// <summary>Full length, so "Restart" can run it again.</summary>
    public int Minutes { get; set; }
    /// <summary>Already told you it finished.</summary>
    public bool Notified { get; set; }
    [JsonIgnore] public TimeSpan Left => EndsUtc - DateTime.UtcNow;
    [JsonIgnore] public bool Done => Left <= TimeSpan.Zero;

    public static string Short(TimeSpan t)
    {
        if (t <= TimeSpan.Zero) return "ready";
        if (t.TotalDays >= 1) return $"{(int)t.TotalDays}d {t.Hours}h";
        if (t.TotalHours >= 1) return $"{(int)t.TotalHours}h {t.Minutes}m";
        return $"{Math.Max(1, (int)Math.Ceiling(t.TotalMinutes))}m";
    }
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DisplayMode { GameSetting, Windowed, FullScreenWindowed, FullScreen }

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PlacementKind { None, Full, LeftHalf, RightHalf, TopLeft, TopRight, BottomLeft, BottomRight, Custom }

/// <summary>A client this launcher started, so we never log the same account in twice.</summary>
public enum GameCloseAction { Nothing, AskIfCrashed, AskAlways, RelaunchIfCrashed }

public sealed class RunningClient
{
    public string AccountId { get; set; } = "";
    public string CharacterId { get; set; } = "";
    public int Pid { get; set; }
    public DateTime StartedUtc { get; set; }

    public bool IsAlive()
    {
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById(Pid);
            if (p.HasExited) return false;
            if (!p.ProcessName.StartsWith("dndclient", StringComparison.OrdinalIgnoreCase)) return false;
            return Math.Abs((p.StartTime.ToUniversalTime() - StartedUtc).TotalSeconds) < 30;
        }
        catch { return false; }
    }
}

public sealed class LaunchGroup
{
    public string Name { get; set; } = "";
    public List<string> CharacterIds { get; set; } = new();
    public override string ToString() => Name;
}

public static class Secret
{
    static readonly byte[] Entropy = Encoding.UTF8.GetBytes("DDOLauncher.v1");

    public static string Protect(string plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";
        var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(bytes);
    }

    public static string Unprotect(string protectedB64)
    {
        if (string.IsNullOrEmpty(protectedB64)) return "";
        var bytes = ProtectedData.Unprotect(Convert.FromBase64String(protectedB64), Entropy, DataProtectionScope.CurrentUser);
        return Encoding.UTF8.GetString(bytes);
    }
}

public static class ConfigStore
{
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>Portable mode: a config.json next to the exe wins over %APPDATA%.</summary>
    public static string ConfigPath
    {
        get
        {
            var portable = Path.Combine(AppContext.BaseDirectory, "config.json");
            if (File.Exists(portable)) return portable;
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var path = Path.Combine(appData, "Hireling", "config.json");
            // One-time move from the pre-rename folder.
            var old = Path.Combine(appData, "DDOLauncher", "config.json");
            if (!File.Exists(path) && File.Exists(old))
            {
                try { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.Copy(old, path); } catch { }
            }
            return path;
        }
    }

    public static AppConfig Load()
    {
        var path = ConfigPath;
        if (!File.Exists(path)) { var fresh = new AppConfig(); Profiles.EnsureOne(fresh); return fresh; }
        return Parse(File.ReadAllText(path));
    }

    public static string ToJson(AppConfig cfg) => JsonSerializer.Serialize(cfg, Options);

    /// <summary>Reads settings text, fills in anything missing and brings older files up to date. Throws if it isn't valid.</summary>
    public static AppConfig Parse(string json)
    {
        var cfg = JsonSerializer.Deserialize<AppConfig>(json, Options) ?? throw new JsonException("The settings file is empty.");
        Tidy(cfg);
        Profiles.EnsureOne(cfg);
        foreach (var c in cfg.Characters)
        {
            var spot = WindowSpot.From(c);
            if (Placement.FixFullscreen(spot) | Placement.RememberMonitor(spot)) spot.ApplyTo(c);
        }
        foreach (var p in cfg.Profiles)
            foreach (var spot in p.Spots.Values) { Placement.FixFullscreen(spot); Placement.RememberMonitor(spot); }
        if (cfg.ConfigVersion < 2)
        {
            // Earlier builds could save these two as off by accident while loading the settings screen.
            cfg.PatchHighRes = true;
            cfg.RenameWindows = true;
        }
        cfg.ConfigVersion = 2;
        return cfg;
    }

    /// <summary>A hand-edited or damaged file can hold nulls where the rest of Hireling expects text or lists.</summary>
    static void Tidy(AppConfig cfg)
    {
        NoNullText(cfg);
        cfg.Timers = Clean(cfg.Timers); cfg.Accounts = Clean(cfg.Accounts); cfg.Characters = Clean(cfg.Characters);
        cfg.Groups = Clean(cfg.Groups); cfg.Running = Clean(cfg.Running); cfg.Profiles = Clean(cfg.Profiles);
        cfg.TimerPresets = (cfg.TimerPresets ?? new()).Where(p => p.Value >= 0).ToDictionary(p => p.Key, p => p.Value);
        cfg.LaunchDelaySeconds = Math.Clamp(cfg.LaunchDelaySeconds, 0, 120);   // the same limits as in Settings
        foreach (var c in cfg.Characters) c.Tags = (c.Tags ?? new()).Where(t => t != null).ToList();
        foreach (var g in cfg.Groups) g.CharacterIds = (g.CharacterIds ?? new()).Where(i => i != null).ToList();
        foreach (var p in cfg.Profiles)
        {
            p.Spots = (p.Spots ?? new()).Where(s => s.Value != null).ToDictionary(s => s.Key, s => s.Value);
            foreach (var s in p.Spots.Values) NoNullText(s);
        }
    }

    static List<T> Clean<T>(List<T>? list) where T : class
    {
        var kept = (list ?? new()).Where(x => x != null).ToList();
        kept.ForEach(NoNullText);
        return kept;
    }

    static void NoNullText(object o)
    {
        foreach (var p in o.GetType().GetProperties())
            if (p.PropertyType == typeof(string) && p.CanWrite && p.GetValue(o) == null) p.SetValue(o, "");
    }

    static readonly object SaveLock = new();

    public static void Save(AppConfig cfg)
    {
        lock (SaveLock) SaveCore(cfg);
    }

    static void SaveCore(AppConfig cfg)
    {
        var path = ConfigPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        ConfigBackup.Before(path, ConfigBackup.SaveGap);
        WriteSafely(path, ToJson(cfg));
    }

    /// <summary>Writes to a temporary file, makes sure it's really on the disk, then swaps it in, so a crash or power cut never leaves half a file.</summary>
    public static void WriteSafely(string path, string text)
    {
        var tmp = path + ".tmp";
        try
        {
            using (var fs = File.Create(tmp))
            {
                fs.Write(Encoding.UTF8.GetBytes(text));
                fs.Flush(flushToDisk: true);
            }
            File.Move(tmp, path, overwrite: true);
        }
        catch { try { File.Delete(tmp); } catch { } throw; }
    }
}
