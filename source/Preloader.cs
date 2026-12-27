using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DDOLauncher;

/// <summary>
/// Reads DDO's data files once so Windows keeps them in spare memory (its file cache). The game then gets
/// them from memory instead of the disk. Nothing is changed, and Windows takes the memory back whenever a program needs it.
/// </summary>
static class Preloader
{
    const long GB = 1L << 30;
    const FileOptions NoBuffering = (FileOptions)0x20000000; // FILE_FLAG_NO_BUFFERING: skip the cache, ask the disk itself

    [StructLayout(LayoutKind.Sequential)]
    struct MEMORYSTATUSEX { public uint Length, Load; public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirtual, AvailVirtual, AvailExt; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
    [DllImport("kernel32.dll")] static extern bool SetFileInformationByHandle(SafeFileHandle h, int infoClass, ref long info, int size);

    public sealed record Result(int Files, int TotalFiles, long Bytes, long TotalBytes, TimeSpan Took);

    /// <summary>The game's data files, smallest first, so as many as possible fit when memory is short.</summary>
    public static List<FileInfo> DataFiles(string gameDir) =>
        new DirectoryInfo(gameDir).EnumerateFiles("*.dat").Where(f => f.Length > 0).OrderBy(f => f.Length).ToList();

    /// <summary>How much may be loaded: free memory, minus a quarter of the PC's memory (at least 4 GB) kept clear for the games.</summary>
    public static long Budget(long totalMemory, long freeMemory) => Math.Max(0, freeMemory - Math.Max(4 * GB, totalMemory / 4));

    static long BudgetNow()
    {
        var m = new MEMORYSTATUSEX { Length = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        return GlobalMemoryStatusEx(ref m) ? Budget((long)m.TotalPhys, (long)m.AvailPhys) : 0;
    }

    /// <summary>Loads what fits. Runs at low disk priority, so a game that is loading goes first.</summary>
    public static Result Run(string gameDir, Action<string> status, CancellationToken ct)
    {
        var files = DataFiles(gameDir);
        long total = files.Sum(f => f.Length), budget = BudgetNow(), done = 0;
        int count = 0;
        var clock = Stopwatch.StartNew();
        var lastStatus = TimeSpan.Zero;
        var buffer = new byte[1 << 20];
        foreach (var f in files)
        {
            if (done + f.Length > budget) break; // the rest are bigger still
            try
            {
                // No "sequential" hint: with it, Windows drops the pages from memory first, which is the opposite of the point.
                using var h = File.OpenHandle(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                long low = 1; // IoPriorityHintLow
                SetFileInformationByHandle(h, 12 /* FileIoPriorityHintInfo */, ref low, sizeof(long));
                long at = 0;
                int n;
                while ((n = RandomAccess.Read(h, buffer, at)) > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    at += n; done += n;
                    if (clock.Elapsed - lastStatus < TimeSpan.FromSeconds(1)) continue;
                    lastStatus = clock.Elapsed;
                    status($"Preloading DDO files: {Size(done)} of {Size(Math.Min(total, budget))}");
                }
                count++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* in use or unreadable: skip it */ }
        }
        return new Result(count, files.Count, done, total, clock.Elapsed);
    }

    public sealed record SpeedCheck(double DiskMs, double MemoryMs)
    {
        /// <summary>Plain answer. The game mostly reads small scattered pieces, so the delay per piece is what counts.</summary>
        public string Verdict => DiskMs switch
        {
            >= 3 => "That's a hard drive (or a very slow disk). Preloading should shorten load screens noticeably.",
            >= 0.5 => "That's a slowish disk. Preloading may help a little.",
            _ => "That's a fast SSD. Preloading will probably make little or no difference.",
        };
    }

    /// <summary>Reads random 64 KB pieces of the biggest data file straight from the disk, then the same pieces from memory.</summary>
    public static SpeedCheck Check(string gameDir, CancellationToken ct)
    {
        var file = DataFiles(gameDir).LastOrDefault() ?? throw new LauncherException($"No DDO data files (.dat) found in '{gameDir}'.");
        const int Piece = 64 * 1024;
        long pieces = file.Length / Piece;
        if (pieces < 1) throw new LauncherException("The DDO data files are too small to test.");
        var rnd = new Random();
        var spots = Enumerable.Range(0, 300).Select(_ => rnd.NextInt64(pieces) * Piece).ToList();

        double Time(FileOptions options, int max, out int read)
        {
            using var h = File.OpenHandle(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, options);
            var clock = Stopwatch.StartNew();
            read = 0;
            unsafe
            {
                var mem = (byte*)NativeMemory.AlignedAlloc(Piece, 4096); // uncached reads need an aligned buffer
                try
                {
                    foreach (var at in spots.Take(max))
                    {
                        ct.ThrowIfCancellationRequested();
                        RandomAccess.Read(h, new Span<byte>(mem, Piece), at);
                        read++;
                        if (clock.Elapsed > TimeSpan.FromSeconds(5)) break;
                    }
                }
                finally { NativeMemory.AlignedFree(mem); }
            }
            return clock.Elapsed.TotalMilliseconds / read;
        }

        var disk = Time(NoBuffering, spots.Count, out int tried);
        Time(FileOptions.None, tried, out int cached);  // brings the same pieces into memory
        var memory = Time(FileOptions.None, cached, out _);
        return new SpeedCheck(disk, memory);
    }

    public static string Size(long bytes) => bytes >= GB ? $"{bytes / (double)GB:0.0} GB" : $"{bytes / (double)(1 << 20):0} MB";
}
