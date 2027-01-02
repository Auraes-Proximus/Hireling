using System.Diagnostics;
using System.Text.RegularExpressions;

namespace DDOLauncher;

public sealed record GameServices(string GameDir, LocalLauncherConfig Local, DatacenterInfo Datacenter, Dictionary<string, string> Remote, DateTime FetchedAt);

/// <summary>Logs accounts in and starts game clients.</summary>
public sealed class GameLauncher(AppConfig cfg, Action<string> log)
{
    readonly Dictionary<string, GameServices> _cache = new(StringComparer.OrdinalIgnoreCase);

    public async Task<GameServices> GetServicesAsync(string gameDir, CancellationToken ct, bool refresh = false)
    {
        if (!refresh && _cache.TryGetValue(gameDir, out var hit) && DateTime.UtcNow - hit.FetchedAt < TimeSpan.FromMinutes(3))
            return hit;
        var local = LocalLauncherConfig.Read(gameDir);
        var dc = await Gls.GetDatacenterAsync(local, ct);
        var remote = await Gls.GetLauncherConfigAsync(dc.LauncherConfigUrl, ct);
        var svc = new GameServices(gameDir, local, dc, remote, DateTime.UtcNow);
        _cache[gameDir] = svc;
        return svc;
    }

    public string GameDirFor(CharacterEntry ch) =>
        string.IsNullOrWhiteSpace(ch.GameDirectory) ? cfg.GameDirectory : ch.GameDirectory;

