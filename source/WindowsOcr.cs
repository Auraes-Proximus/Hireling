using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DDOLauncher;

/// <summary>One word Windows found in a picture, and where.</summary>
readonly record struct OcrWord(string Text, RectangleF Box);

/// <summary>
/// Reads the text in a picture with the text reader built into Windows 10 and 11. Everything stays on this PC.
/// It's called directly, because the normal wrapper would make Hireling.exe about 25 MB bigger.
/// The slot numbers are the methods' places in Microsoft's published interface descriptions (Windows.Foundation.UniversalApiContract).
/// </summary>
static unsafe class WindowsOcr
{
    [DllImport("combase.dll")] static extern int RoInitialize(int type);
    [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr name, in Guid iid, out IntPtr factory);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int length, out IntPtr h);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr h);
    [DllImport("combase.dll")] static extern char* WindowsGetStringRawBuffer(IntPtr h, out int length);

    static readonly Guid OcrEngineStatics = new("5bffa85a-3384-3540-9940-699120d428a8");
    static readonly Guid SoftwareBitmapStatics = new("df0385db-672f-4a9d-806e-c2442f343e86");
    static readonly Guid CryptographicBufferStatics = new("320b7e22-3cb0-4cdf-8663-1d28910065eb");
    static readonly Guid AsyncInfo = new("00000036-0000-0000-c000-000000000046");
    const int Bgra8 = 87;

    /// <summary>The words in each line, top to bottom. Call it off the window's thread; it takes a moment.</summary>
    public static List<List<OcrWord>> Read(Bitmap picture, CancellationToken ct)
    {
        RoInitialize(1 /* multithreaded; "already done" is fine */);
        var held = new Stack<IntPtr>();
        IntPtr Hold(IntPtr p) { if (p != IntPtr.Zero) held.Push(p); return p; }
        try
        {
            var engines = Hold(Factory("Windows.Media.Ocr.OcrEngine", OcrEngineStatics));
            uint max;
            Check(((delegate* unmanaged<IntPtr, uint*, int>)Slot(engines, 6))(engines, &max));
            if (picture.Width > max || picture.Height > max) throw new InvalidOperationException("The game window is too big for Windows to read.");
            var engine = Hold(Get(engines, 10 /* TryCreateFromUserProfileLanguages */));
            if (engine == IntPtr.Zero) throw new InvalidOperationException("Windows has no text reader for your language. Add English under Windows Settings > Time & language.");

            var bitmap = Hold(ToSoftwareBitmap(picture));
            IntPtr op;
            Check(((delegate* unmanaged<IntPtr, IntPtr, IntPtr*, int>)Slot(engine, 6 /* RecognizeAsync */))(engine, bitmap, &op));
            Hold(op);
            Wait(op, ct);
            var result = Hold(Get(op, 8 /* GetResults */));

            var lines = new List<List<OcrWord>>();
            foreach (var line in Items(Hold(Get(result, 6 /* Lines */)), Hold))
            {
                var words = new List<OcrWord>();
                foreach (var word in Items(Hold(Get(line, 6 /* Words */)), Hold))
                {
                    RectangleF box;   // same layout as Windows.Foundation.Rect: four floats
                    Check(((delegate* unmanaged<IntPtr, RectangleF*, int>)Slot(word, 6))(word, &box));
                    words.Add(new OcrWord(TakeString(Get(word, 7)), box));
                }
                if (words.Count > 0) lines.Add(words);
            }
            return lines;
        }
        finally { while (held.TryPop(out var p)) Marshal.Release(p); }
    }

    static IntPtr ToSoftwareBitmap(Bitmap picture)
    {
        int w = picture.Width, h = picture.Height;
        var bytes = new byte[w * h * 4];
        var data = picture.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try { for (int y = 0; y < h; y++) Marshal.Copy(data.Scan0 + y * data.Stride, bytes, y * w * 4, w * 4); }
        finally { picture.UnlockBits(data); }

        IntPtr buffers = Factory("Windows.Security.Cryptography.CryptographicBuffer", CryptographicBufferStatics), bitmaps = IntPtr.Zero, buffer = IntPtr.Zero, bitmap;
        try
        {
            bitmaps = Factory("Windows.Graphics.Imaging.SoftwareBitmap", SoftwareBitmapStatics);
            fixed (byte* b = bytes)
                Check(((delegate* unmanaged<IntPtr, uint, byte*, IntPtr*, int>)Slot(buffers, 9 /* CreateFromByteArray */))(buffers, (uint)bytes.Length, b, &buffer));
            Check(((delegate* unmanaged<IntPtr, IntPtr, int, int, int, IntPtr*, int>)Slot(bitmaps, 9 /* CreateCopyFromBuffer */))(bitmaps, buffer, Bgra8, w, h, &bitmap));
            return bitmap;
        }
        finally
        {
            Marshal.Release(buffers);
            if (bitmaps != IntPtr.Zero) Marshal.Release(bitmaps);
            if (buffer != IntPtr.Zero) Marshal.Release(buffer);
        }
    }

    static void Wait(IntPtr op, CancellationToken ct)
    {
        Check(Marshal.QueryInterface(op, in AsyncInfo, out var info));
        try
        {
            while (true)
            {
                int status;
                Check(((delegate* unmanaged<IntPtr, int*, int>)Slot(info, 7))(info, &status));
                if (status == 1) return;
                if (status != 0)
                {
                    int error;
                    Check(((delegate* unmanaged<IntPtr, int*, int>)Slot(info, 8))(info, &error));
                    Check(error);
                    throw new InvalidOperationException("Windows couldn't read the picture.");
                }
                ct.ThrowIfCancellationRequested();
                Thread.Sleep(15);
            }
        }
        finally { Marshal.Release(info); }
    }

    static IEnumerable<IntPtr> Items(IntPtr list, Func<IntPtr, IntPtr> hold)
    {
        uint n = Count(list);
        for (uint i = 0; i < n; i++) yield return hold(At(list, i));
    }

    static uint Count(IntPtr list) { uint n; Check(((delegate* unmanaged<IntPtr, uint*, int>)Slot(list, 7))(list, &n)); return n; }
    static IntPtr At(IntPtr list, uint i) { IntPtr p; Check(((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)Slot(list, 6))(list, i, &p)); return p; }
    static IntPtr Get(IntPtr o, int slot) { IntPtr p; Check(((delegate* unmanaged<IntPtr, IntPtr*, int>)Slot(o, slot))(o, &p)); return p; }
    static void* Slot(IntPtr o, int i) => (*(void***)o)[i];
    static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr, new IntPtr(-1)); }

    static IntPtr Factory(string name, in Guid iid)
    {
        Check(WindowsCreateString(name, name.Length, out var h));
        try { Check(RoGetActivationFactory(h, iid, out var f)); return f; }
        finally { WindowsDeleteString(h); }
    }

    static string TakeString(IntPtr h)
    {
        try { var p = WindowsGetStringRawBuffer(h, out var n); return new string(p, 0, n); }
        finally { WindowsDeleteString(h); }
    }
}
