using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using CaptureLE.Core;

namespace CaptureLE;

static class ScreenCapturer
{
    /// <summary>Fige tout l'écran virtuel (tous moniteurs) en pixels physiques (app PerMonitorV2).</summary>
    public static PixelBuffer CaptureVirtualScreen(bool includeCursor, out RectI virtualBoundsPx)
    {
        var vs = System.Windows.Forms.SystemInformation.VirtualScreen;
        virtualBoundsPx = new RectI(vs.X, vs.Y, vs.Width, vs.Height);
        using var bmp = new Bitmap(vs.Width, vs.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.CopyFromScreen(vs.X, vs.Y, 0, 0, vs.Size, CopyPixelOperation.SourceCopy);
            if (includeCursor)
            {
                var hdc = g.GetHdc();
                try { Native.DrawCursor(hdc, vs.X, vs.Y); }
                finally { g.ReleaseHdc(hdc); }
            }
        }
        return ToPixelBuffer(bmp);
    }

    /// <summary>Copie d'une zone de l'écran (pixels physiques), sans le pointeur.</summary>
    public static PixelBuffer CaptureRect(RectI r)
    {
        using var bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.X, r.Y, 0, 0, new Size(r.Width, r.Height), CopyPixelOperation.SourceCopy);
        return ToPixelBuffer(bmp);
    }

    static PixelBuffer ToPixelBuffer(Bitmap bmp)
    {
        var buf = new PixelBuffer(bmp.Width, bmp.Height);
        var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int row = bmp.Width * 4;
            for (int y = 0; y < bmp.Height; y++)
                Marshal.Copy(data.Scan0 + y * data.Stride, buf.Pixels, y * row, row);
        }
        finally { bmp.UnlockBits(data); }
        for (int i = 3; i < buf.Pixels.Length; i += 4) buf.Pixels[i] = 255; // l'écran est opaque
        return buf;
    }
}
