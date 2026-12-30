using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace DDOLauncher;

/// <summary>
/// Takes private things out of text that's going to be posted in public: login names, character names, folders, passwords and tickets.
/// It has to be told the names; it remembers them all, because the log can still mention an account you've since renamed or removed.
/// </summary>
sealed partial class Redactor
{
    // How a name is found: as a whole word; only between '...', for party names like "Raid" that are also ordinary words; or only after " - ".
    enum How { Word, Quoted, AfterDash }

    readonly Dictionary<(How, string), string> _names = new();
    readonly Dictionary<string, int> _counts = new();
    Regex? _find;

    void Add(string kind, string? name, How how = How.Word)
    {
        name = name?.Trim() ?? "";
        if (name.Length < 2 || !_names.TryAdd((how, name.ToUpperInvariant()), "")) return;
        int n = _counts[kind] = _counts.GetValueOrDefault(kind) + 1;
        _names[(how, name.ToUpperInvariant())] = $"[{kind} {n}]";
        _find = null;
    }

    public void Note(AppConfig cfg)
    {
        foreach (var a in cfg.Accounts) { Add("account", a.Username); Add("subscription", a.Subscription); Add("subscription", a.SubscriptionLabel); }
        foreach (var c in cfg.Characters) Add("character", c.Name);
        foreach (var g in cfg.Groups) Add("party", g.Name, How.Quoted);
        foreach (var p in cfg.Profiles) Add("setup", p.Name, How.Quoted);
        foreach (var t in cfg.Timers) if (RaidNames.Match(t.Name) == null) Add("timer", t.Name, How.AfterDash);
    }

    public void Note(StartupOptions o)
    {
        foreach (var c in o.Characters) Add("character", c);
        Add("party", o.Group, How.Quoted);
    }

    public void Note(IEnumerable<RaidEntry> raids)
    {
        foreach (var c in raids.SelectMany(r => r.Characters)) Add("character", c.Name);
    }

    /// <summary>Names that say nothing about anyone, and would only garble the text.</summary>
    static readonly string[] Plain = { "user", "users", "admin", "administrator", "owner", "pc", "home", "default", "windows", "ddo", "game" };

    public void NoteWindowsUser(params string?[] names)
    {
        foreach (var n in names) if (!Plain.Contains(n?.Trim().ToLowerInvariant())) Add("Windows name", n);
    }

    // A profile folder with nothing after it. It can have spaces, so everything up to the end of the path goes.
    [GeneratedRegex("""(?<![A-Za-z0-9])[A-Za-z]:[\\/]+(?:Users|Documents and Settings)[\\/]+(?>[^\\/:*?"<>|\r\n]+)(?![\\/])""", RegexOptions.IgnoreCase)]
    private static partial Regex ProfileFolder();
    // C:\..., \\server\... or %NAME%\...: the folders up to the last slash, then the last part. Names can have spaces and apostrophes.
    [GeneratedRegex("""(?:(?<![A-Za-z0-9])[A-Za-z]:[\\/]|\\\\(?=[^\s\\])|%[A-Za-z0-9_()]+%[\\/])(?:[^\\/:*?"<>|\r\n]*[\\/]+)*(?<last>[^\\/:*?"<>|\r\n]*)""")]
    private static partial Regex Folders();
    // A file name we can recognise, so a report still says which file it was about.
    [GeneratedRegex("""^(?<name>(?:(?!\.\s).)*?)(?<ext>\.(?:exe|dll|ini|json|xml|log|bak|old|new|tmp|layout|launcherconfig|txt|zip|png|jpg|cs))(?![\p{L}\p{N}])""", RegexOptions.IgnoreCase)]
    private static partial Regex FileName();
    [GeneratedRegex("""(?<=\) in ).*[\\/](?=[^\\/]+:line \d+)""")]
    private static partial Regex SourceFolder();
    // DPAPI data always starts with AQAAANCMnd8; other long runs could be tickets, keys or ids.
    [GeneratedRegex("""AQAAANCM[A-Za-z0-9+/=]*|(?<![A-Za-z0-9+/=_-])(?:[A-Za-z0-9+/=_-]{40,}|\{?[0-9A-Fa-f]{8}-?(?:[0-9A-Fa-f]{4}-?){3}[0-9A-Fa-f]{12}\}?)(?![A-Za-z0-9+/=_-])""")]
    private static partial Regex Secrets();
    [GeneratedRegex("""[^\s'"<>()\[\]:,;]+@[^\s'"<>()\[\]:,;]+\.[A-Za-z]{2,}""")]
    private static partial Regex Emails();
    // What the login server said about a subscription, and names that failed to match anything: not in the settings, so not known by name.
    [GeneratedRegex("""(?<=subscriptions, using '|^(?:\[[\d:]+\] )?No character named '|Login failed for '|Account '|Subscription ').*?(?='(?:\. Pick|\.$|:| not on | has no | is already ))""", RegexOptions.IgnoreCase)]
    private static partial Regex Named();

