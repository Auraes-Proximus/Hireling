using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Drawing;
using Microsoft.Win32;

namespace DDOLauncher;

static class WindowTools
{
    delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetWindowText(IntPtr hWnd, string text);

    public static readonly string[] ClientProcessNames = { "dndclient64", "dndclient" };

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT r, int size);
    const uint SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010;

    /// <summary>The client's main (largest visible) game window, or zero.</summary>
    public static IntPtr FindGameWindow(int processId, string? ourTitle = null)
    {
        IntPtr best = IntPtr.Zero; long bestArea = 0;
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out var wpid);
            if (wpid != (uint)processId || !IsWindowVisible(h)) return true;
            var sb = new StringBuilder(256);
            GetWindowText(h, sb, sb.Capacity);
            var t = sb.ToString();
            var cls = new StringBuilder(128);
            GetClassName(h, cls, cls.Capacity);
            bool isGame = cls.ToString() == "Turbine Device Class" || t.Contains("Dungeons", StringComparison.OrdinalIgnoreCase) || (ourTitle != null && t == ourTitle);
            if (!isGame) return true;
            GetWindowRect(h, out var r);
            long area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
            if (area > bestArea) { bestArea = area; best = h; }
            return true;
        }, IntPtr.Zero);
        return best;
    }

    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hWnd, out RECT r);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hWnd, ref Point p);

    /// <summary>Every running DDO game window: its title and the screen rectangle of its game area (no title bar or borders).</summary>
    public static List<(string Title, Rectangle Area)> GameAreas()
    {
        var list = new List<(string, Rectangle)>();
        foreach (var name in ClientProcessNames)
            foreach (var p in Process.GetProcessesByName(name))
            {
                try
                {
                    var h = FindGameWindow(p.Id);
                    if (h == IntPtr.Zero || IsIconic(h) || !GetClientRect(h, out var c)) continue;
                    var pt = new Point(0, 0);
                    ClientToScreen(h, ref pt);
                    var sb = new StringBuilder(256);
                    GetWindowText(h, sb, sb.Capacity);
                    var area = new Rectangle(pt.X, pt.Y, c.Right - c.Left, c.Bottom - c.Top);
                    if (area.Width > 100 && area.Height > 100) list.Add((sb.Length > 0 ? sb.ToString() : "DDO", area));
                }
                catch { }
            }
        return list;
    }

    /// <summary>Visible window rectangle (without the invisible resize borders Windows 10/11 add).</summary>
    public static Rectangle VisibleBounds(IntPtr h)
    {
        if (DwmGetWindowAttribute(h, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out var f, Marshal.SizeOf<RECT>()) == 0)
            return Rectangle.FromLTRB(f.Left, f.Top, f.Right, f.Bottom);
        GetWindowRect(h, out var r);
        return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
    }

    /// <summary>Moves a window so its *visible* frame lands exactly on target.</summary>
    public static void MoveVisible(IntPtr h, Rectangle target)
    {
        if (IsIconic(h) || IsZoomed(h)) ShowWindow(h, 9 /* SW_RESTORE */);
        GetWindowRect(h, out var outer);
        var vis = VisibleBounds(h);
        int l = vis.Left - outer.Left, t = vis.Top - outer.Top, r = outer.Right - vis.Right, b = outer.Bottom - vis.Bottom;
        SetWindowPos(h, IntPtr.Zero, target.X - l, target.Y - t, target.Width + l + r, target.Height + t + b, SWP_NOZORDER | SWP_NOACTIVATE);
    }

    static readonly System.Collections.Concurrent.ConcurrentDictionary<int, bool> MovedSince = new();

    /// <summary>A fullscreen game keeps the shape of the monitor it started on, so it can only move to one of the same size.</summary>
    static bool CanMoveFullscreen(Rectangle now, Rectangle target) => Placement.WholeMonitor(now) is >= 0 and var at && Placement.Monitors()[at].Bounds.Size == target.Size;

    /// <summary>Moves a running game's window right away. False if it has no window yet or it wouldn't move.</summary>
    public static bool MoveNow(int pid, Rectangle target)
    {
        var h = FindGameWindow(pid);
        if (h == IntPtr.Zero) return false;
        // Stretching a normal window over a whole monitor doesn't make it fullscreen; it only scrambles the game's interface.
        if (Placement.WholeMonitor(target) >= 0 && !CanMoveFullscreen(VisibleBounds(h), target)) return false;
        MovedSince[pid] = true;
        MoveVisible(h, target);
        var now = VisibleBounds(h);
        return Math.Abs(now.X - target.X) <= 3 && Math.Abs(now.Y - target.Y) <= 3;
    }

    /// <summary>
    /// Watches a freshly started client: renames its window (the client makes a throwaway window
    /// first, then the real one) and, if asked, moves it into place until it stays put.
    /// </summary>
    public static void Watch(Process proc, string? title, Rectangle? target, Action<string>? log = null)
    {
        var pid = proc.Id;
        MovedSince.TryRemove(pid, out _);   // Windows reuses process numbers
        var thread = new Thread(() =>
        {
            var start = DateTime.UtcNow;
            int stable = 0;
            bool placed = target == null;
            int wrong = 0;
            bool fullscreen = target is { } full && Placement.WholeMonitor(full) >= 0;
            while (DateTime.UtcNow - start < TimeSpan.FromMinutes(10))
            {
                try { if (proc.HasExited) return; } catch { return; }
                var h = FindGameWindow(pid, title);
                if (h != IntPtr.Zero)
                {
                    if (title != null)
                    {
                        var sb = new StringBuilder(256);
                        GetWindowText(h, sb, sb.Capacity);
                        if (sb.ToString() != title) SetWindowText(h, title);
                    }
                    if (MovedSince.ContainsKey(pid)) placed = true;   // moved somewhere else on purpose; don't pull it back
                    if (!placed && target is { } t)
                    {
                        var now = VisibleBounds(h);
                        bool close = Math.Abs(now.X - t.X) <= 3 && Math.Abs(now.Y - t.Y) <= 3 &&
                                     Math.Abs(now.Width - t.Width) <= 3 && Math.Abs(now.Height - t.Height) <= 3;
                        if (close) { if (++stable >= 8) placed = true; }
                        // A fullscreen windowed game sizes itself. Leave it alone while it starts, and only move it if it filled the wrong monitor
                        // and the right one is the same size: a different size would stretch the picture.
                        else if (fullscreen && !CanMoveFullscreen(now, t))
                        {
                            stable = 0;
                            if (Placement.WholeMonitor(now) is >= 0 and var at && ++wrong == 15)
                                log?.Invoke($"{title ?? "DDO"}: opened on monitor {at + 1} instead of monitor {Placement.WholeMonitor(t) + 1}. Left there, because moving it would stretch the picture. " +
                                            "Please report this with Copy diagnostics on the Help tab.");
                        }
                        else { stable = 0; MoveVisible(h, t); }
                        if (DateTime.UtcNow - start > TimeSpan.FromMinutes(3)) placed = true; // don't fight the player forever
                    }
                }
                if (title == null && placed && DateTime.UtcNow - start > TimeSpan.FromSeconds(30)) return;
                Thread.Sleep(1000);
            }
        }) { IsBackground = true, Name = "watch " + pid };
        thread.Start();
    }

    public static int CloseAllClients()
    {
        int n = 0;
        foreach (var name in ClientProcessNames)
            foreach (var p in Process.GetProcessesByName(name))
            {
                try { if (p.CloseMainWindow()) n++; } catch { }
            }
        return n;
    }

    public static int CountClients() => ClientProcessNames.Sum(n => Process.GetProcessesByName(n).Length);
}

