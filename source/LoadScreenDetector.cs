namespace DDOLauncher;

/// <summary>
/// Decides from small pictures of the game window whether a load screen is up. It needs no sample pictures:
///  - While you play, it learns which pixels stay put when the view moves. Those are your hotbars and other windows.
///  - A load screen is when most of those pixels vanish, together with the world behind them, AND the picture then stands still.
/// All are required: a menu leaves your hotbars showing, hiding the interface leaves the world, a fast camera turn doesn't stand still. When unsure it says no.
/// </summary>
sealed class LoadScreenDetector
{
    public const int W = 160, H = 90, Pixels = W * H;

    // Tuning. These are judgement calls; the log line after each load screen is there to check them.
    const int Tolerance = 8;            // colour steps that still count as "the same pixel"
    const double MovedShare = 0.25;     // this much of the picture changed = the view moved
    const int HudAfter = 6;             // unchanged through this many moves = part of the game's interface
    const double MinHudShare = 0.004;   // need at least this much interface to judge by
    const double HudGoneShare = 0.60;   // this much of it missing = it has been replaced
    const double StillShare = 0.015;    // a tip or progress bar may change this much
    const int StillCentre = 2;          // but the middle must stand still; a standing character breathes there
    const int StillNeeded = 4;          // pictures in a row
    const double EndShare = 0.12, EndCentreShare = 0.02;
    const int RelearnAfter = 25;        // interface gone but the game is moving: it was changed or hidden, so learn it again

    readonly int[] _hudColour = new int[Pixels];
    readonly byte[] _survived = new byte[Pixels];
    int[]? _last, _anchor;
    int _still, _goneMoving;
    bool _wasGone, _replaced;

    public bool Loading { get; private set; }

    public void Reset()
    {
        Array.Clear(_survived);
        _last = _anchor = null;
        _still = _goneMoving = 0;
        _wasGone = _replaced = Loading = false;
    }

    /// <summary>Feed the next picture (0xRRGGBB per pixel). Returns true while a load screen is showing.</summary>
    public bool Feed(int[] now)
    {
        var last = _last;
        _last = now;
        if (last == null) return Loading = false;

        var (hud, gone) = CompareHud(now);
        bool hudGone = hud >= Pixels * MinHudShare && gone > hud * HudGoneShare;

        if (Loading)
        {
            var (all, centre) = Changed(_anchor!, now);
            if (!hudGone || all > Pixels * EndShare || centre > CentrePixels * EndCentreShare) { Loading = false; _still = 0; }
            return Loading;
        }

        var (moved, movedCentre) = Changed(last, now);
        // Hiding your interface leaves the world as it was; a load screen replaces everything at once.
        if (hudGone && !_wasGone) _replaced = moved - gone > (Pixels - hud) * MovedShare;
        _wasGone = hudGone;
        if (!hudGone)
        {
            _still = _goneMoving = 0;
            if (moved > Pixels * MovedShare) Learn(last, now);
            return false;
        }

        if (_replaced && moved <= Pixels * StillShare && movedCentre <= StillCentre && !Blank(now))
        {
            if (++_still >= StillNeeded) { Loading = true; _anchor = now; _goneMoving = 0; }
        }
        else
        {
            _still = 0;
            if (++_goneMoving >= RelearnAfter) { Array.Clear(_survived); _goneMoving = 0; }
        }
        return Loading;
    }

    void Learn(int[] last, int[] now)
    {
        for (int i = 0; i < Pixels; i++)
        {
            if (Same(last[i], now[i]) && (_survived[i] == 0 || Same(_hudColour[i], now[i])))
            {
                if (_survived[i] == 0) _hudColour[i] = now[i];
                if (_survived[i] < HudAfter) _survived[i]++;
            }
            else _survived[i] = 0;
        }
    }

    (int Hud, int Gone) CompareHud(int[] now)
    {
        int hud = 0, gone = 0;
        for (int i = 0; i < Pixels; i++)
        {
            if (_survived[i] < HudAfter) continue;
            hud++;
            if (!Same(_hudColour[i], now[i])) gone++;
        }
        return (hud, gone);
    }

    // The middle 40% of the width and height.
    const int CX0 = W * 3 / 10, CX1 = W * 7 / 10, CY0 = H * 3 / 10, CY1 = H * 7 / 10;
    const int CentrePixels = (CX1 - CX0) * (CY1 - CY0);

    static (int All, int Centre) Changed(int[] a, int[] b)
    {
        int all = 0, centre = 0;
        for (int y = 0, i = 0; y < H; y++)
            for (int x = 0; x < W; x++, i++)
                if (!Same(a[i], b[i])) { all++; if (x >= CX0 && x < CX1 && y >= CY0 && y < CY1) centre++; }
        return (all, centre);
    }

    /// <summary>One flat colour: a fade, or a full-screen game Windows won't let us see. Not evidence of anything.</summary>
    static bool Blank(int[] p)
    {
        int same = 0;
        foreach (var c in p) if (Same(c, p[0])) same++;
        return same > Pixels * 0.985;
    }

    static bool Same(int a, int b) =>
        Math.Abs((a >> 16 & 255) - (b >> 16 & 255)) <= Tolerance &&
        Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) <= Tolerance &&
        Math.Abs((a & 255) - (b & 255)) <= Tolerance;
}