    public string Clean(string text)
    {
        text = ProfileFolder().Replace(text, @"...\[Windows name]");
        text = Folders().Replace(text, m => @"...\" + LastPart(m.Groups["last"].Value, quoted: m.Index > 0 && text[m.Index - 1] == '\''));
        text = SourceFolder().Replace(text, "");
        text = Secrets().Replace(text, "[removed]");
        if (_names.Count > 0) text = Finder().Replace(text, m => _names.GetValueOrDefault(Key(m), "[name]"));
        text = Emails().Replace(text, "[email]");
        text = Named().Replace(text, m => m.Value.StartsWith('[') && m.Value.EndsWith(']') ? m.Value : "[name]");
        return text;
    }

    /// <summary>What to keep of the end of a path. A file name stays; a folder's name could be anything, such as someone's name, so it goes.
    /// Without quotes there's no telling where a folder name with spaces ends, so then the rest of the line goes too.</summary>
    static string LastPart(string last, bool quoted)
    {
        if (last.Trim() == "" || char.IsWhiteSpace(last[0])) return last;
        string after = "";
        if (quoted && Regex.Match(last, @"'(?![\p{L}\p{N}])") is { Success: true } end) { after = last[end.Index..]; last = last[..end.Index]; }
        if (last == "") return after;
        var file = FileName().Match(last);
        if (!file.Success) return "[folder]" + after;
        // With a space in it, it could just as well be a folder and the words after it.
        bool sure = file.Groups["name"].Value.All(c => !char.IsWhiteSpace(c));
        return (sure ? file.Value : "[name]" + file.Groups["ext"].Value) + last[file.Length..] + after;
    }

    static (How, string) Key(Match m) => (m.Groups["q"].Success ? How.Quoted : m.Groups["d"].Success ? How.AfterDash : How.Word, m.Value.ToUpperInvariant());

    /// <summary>One pass with the longest names first, so a replacement is never itself searched for names.</summary>
    Regex Finder()
    {
        if (_find != null) return _find;
        string Any(How how) => string.Join("|", _names.Keys.Where(k => k.Item1 == how).Select(k => k.Item2).OrderByDescending(n => n.Length).Select(Regex.Escape).DefaultIfEmpty("(?!)"));
        return _find = new Regex($@"(?<w>(?<![\p{{L}}\p{{N}}])(?:{Any(How.Word)})(?![\p{{L}}\p{{N}}]))|(?<q>(?<=')(?:{Any(How.Quoted)})(?='))|(?<d>(?<= - )(?:{Any(How.AfterDash)})(?=, ready| is ready))",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}

/// <summary>The text behind "Copy diagnostics". It only reads: no settings are changed, no files written and nothing is sent anywhere.</summary>
static class Diagnostics
{
    const int LogLines = 60, LineLength = 300;

    // Set by RaidFinder, so a report can say how the last try went.
    public static string OcrLast = "not used since Hireling started", AuditLast = "not used since Hireling started";

    public static string Now => DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <param name="log">The Adventure log's text.</param>
    /// <param name="crashes">The end of error.log, or empty.</param>
    /// <param name="ocr">Whether Windows' text reader works here.</param>
    public static string Build(AppConfig cfg, Redactor r, string version, string log, string crashes, string ocr, string screens)
    {
        var sb = new StringBuilder();
        void Line(string name, string value) => sb.Append(name).Append(": ").AppendLine(Short(r.Clean(value).ReplaceLineEndings(" ")));
        static string OnOff(bool on) => on ? "on" : "off";

        sb.AppendLine($"Hireling {version}");
        Line("Theme", Theme.Current.Name);
        Line(".NET", $"{RuntimeInformation.FrameworkDescription} ({RuntimeInformation.ProcessArchitecture})");
        Line("Windows", $"{RuntimeInformation.OSDescription.Trim()} ({RuntimeInformation.OSArchitecture}), language {CultureInfo.CurrentUICulture.Name}");
        Line("Screens", screens);
        Line("DDO folder", Folder(cfg));
        Line("Default server", cfg.DefaultServer == "" ? "not set" : GameLauncher.StripTag(cfg.DefaultServer));
        Line("Set up", $"{cfg.Accounts.Count} accounts ({cfg.Accounts.Count(a => !a.HasPassword)} without a password), {cfg.Characters.Count} characters, {cfg.Groups.Count} saved parties, {cfg.Profiles.Count} window setups, {cfg.Timers.Count} timers");
        Line("Games running", cfg.Running.Count(x => x.IsAlive()).ToString());
        Line("Launching", $"64-bit {OnOff(cfg.Prefer64Bit)}, update first {OnOff(cfg.UpdateBeforeLaunch)}, rename windows {OnOff(cfg.RenameWindows)}, {cfg.LaunchDelaySeconds}s apart, when a game closes: {cfg.OnGameClose}");
        Line("Hotkeys", $"next window {cfg.CycleHotkey}, jump {OnOff(cfg.JumpHotkeys)}, log raid {(cfg.RaidLogHotkey == "" ? "off" : cfg.RaidLogHotkey)}");
        Line("Other", $"high-res textures {OnOff(cfg.PatchHighRes)}, bonus days {OnOff(cfg.ShowBonusDays)}, minimize to tray {OnOff(cfg.MinimizeToTray)}, close to tray {OnOff(cfg.CloseToTray)}, update check {OnOff(cfg.CheckForUpdates)}{(string.IsNullOrWhiteSpace(cfg.UpdateRepo) ? "" : " (own address)")}");
        Line("Reading /quest (OCR)", $"{OnOff(cfg.FindRaidsInGame)}; Windows text reader: {ocr}; last use: {OcrLast}");
        Line("DDO Audit", $"{OnOff(cfg.FindRaidsOnline)}; last use: {AuditLast}");

        if (LastCrash(crashes) is { Count: > 0 } crash)
        {
            sb.AppendLine().AppendLine("Last error in error.log:");
            foreach (var l in crash) sb.AppendLine(Short(r.Clean(l)));
        }
        var lines = log.ReplaceLineEndings("\n").Split('\n').Where(l => l.Trim() != "").ToList();
        sb.AppendLine().AppendLine(lines.Count > LogLines ? $"Adventure log (last {LogLines} of {lines.Count} lines):" : "Adventure log:");
        foreach (var l in lines.TakeLast(LogLines)) sb.AppendLine(Short(r.Clean(l)));
        // In a code block, so Discord and GitHub show it as it is and nothing in it turns into a link or a mention.
        return "```text\r\n" + sb.ToString().Replace("```", "'''").ReplaceLineEndings("\r\n") + "```\r\n";
    }

    /// <summary>Always after cleaning: a name cut in half wouldn't be recognised.</summary>
    static string Short(string s) => s.Length <= LineLength ? s : s[..LineLength] + "...";

    static string Folder(AppConfig cfg)
    {
        if (string.IsNullOrWhiteSpace(cfg.GameDirectory)) return "not set";
        if (!Directory.Exists(cfg.GameDirectory)) return "set, but not found";
        bool Has(params string[] parts) => File.Exists(Path.Combine([cfg.GameDirectory, .. parts]));
        bool programFiles = new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }.Select(Environment.GetFolderPath)
            .Any(p => p != "" && cfg.GameDirectory.StartsWith(p, StringComparison.OrdinalIgnoreCase));
        return $"found{(programFiles ? " (in Program Files)" : "")}, 64-bit client {(Has("x64", "dndclient64.exe") || Has("dndclient64.exe") ? "yes" : "no")}, " +
               $"32-bit client {(Has("dndclient.exe") ? "yes" : "no")}, patcher {(Has("patchclient.dll") ? "yes" : "no")}";
    }

    /// <summary>When the last crash was, what kind, and where in the code. Its message is left out, since it could say anything.</summary>
    internal static List<string> LastCrash(string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        int at = Array.FindLastIndex(lines, l => l.StartsWith("==== "));
        if (at < 0) return new();
        var kinds = lines.Skip(at + 1).Select((l, i) => Regex.Match(l, i == 0 ? @"^(?:[A-Za-z_]\w*\.)+[A-Za-z_]\w*" : @"(?<=^ *---> (?:\(Inner Exception #\d+\) )?)(?:[A-Za-z_]\w*\.)+[A-Za-z_]\w*"))
            .Where(m => m.Success).Select(m => "  " + m.Value);
        var where = lines.Skip(at + 1).Where(l => Regex.IsMatch(l, @"^\s+at [\w.<>`+\[\],|]+\(")).Take(10);
        return [lines[at], .. kinds, .. where];
    }

    /// <summary>The last part of error.log, or empty if there isn't one.</summary>
    public static string ReadCrashes()
    {
        try
        {
            using var f = new FileStream(Crash.LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            f.Seek(-Math.Min(f.Length, 64 * 1024), SeekOrigin.End);
            using var s = new StreamReader(f);
            return s.ReadToEnd();
        }
        catch { return ""; }
    }
}
