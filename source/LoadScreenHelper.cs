using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DDOLauncher;

/// <summary>
/// Optional, off by default. Watches the picture of the DDO window you're playing and, during a load screen,
/// taps Esc and/or notes how long it took. Only ever the window in front: never another client, never another program.
/// It looks at the screen like a screenshot does; it doesn't read the game's memory.
/// </summary>
sealed class LoadScreenHelper(Func<bool> tapEsc, Func<bool> logTimes, Action<string> log)
{
    const int WatchMs = 200, TapMs = 300;
    static readonly TimeSpan GiveUp = TimeSpan.FromMinutes(2);

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Point p);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int sx, int sy, int sw, int sh, uint op);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort Vk, Scan; public uint Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Explicit, Size = 40)] struct INPUT { [FieldOffset(0)] public uint Type; [FieldOffset(8)] public KEYBDINPUT Key; }

    CancellationTokenSource? _running;

    /// <summary>Starts or stops watching to match the settings.</summary>
    public void Apply()
    {
        bool want = tapEsc() || logTimes();
        if (want && _running == null)
        {
            var stop = (_running = new CancellationTokenSource()).Token;
            new Thread(() => Watch(stop)) { IsBackground = true, Name = "load screens" }.Start();
        }
        else if (!want) Stop();
    }

    public void Stop()
    {
        _running?.Cancel();
        _running = null;
    }

    void Watch(CancellationToken stop)
    {
        var detector = new LoadScreenDetector();
        using var small = new Bitmap(LoadScreenDetector.W, LoadScreenDetector.H, PixelFormat.Format32bppRgb);
        IntPtr window = IntPtr.Zero;
        Rectangle area = default;
        var clock = new Stopwatch();
        long lastTap = 0;
        int taps = 0;
        while (!stop.IsCancellationRequested)
        {
            var front = GetForegroundWindow();
            if (!IsGame(front) || !TryArea(front, out var nowArea))
            {
                // Switched away: whatever was going on in the game is no longer ours to judge.
                if (detector.Loading) detector.Reset();
                clock.Reset();
                Thread.Sleep(500);
                continue;
            }
            if (front != window || nowArea != area) { detector.Reset(); clock.Reset(); window = front; area = nowArea; }

            bool was = detector.Loading;
            bool loading;
            try { loading = detector.Feed(Capture(small, area)); }
            catch (Exception ex) when (ex is ExternalException or System.ComponentModel.Win32Exception) { Thread.Sleep(1000); continue; } // e.g. a locked PC

            if (stop.IsCancellationRequested) return;
            if (loading && !was) { clock.Restart(); taps = 0; lastTap = -TapMs; }
            if (!loading && was)
            {
                var tapped = taps > 0 ? $", tapped Esc {taps} time{(taps == 1 ? "" : "s")}" : "";
                log($"Load screen: {clock.Elapsed.TotalSeconds:0.0} s{tapped}.");
                clock.Reset();
            }
            // The picture was checked a moment ago, so a tap can't come long after the load screen has gone.
            if (loading && tapEsc() && clock.Elapsed < GiveUp && clock.ElapsedMilliseconds - lastTap >= TapMs && TapEsc(front))
            {
                lastTap = clock.ElapsedMilliseconds;
                taps++;
            }
            Thread.Sleep(loading ? WatchMs / 2 : WatchMs);
        }
    }

    static bool IsGame(IntPtr h)
    {
        if (!WindowCycler.IsGameWindow(h)) return false;
        GetWindowThreadProcessId(h, out var pid);
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return WindowTools.ClientProcessNames.Contains(p.ProcessName, StringComparer.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    static bool TryArea(IntPtr h, out Rectangle area)
    {
        area = default;
        if (!GetClientRect(h, out var c)) return false;
        var pt = new Point(0, 0);
        ClientToScreen(h, ref pt);
        area = new Rectangle(pt.X, pt.Y, c.Right, c.Bottom);
        return area.Width >= 320 && area.Height >= 200;
    }

    static int[] Capture(Bitmap small, Rectangle area)
    {
        var screen = GetDC(IntPtr.Zero);
        try
        {
            using var g = Graphics.FromImage(small);
            var to = g.GetHdc();
            try
            {
                SetStretchBltMode(to, 3 /* COLORONCOLOR: pick pixels, don't blend them */);
                if (!StretchBlt(to, 0, 0, small.Width, small.Height, screen, area.X, area.Y, area.Width, area.Height, 0x00CC0020 /* SRCCOPY */))
                    throw new System.ComponentModel.Win32Exception();
            }
            finally { g.ReleaseHdc(to); }
        }
        finally { ReleaseDC(IntPtr.Zero, screen); }
        var data = small.LockBits(new Rectangle(Point.Empty, small.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        try
        {
            var p = new int[LoadScreenDetector.Pixels];
            Marshal.Copy(data.Scan0, p, 0, p.Length);
            return p;
        }
        finally { small.UnlockBits(data); }
    }

    static bool TapEsc(IntPtr game)
    {
        // With Ctrl, Alt, Shift or Windows held, Esc means something else to Windows (Start menu, Task Manager, switch window).
        foreach (var vk in new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C })
            if (GetAsyncKeyState(vk) < 0) return false;
        if (GetForegroundWindow() != game) return false;
        Send(false);
        Thread.Sleep(30);
        Send(true);
        return true;
    }

    static void Send(bool up)
    {
        // Both the key and its hardware code, because games may look at either.
        var i = new INPUT { Type = 1, Key = new KEYBDINPUT { Vk = 0x1B, Scan = 0x01, Flags = up ? 2u /* KEYEVENTF_KEYUP */ : 0 } };
        SendInput(1, new[] { i }, Marshal.SizeOf<INPUT>());
    }
}