    public async Task<List<Subscription>> TestLoginAsync(string username, string password, string gameDir, CancellationToken ct)
    {
        var svc = await GetServicesAsync(gameDir, ct);
        var login = await Gls.LoginAccountAsync(svc.Datacenter.AuthServer, username, password, ct);
        return login.Subscriptions.Where(s => s.Game.Equals(svc.Local.GameName, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <param name="retry">Try again when DDO's servers hiccup. Off once an earlier character has already used up its tries.</param>
    public async Task<Process> LaunchAsync(CharacterEntry ch, CancellationToken ct, bool retry = true)
    {
        var account = cfg.FindAccount(ch.AccountId) ?? throw new LauncherException($"'{ch.DisplayName}' has no account set.");
        if (!account.HasPassword) throw new LauncherException($"Account '{account.Username}' has no saved password.");
        var who = string.IsNullOrWhiteSpace(ch.Name) ? account.Username : $"{ch.Name} ({account.Username})";

        var live = cfg.LiveClients().FirstOrDefault(r => r.AccountId == account.Id);
        if (live != null)
        {
            var other = cfg.FindCharacter(live.CharacterId)?.DisplayName ?? "another character";
            throw new LauncherException($"Account '{account.Username}' is already in game ({other}). Close that game window first; logging in again would kick it.");
        }

        Task<T> Try<T>(string what, Func<Task<T>> step) => Retry.RunAsync(step, what, m => log($"{who}: {m}"), retry, ct);

        var gameDir = GameDirFor(ch);
        var svc = await Try("DDO's server list", () => GetServicesAsync(gameDir, ct));

        // World
        var serverName = string.IsNullOrWhiteSpace(ch.Server) ? cfg.DefaultServer : ch.Server;
        if (string.IsNullOrWhiteSpace(serverName)) throw new LauncherException("No server chosen. Pick a default server in Settings.");
        var world = FindWorld(svc.Datacenter.Worlds, serverName)
                    ?? throw new LauncherException($"Server '{serverName}' not found. Known: {string.Join(", ", svc.Datacenter.Worlds.Select(w => w.Name))}");

        // Login
        log($"{who}: logging in...");
        var password = account.GetPassword();
        var login = await Try("The login server", () => Gls.LoginAccountAsync(svc.Datacenter.AuthServer, account.Username, password, ct));
        var subs = login.Subscriptions.Where(s => s.Game.Equals(svc.Local.GameName, StringComparison.OrdinalIgnoreCase)).ToList();
        if (subs.Count == 0) throw new LauncherException($"Account '{account.Username}' has no DDO subscription.");
        Subscription sub;
        if (!string.IsNullOrWhiteSpace(account.Subscription))
        {
            sub = subs.FirstOrDefault(s => s.Name.Equals(account.Subscription, StringComparison.OrdinalIgnoreCase)
                                           || s.Description.Equals(account.Subscription, StringComparison.OrdinalIgnoreCase))
                  ?? throw new LauncherException($"Subscription '{account.Subscription}' not on account '{account.Username}'. Edit the account and pick again.");
        }
        else
        {
            sub = subs[0];
            if (subs.Count > 1) log($"{who}: account has {subs.Count} DDO subscriptions, using '{sub.Label}'. Pick one in the account settings to change this.");
        }

        // World status + queue
        var status = await Try(world.Name, () => Gls.GetWorldStatusAsync(world, svc.Local.DataCenterServiceUrl, ct));
        var queueUrl = Get(svc.Remote, "WorldQueue.LoginQueue.URL") ?? throw new LauncherException("Launcher config has no WorldQueue.LoginQueue.URL.");
        var queueParams = Get(svc.Remote, "WorldQueue.TakeANumber.Parameters") ?? "";
        var started = DateTime.UtcNow;
        long lastAhead = -1;
        while (true)
        {
            var (num, serving) = await Try("The login queue", () => Gls.TakeANumberAsync(queueUrl, queueParams, sub.Name, login.Ticket, status.QueueUrl, ct));
            if (num <= serving) break;
            var ahead = num - serving;
            if (ahead != lastAhead) log($"{who}: in login queue for {world.Name}, {ahead} ahead...");
            lastAhead = ahead;
            if (DateTime.UtcNow - started > TimeSpan.FromMinutes(30)) throw new LauncherException("Gave up after 30 minutes in the login queue.");
            await Task.Delay(2000, ct);
        }

        // Client
        var (exePath, is64) = ResolveClient(gameDir, svc.Remote);
        var args = BuildArgs(svc, world, status, sub.Name, login.Ticket);
        if (!string.IsNullOrWhiteSpace(ch.Name)) { args.Add("-u"); args.Add(ch.Name.Trim()); }
        if (!cfg.PatchHighRes) args.Add("--HighResOutOfDate");
        var prefs = PreparePrefs(ch, svc);
        if (prefs != null) { args.Add("--prefs"); args.Add(prefs); }

        var psi = new ProcessStartInfo(exePath) { WorkingDirectory = gameDir, UseShellExecute = false };
        foreach (var a in args) psi.ArgumentList.Add(a);
        var proc = Process.Start(psi) ?? throw new LauncherException("The game client didn't start.");
        log($"{who}: started {(is64 ? "64-bit" : "32-bit")} client on {world.Name}{ModeText(ch)}.");
        try
        {
            cfg.Running.RemoveAll(r => r.AccountId == account.Id);
            cfg.Running.Add(new RunningClient { AccountId = account.Id, CharacterId = ch.Id, Pid = proc.Id, StartedUtc = proc.StartTime.ToUniversalTime() });
            ConfigStore.Save(cfg);
        }
        catch { }

        string? winTitle = null;
        if (cfg.RenameWindows)
            winTitle = string.IsNullOrWhiteSpace(ch.WindowTitle)
                ? $"DDO - {(string.IsNullOrWhiteSpace(ch.Name) ? account.Username : ch.Name.Trim())}"
                : ch.WindowTitle.Trim();
        var target = PlacementFor(ch);
        if (target != null)
            log(ch.DisplayMode == DisplayMode.FullScreenWindowed ? $"{who}: will open on monitor {Placement.MonitorOf(ch) + 1}." : $"{who}: will move the window to {Placement.Describe(ch)}.");
        if (winTitle != null || target != null) WindowTools.Watch(proc, winTitle, target, log);
        return proc;
    }

    /// <summary>Window spot for this launch: exact/preset spot when windowed, whole monitor for borderless fullscreen.</summary>
    internal static Rectangle? PlacementFor(CharacterEntry ch)
    {
        if (ch.Placement == PlacementKind.None) return null;
        switch (ch.DisplayMode)
        {
            case DisplayMode.FullScreen: return null; // exclusive fullscreen can't be moved
            case DisplayMode.FullScreenWindowed:
                if (ch.Placement == PlacementKind.Custom) return null;
                var mons = Placement.Monitors();
                return mons.Length == 0 ? null : mons[Placement.MonitorOf(ch)].Bounds;
            default: return Placement.Target(ch);
        }
    }

    static string ModeText(CharacterEntry ch) => ch.DisplayMode switch
    {
        DisplayMode.Windowed => ", windowed",
        DisplayMode.FullScreenWindowed => ", fullscreen windowed",
        DisplayMode.FullScreen => ", fullscreen",
        _ => "",
    };

    /// <summary>
    /// Works out which preferences file the client should use and applies the character's window mode.
    /// The file always lives in the normal DDO documents folder, because the client also uses the
    /// prefs file's folder for keymaps and UI layouts.
    /// </summary>
    string? PreparePrefs(CharacterEntry ch, GameServices svc)
    {
        var own = string.IsNullOrWhiteSpace(ch.PrefsFile) ? null : Environment.ExpandEnvironmentVariables(ch.PrefsFile.Trim());
        if (ch.DisplayMode == DisplayMode.GameSetting) return own;

        var settingsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), svc.Local.DocumentFolder);
        var main = Path.Combine(settingsDir, "UserPreferences.ini");
        string target;
        if (own != null)
        {
            target = own; // the user's own per-character file: edit it in place
            if (!File.Exists(target) && File.Exists(main)) File.Copy(main, target);
        }
        else
        {
            // Fresh copy of the main settings each launch, with only the window mode changed.
            var safe = PrefsName(ch);
            target = Path.Combine(settingsDir, $"UserPreferences-{safe}.ini");
            Directory.CreateDirectory(settingsDir);
            if (File.Exists(main)) File.Copy(main, target, overwrite: true);
        }

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        switch (ch.DisplayMode)
        {
            case DisplayMode.Windowed: values["FullScreen"] = "False"; values["ScreenMode"] = "Windowed"; break;
            case DisplayMode.FullScreenWindowed: values["FullScreen"] = "False"; values["ScreenMode"] = "FullScreenWindowed"; break;
            case DisplayMode.FullScreen: values["FullScreen"] = "True"; values["ScreenMode"] = "FullScreen"; break;
        }
        var m = Regex.Match(ch.WindowSize ?? "", @"^\s*(\d{3,5})\s*[xX]\s*(\d{3,5})\s*$");
        if (ch.DisplayMode == DisplayMode.Windowed && m.Success)
            values["WindowedResolution"] = ((long.Parse(m.Groups[1].Value) << 16) | long.Parse(m.Groups[2].Value)).ToString();
        // Start it on the right monitor. Moving it there afterwards keeps the first monitor's shape and stretches the picture.
        if (ch.DisplayMode == DisplayMode.FullScreenWindowed && PlacementFor(ch) is { } whole
            && Placement.Monitors().FirstOrDefault(s => s.Bounds == whole) is { } monitor
            && DisplayOutputs.NumberFor(monitor) is var number && (number > 0 || monitor.Primary))
        {
            values["Resolution"] = $"{whole.Width}x{whole.Height}";
            IniFile.SetValues(target, "Render", new(StringComparer.OrdinalIgnoreCase) { ["DisplayAdapter"] = "0", ["DisplayOutput"] = number.ToString() });
        }
        IniFile.SetValues(target, "Display", values);
        return target;
    }

    static string FileSafe(string s) => string.Concat(s.Split(Path.GetInvalidFileNameChars()));
    static string SafePrefsName(CharacterEntry c) => FileSafe(c.Name.Trim() == "" ? c.Id : c.Name);

    /// <summary>The character's name. If others have the same name (say, on another server), every one of them also gets a bit of its
    /// own ID, so two games never share a settings file and moving characters in the list changes nothing.</summary>
    internal string PrefsName(CharacterEntry ch)
    {
        var safe = SafePrefsName(ch);
        bool shared = cfg.Characters.Any(c => c.Id != ch.Id && SafePrefsName(c).Equals(safe, StringComparison.OrdinalIgnoreCase));
        return shared ? $"{safe}-{FileSafe(ch.Id[..Math.Min(8, ch.Id.Length)])}" : safe;
    }

    static WorldInfo? FindWorld(List<WorldInfo> worlds, string name)
    {
        name = name.Trim();
        return worlds.FirstOrDefault(w => w.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
               ?? worlds.FirstOrDefault(w => StripTag(w.Name).Equals(StripTag(name), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>"Thrane [US]" -> "Thrane"</summary>
    public static string StripTag(string s) => Regex.Replace(s, @"\s*\[[^\]]*\]\s*$", "").Trim();

    static string? Get(Dictionary<string, string> d, string key) => d.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v : null;

    (string Path, bool Is64) ResolveClient(string gameDir, Dictionary<string, string> remote)
    {
        if (cfg.Prefer64Bit)
        {
            var f64 = Get(remote, "GameClient.WIN64.Filename") ?? "dndclient64.exe";
            foreach (var p in new[] { Path.Combine(gameDir, "x64", f64), Path.Combine(gameDir, f64) })
                if (File.Exists(p)) return (p, true);
            log("64-bit client not found, using 32-bit.");
        }
        foreach (var key in new[] { "GameClient.WIN32.Filename", "GameClient.WIN32Legacy.Filename", "GameClient.Filename" })
        {
            var f = Get(remote, key);
            if (f != null && File.Exists(Path.Combine(gameDir, f))) return (Path.Combine(gameDir, f), false);
        }
        var fallback = Path.Combine(gameDir, "dndclient.exe");
        if (File.Exists(fallback)) return (fallback, false);
        throw new LauncherException($"Couldn't find the DDO game client (dndclient64.exe / dndclient.exe) in '{gameDir}'.");
    }

    List<string> BuildArgs(GameServices svc, WorldInfo world, WorldStatus status, string subscription, string ticket)
    {
        var template = Get(svc.Remote, "GameClient.WIN64.ArgTemplate")
                       ?? Get(svc.Remote, "GameClient.WIN32.ArgTemplate")
                       ?? Get(svc.Remote, "GameClient.ArgTemplate")
                       ?? "-a {SUBSCRIPTION} -h {LOGIN} --glsticketdirect {GLS} --chatserver {CHAT} --rodat on --language {LANG} --gametype DDO --authserverurl {AUTHSERVERURL} --glsticketlifetime {GLSTICKETLIFETIME}";

        var values = new Dictionary<string, string?>
        {
            ["{SUBSCRIPTION}"] = subscription,
            ["{LOGIN}"] = status.LoginServer,
            ["{GLS}"] = ticket,
            ["{CHAT}"] = world.ChatServerUrl,
            ["{LANG}"] = string.IsNullOrWhiteSpace(cfg.Language) ? "English" : cfg.Language,
            ["{CRASHRECEIVER}"] = Get(svc.Remote, "GameClient.Arg.crashreceiver"),
            ["{UPLOADTHROTTLE}"] = Get(svc.Remote, "GameClient.Arg.DefaultUploadThrottleMbps"),
            ["{BUGURL}"] = Get(svc.Remote, "GameClient.Arg.bugurl"),
            ["{AUTHSERVERURL}"] = Get(svc.Remote, "GameClient.Arg.authserverurl") ?? svc.Datacenter.AuthServer,
            ["{GLSTICKETLIFETIME}"] = Get(svc.Remote, "GameClient.Arg.glsticketlifetime") ?? "21600",
            ["{SUPPORTURL}"] = Get(svc.Remote, "GameClient.Arg.supporturl"),
            ["{SUPPORTSERVICEURL}"] = Get(svc.Remote, "GameClient.Arg.supportserviceurl"),
        };

        var tokens = template.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        var result = new List<string>();
        for (int i = 0; i < tokens.Count; i++)
        {
            var t = tokens[i];
            foreach (var (k, v) in values)
                if (v != null) t = t.Replace(k, v);
            if (Regex.IsMatch(t, @"\{[A-Z]+\}"))
            {
                // Unknown/empty placeholder: drop it and the flag in front of it.
                log($"Note: skipped launch argument '{tokens[i]}' (no value).");
                if (result.Count > 0 && result[^1].StartsWith('-')) result.RemoveAt(result.Count - 1);
                continue;
            }
            result.Add(t);
        }
        return result;
    }
}