static class GameFinder
{
    /// <summary>Best guess at the DDO install folder.</summary>
    public static string? Find()
    {
        foreach (var dir in Candidates())
        {
            try
            {
                if (Directory.Exists(dir) && (File.Exists(Path.Combine(dir, "ddo.launcherconfig")) || File.Exists(Path.Combine(dir, "dndclient.exe"))
                                              || File.Exists(Path.Combine(dir, "x64", "dndclient64.exe"))))
                    return dir;
            }
            catch { }
        }
        return null;
    }

    static IEnumerable<string> Candidates()
    {
        // Registry entries written by the installers (best effort).
        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
            foreach (var key in new[]
                     {
                         @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
                         @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                     })
            {
                RegistryKey? root = null;
                try { root = hive.OpenSubKey(key); } catch { }
                if (root == null) continue;
                foreach (var sub in root.GetSubKeyNames())
                {
                    string? name = null, loc = null;
                    try
                    {
                        using var k = root.OpenSubKey(sub);
                        name = k?.GetValue("DisplayName") as string;
                        loc = k?.GetValue("InstallLocation") as string;
                    }
                    catch { }
                    if (name != null && loc != null && name.Contains("Dungeons", StringComparison.OrdinalIgnoreCase) && name.Contains("Dragons", StringComparison.OrdinalIgnoreCase))
                        yield return loc.Trim('"');
                }
            }

        var names = new[] { "Dungeons & Dragons Online", "Dungeons and Dragons Online", "DDO" };
        var bases = new List<string>();
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed))
        {
            var r = drive.RootDirectory.FullName;
            bases.Add(Path.Combine(r, "Program Files (x86)", "StandingStoneGames"));
            bases.Add(Path.Combine(r, "Program Files", "StandingStoneGames"));
            bases.Add(Path.Combine(r, "Program Files (x86)", "Turbine"));
            bases.Add(Path.Combine(r, "Program Files", "Turbine"));
            bases.Add(Path.Combine(r, "Program Files (x86)", "Steam", "steamapps", "common"));
            bases.Add(Path.Combine(r, "Program Files", "Steam", "steamapps", "common"));
            bases.Add(Path.Combine(r, "SteamLibrary", "steamapps", "common"));
            bases.Add(Path.Combine(r, "Games"));
            bases.Add(r);
        }
        foreach (var b in bases)
            foreach (var n in names)
                yield return Path.Combine(b, n);
    }
}
