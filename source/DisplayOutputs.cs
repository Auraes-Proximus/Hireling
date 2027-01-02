using System.Runtime.InteropServices;

namespace DDOLauncher;

/// <summary>
/// Tells DDO which monitor to go fullscreen on. Its preferences file names monitors by number ("DisplayOutput"), in the graphics card's
/// own order, which isn't always left to right. 0 lets DDO choose, and that isn't always the main display.
/// </summary>
static unsafe class DisplayOutputs
{
    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(in Guid riid, out IntPtr factory);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct OutputDesc
    {
        public fixed char DeviceName[32];
        public int Left, Top, Right, Bottom, Attached, Rotation;
        public IntPtr Monitor;
    }

    // Every DXGI object is a table of functions. Number 7 is the first one of its own: EnumAdapters, EnumOutputs and GetDesc.
    static void* Slot(IntPtr o, int i) => (*(void***)o)[i];
    static void Release(IntPtr o) { if (o != IntPtr.Zero) ((delegate* unmanaged[Stdcall]<IntPtr, uint>)Slot(o, 2))(o); }
    static int Child(IntPtr o, uint i, out IntPtr child)
    {
        IntPtr c = IntPtr.Zero;
        int hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Slot(o, 7))(o, i, &c);
        child = c;
        return hr;
    }

    /// <summary>The monitors on one graphics card (Windows names like \\.\DISPLAY1), in the card's order. Empty if they can't be read.</summary>
    public static List<string> Names(uint adapter)
    {
        var names = new List<string>();
        IntPtr factory = IntPtr.Zero, card = IntPtr.Zero;
        try
        {
            if (CreateDXGIFactory1(new Guid("770aae78-f26f-4dba-a829-253c83d1b387"), out factory) < 0 || Child(factory, adapter, out card) < 0) return names;
            for (uint i = 0; i < 16 && Child(card, i, out var output) >= 0; i++)
            {
                OutputDesc d = default;
                int hr = ((delegate* unmanaged[Stdcall]<IntPtr, OutputDesc*, int>)Slot(output, 7))(output, &d);
                Release(output);
                names.Add(hr < 0 ? "" : new string(d.DeviceName));
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
        finally { Release(card); Release(factory); }
        return names;
    }

    /// <summary>DDO's number for a monitor (1 = the card's first), or 0 if it isn't on that card.</summary>
    public static int NumberFor(Screen monitor, uint adapter = 0) =>
        Names(adapter).FindIndex(n => n.Equals(monitor.DeviceName, StringComparison.OrdinalIgnoreCase)) + 1;
}
