namespace CaptureLE.Core;

/// <summary>Flou et pixelisation appliqués en place sur une zone (bornée à l'image).</summary>
public static class Effects
{
    public static int BlockSize(int intensity) => Math.Max(2, (int)Math.Round(Math.Clamp(intensity, 1, 100) * 0.3));
    public static int Radius(int intensity) => Math.Max(1, (int)Math.Round(Math.Clamp(intensity, 1, 100) * 0.25));

    public static void Pixelate(PixelBuffer img, RectI area, int intensity)
    {
        var r = area.Intersect(img.Bounds);
        if (r.IsEmpty) return;
        int block = BlockSize(intensity), w = img.Width;
        var px = img.Pixels;
        for (int by = r.Y; by < r.Bottom; by += block)
            for (int bx = r.X; bx < r.Right; bx += block)
            {
                int ex = Math.Min(bx + block, r.Right), ey = Math.Min(by + block, r.Bottom);
                long b = 0, g = 0, rr = 0, a = 0;
                for (int y = by; y < ey; y++)
                    for (int x = bx; x < ex; x++)
                    {
                        int o = (y * w + x) * 4;
                        b += px[o]; g += px[o + 1]; rr += px[o + 2]; a += px[o + 3];
                    }
                long n = (long)(ex - bx) * (ey - by);
                byte cb = (byte)(b / n), cg = (byte)(g / n), cr = (byte)(rr / n), ca = (byte)(a / n);
                for (int y = by; y < ey; y++)
                    for (int x = bx; x < ex; x++)
                    {
                        int o = (y * w + x) * 4;
                        px[o] = cb; px[o + 1] = cg; px[o + 2] = cr; px[o + 3] = ca;
                    }
            }
    }

    /// <summary>Approximation gaussienne : 3 passes de flou boîte H+V. Seuls les pixels de la zone sont lus
    /// (bords répétés), donc rien d'extérieur ne déteint dedans.</summary>
    public static void Blur(PixelBuffer img, RectI area, int intensity)
    {
        var r = area.Intersect(img.Bounds);
        if (r.IsEmpty) return;
        int rad = Radius(intensity), w = r.Width, h = r.Height;
        var buf = new float[w * h * 4];
        var tmp = new float[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                for (int c = 0; c < 4; c++)
                    buf[(y * w + x) * 4 + c] = img.Pixels[((r.Y + y) * img.Width + r.X + x) * 4 + c];

        for (int pass = 0; pass < 3; pass++)
        {
            BoxPass(buf, tmp, w, h, rad, horizontal: true);
            BoxPass(tmp, buf, w, h, rad, horizontal: false);
        }

        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                for (int c = 0; c < 4; c++)
                    img.Pixels[((r.Y + y) * img.Width + r.X + x) * 4 + c] = (byte)Math.Clamp(Math.Round(buf[(y * w + x) * 4 + c]), 0, 255);
    }

    static void BoxPass(float[] src, float[] dst, int w, int h, int rad, bool horizontal)
    {
        int len = horizontal ? w : h, lines = horizontal ? h : w;
        float norm = 1f / (2 * rad + 1);
        int Idx(int line, int i) => (horizontal ? line * w + i : i * w + line) * 4;
        for (int line = 0; line < lines; line++)
            for (int c = 0; c < 4; c++)
            {
                float sum = 0;
                for (int k = -rad; k <= rad; k++) sum += src[Idx(line, Math.Clamp(k, 0, len - 1)) + c];
                for (int i = 0; i < len; i++)
                {
                    dst[Idx(line, i) + c] = sum * norm;
                    sum += src[Idx(line, Math.Min(i + rad + 1, len - 1)) + c] - src[Idx(line, Math.Max(i - rad, 0)) + c];
                }
            }
    }
}
