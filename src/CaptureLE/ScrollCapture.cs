using System.Runtime.InteropServices;
using CaptureLE.Core;

namespace CaptureLE;

/// <summary>Capture défilante : fait tourner la molette au-dessus de la fenêtre, capture la zone à chaque pas et assemble.
/// Remonte d'abord au début ; s'arrête en fin de page, à la taille maximale, ou sur Échap.</summary>
static class ScrollCapture
{
    const int MaxLength = 30000, MaxSteps = 300, Notch = 120;

    public static async Task<PixelBuffer?> RunAsync(RectI window, bool horizontal)
    {
        var area = ScrollArea(window);
        bool cancelled = false;
        using var esc = new HotkeyManager(() => cancelled = true);
        esc.TryRegister(new Hotkey(HotkeyModifiers.None, 0x1B));
        var cursor = System.Windows.Forms.Cursor.Position;
        // Molette au milieu de la zone : Windows l'envoie à la fenêtre sous le pointeur.
        SetCursorPos(area.X + area.Width / 2, area.Y + area.Height / 2);
        try
        {
            PixelBuffer Grab() => horizontal ? ImageOps.RotateRight(ScreenCapturer.CaptureRect(area)) : ScreenCapturer.CaptureRect(area);

            // Retour au début : de grands coups de molette tant que l'image change.
            var frame = await StableAsync(Grab);
            for (int i = 0; i < 100 && !cancelled; i++)
            {
                Wheel(horizontal, 10 * Notch * (horizontal ? -1 : 1));
                var next = await StableAsync(Grab);
                if (Same(next, frame)) break;
                frame = next;
            }

            var stitcher = new ScrollStitcher(frame);
            int notches = 3;
            for (int i = 0; i < MaxSteps && !cancelled && stitcher.Height < MaxLength; i++)
            {
                Wheel(horizontal, notches * Notch * (horizontal ? 1 : -1));
                if (!stitcher.Add(await StableAsync(Grab))) break;
                // Pas suivant : environ 60 % de la hauteur visible, pour garder du recouvrement.
                double perNotch = (double)stitcher.LastShift / notches;
                notches = Math.Clamp((int)(frame.Height * 0.6 / perNotch), 1, 30);
            }
            var result = stitcher.Result();
            return horizontal ? ImageOps.RotateLeft(result) : result;
        }
        finally
        {
            SetCursorPos(cursor.X, cursor.Y);
        }
    }

    /// <summary>Attend que l'affichage ne bouge plus (défilement doux, chargement) : deux captures identiques, 1,5 s au plus.</summary>
    static async Task<PixelBuffer> StableAsync(Func<PixelBuffer> grab)
    {
        await Task.Delay(120);
        var a = grab();
        for (int t = 0; t < 15; t++)
        {
            await Task.Delay(100);
            var b = grab();
            if (Same(a, b)) return b;
            a = b;
        }
        return a;
    }

    static bool Same(PixelBuffer a, PixelBuffer b) => a.Pixels.AsSpan().SequenceEqual(b.Pixels);

    /// <summary>La sous-fenêtre au centre (zone de la page d'un navigateur, d'un document…) si elle occupe une bonne partie
    /// de la fenêtre ; sinon toute la fenêtre. Les barres fixes qui restent sont repérées à l'assemblage.</summary>
    static RectI ScrollArea(RectI window)
    {
        var child = WindowFromPoint(new POINT { X = window.X + window.Width / 2, Y = window.Y + window.Height / 2 });
        if (child != IntPtr.Zero && GetWindowRect(child, out var r))
        {
            var inner = new RectI(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top).Intersect(window);
            if ((long)inner.Width * inner.Height >= (long)window.Width * window.Height * 3 / 10) return inner;
        }
        return window;
    }

    static void Wheel(bool horizontal, int delta)
    {
        var input = new INPUT { type = 0, mi = new MOUSEINPUT { mouseData = delta, dwFlags = horizontal ? 0x1000 : 0x0800 } }; // HWHEEL / WHEEL
        SendInput(1, [input], Marshal.SizeOf<INPUT>());
    }

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy, mouseData, dwFlags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Explicit)] struct INPUT { [FieldOffset(0)] public int type; [FieldOffset(8)] public MOUSEINPUT mi; } // x64

    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
}
