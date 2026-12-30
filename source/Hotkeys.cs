using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DDOLauncher;

/// <summary>A global key combination Windows sends us even while a game window has focus.</summary>
public sealed record HotkeyChoice(string Label, uint Mods, Keys Key)
{
    public const uint Alt = 0x1, Ctrl = 0x2, Shift = 0x4, NoRepeat = 0x4000;
    public override string ToString() => Label;

    /// <summary>Choices for "next game window". Shift + the same keys goes back.</summary>
    public static readonly HotkeyChoice[] Cycle =
    {
        new("Off", 0, Keys.None),
        new("Ctrl+Tab", Ctrl, Keys.Tab),
        new("Ctrl+` (key left of 1)", Ctrl, Keys.Oem3),
        new("Alt+` (key left of 1)", Alt, Keys.Oem3),
        new("Ctrl+Space", Ctrl, Keys.Space),
        new("F12", 0, Keys.F12),
        new("Ctrl+F12", Ctrl, Keys.F12),
        new("Scroll Lock", 0, Keys.Scroll),
        new("Pause", 0, Keys.Pause),
    };

    /// <summary>Choices for "Log raid". Off unless you pick one.</summary>
    public static readonly HotkeyChoice[] LogRaid =
    {
        new("Off", 0, Keys.None),
        new("Ctrl+Alt+R", Ctrl | Alt, Keys.R),
        new("Ctrl+Alt+L", Ctrl | Alt, Keys.L),
        new("Ctrl+Shift+F12", Ctrl | Shift, Keys.F12),
        new("Ctrl+Alt+F12", Ctrl | Alt, Keys.F12),
    };
    public static HotkeyChoice FindLogRaid(string? label) => LogRaid.FirstOrDefault(c => c.Label == label) ?? LogRaid[0];

    public static HotkeyChoice Find(string? label) =>
        Cycle.FirstOrDefault(c => c.Label == label) ?? Cycle[1];
}

/// <summary>Registers Hireling's hotkeys on a window and turns them into game-window switches.</summary>
sealed class WindowCycler
{
    public const int WM_HOTKEY = 0x0312;
    const int IdNext = 1, IdPrev = 2, IdLogRaid = 3, IdJumpBase = 10; // 11..19 = Ctrl+Alt+1..9

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    readonly AppConfig _cfg;
    readonly Action<string> _log;
    IntPtr _hwnd;
    readonly List<int> _registered = new();
    /// <summary>What the "Log raid" key does.</summary>
    public Action? OnLogRaid { get; set; }

    public WindowCycler(AppConfig cfg, Action<string> log) { _cfg = cfg; _log = log; }

    delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder sb, int max);
    WinEventProc? _onForeground; // kept in a field so it isn't garbage-collected
    IntPtr _hook;
    bool _warned;

    /// <summary>Starts watching which window is in front. The hotkeys are only claimed while a DDO window is in front,
    /// so Ctrl+Tab keeps working normally in your browser and other programs.</summary>
    public void Register(IntPtr hwnd, bool quiet = false)
    {
        _hwnd = hwnd;
        _warned = false;
        if (_hook == IntPtr.Zero)
        {
            _onForeground = (_, _, h, _, _, _, _) => OnForeground(h);
            _hook = SetWinEventHook(3 /* EVENT_SYSTEM_FOREGROUND */, 3, IntPtr.Zero, _onForeground, 0, 0, 0 /* out of context */);
        }
        UnregisterKeys();
        OnForeground(GetForegroundWindow());
        var c = HotkeyChoice.Find(_cfg.CycleHotkey);
        if (!quiet && c.Key != Keys.None)
            _log($"Hotkeys (while a game is in front): {c.Label} = next game window, Shift+{c.Label} = previous" + (_cfg.JumpHotkeys ? ", Ctrl+Alt+1-9 = jump to a game." : "."));
    }

    static bool IsGameWindow(IntPtr h)
    {
        if (h == IntPtr.Zero) return false;
        var sb = new System.Text.StringBuilder(64);
        GetClassName(h, sb, sb.Capacity);
        return sb.ToString() == "Turbine Device Class";
    }

    void OnForeground(IntPtr h)
    {
        bool game = IsGameWindow(h);
        if (game && _registered.Count == 0) RegisterKeys();
        else if (!game && _registered.Count > 0) UnregisterKeys();
    }

    void RegisterKeys()
    {
        var c = HotkeyChoice.Find(_cfg.CycleHotkey);
        var problems = new List<string>();
        if (c.Key != Keys.None)
        {
            if (!Reg(IdNext, c.Mods, c.Key)) problems.Add(c.Label);
            if (!Reg(IdPrev, c.Mods | HotkeyChoice.Shift, c.Key)) problems.Add("Shift+" + c.Label);
        }
        var raid = HotkeyChoice.FindLogRaid(_cfg.RaidLogHotkey);
        // Ctrl+Shift+F12 is already "previous window" if Ctrl+F12 is the switching key.
        if (raid.Key != Keys.None && !Reg(IdLogRaid, raid.Mods, raid.Key)) problems.Add(raid.Label);
        if (_cfg.JumpHotkeys)
            for (int i = 1; i <= 9; i++)
                if (!Reg(IdJumpBase + i, HotkeyChoice.Ctrl | HotkeyChoice.Alt, Keys.D0 + i)) problems.Add($"Ctrl+Alt+{i}");
        if (problems.Count > 0 && !_warned)
        {
            _warned = true;
            _log($"Couldn't set hotkey {string.Join(", ", problems)}: another program already uses it. Pick a different one in Settings.");
        }
    }

    bool Reg(int id, uint mods, Keys key)
    {
        if (!RegisterHotKey(_hwnd, id, mods | HotkeyChoice.NoRepeat, (uint)key)) return false;
        _registered.Add(id);
        return true;
    }

    void UnregisterKeys()
    {
        foreach (var id in _registered) UnregisterHotKey(_hwnd, id);
        _registered.Clear();
    }

    public void Unregister()
    {
        UnregisterKeys();
        if (_hook != IntPtr.Zero) { UnhookWinEvent(_hook); _hook = IntPtr.Zero; }
    }

    /// <summary>Handles a WM_HOTKEY id. True if it was ours.</summary>
    public bool Handle(int id)
    {
        if (id == IdNext) { Step(+1); return true; }
        if (id == IdPrev) { Step(-1); return true; }
        if (id == IdLogRaid) { OnLogRaid?.Invoke(); return true; }
        if (id > IdJumpBase && id <= IdJumpBase + 9) { Jump(id - IdJumpBase); return true; }
        return false;
    }

    /// <summary>Game windows in Party-list order (characters Hireling started first, then any other DDO clients).</summary>
    public List<(IntPtr Hwnd, string Name)> GameWindows()
    {
        var result = new List<(IntPtr, string)>();
        var seenPids = new HashSet<int>();
        var live = _cfg.LiveClients();
        foreach (var ch in _cfg.Characters)
        {
            var rc = live.FirstOrDefault(r => r.CharacterId == ch.Id);
            if (rc == null || !seenPids.Add(rc.Pid)) continue;
            var h = WindowTools.FindGameWindow(rc.Pid);
            if (h != IntPtr.Zero) result.Add((h, ch.DisplayName));
        }
        foreach (var name in WindowTools.ClientProcessNames)
            foreach (var p in Process.GetProcessesByName(name).OrderBy(p => SafeStart(p)))
            {
                using (p)
                {
                    if (!seenPids.Add(p.Id)) continue;
                    var h = WindowTools.FindGameWindow(p.Id);
                    if (h != IntPtr.Zero) result.Add((h, p.MainWindowTitle));
                }
            }
        return result;
    }

    static DateTime SafeStart(Process p) { try { return p.StartTime; } catch { return DateTime.MaxValue; } }

    void Step(int dir)
    {
        var wins = GameWindows();
        if (wins.Count == 0) return;
        var fg = GetForegroundWindow();
        var i = wins.FindIndex(w => w.Hwnd == fg);
        var next = i < 0 ? (dir > 0 ? 0 : wins.Count - 1) : ((i + dir) % wins.Count + wins.Count) % wins.Count;
        Activate(wins[next].Hwnd);
    }

    void Jump(int n)
    {
        var wins = GameWindows();
        if (n <= wins.Count) Activate(wins[n - 1].Hwnd);
    }

    public static void Activate(IntPtr h)
    {
        if (IsIconic(h)) ShowWindow(h, 9 /* SW_RESTORE */);
        // A hotkey press lets us take focus; tapping Alt covers the cases where Windows still refuses.
        if (!SetForegroundWindow(h))
        {
            keybd_event(0x12, 0, 0, UIntPtr.Zero);
            keybd_event(0x12, 0, 2, UIntPtr.Zero);
            SetForegroundWindow(h);
        }
        BringWindowToTop(h);
    }
}
