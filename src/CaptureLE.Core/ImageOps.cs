namespace CaptureLE.Core;

/// <summary>Transformations de l'image entière (nouvelle image, l'originale n'est pas modifiée).</summary>
public static class ImageOps
{
    static PixelBuffer Map(PixelBuffer src, int w, int h, Func<int, int, (int X, int Y)> source)
    {
        var dst = new PixelBuffer(w, h);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var (sx, sy) = source(x, y);
                Buffer.BlockCopy(src.Pixels, (sy * src.Width + sx) * 4, dst.Pixels, (y * w + x) * 4, 4);
            }
        return dst;
    }

    public static PixelBuffer RotateRight(PixelBuffer s) => Map(s, s.Height, s.Width, (x, y) => (y, s.Height - 1 - x));
    public static PixelBuffer RotateLeft(PixelBuffer s) => Map(s, s.Height, s.Width, (x, y) => (s.Width - 1 - y, x));
    public static PixelBuffer FlipHorizontal(PixelBuffer s) => Map(s, s.Width, s.Height, (x, y) => (s.Width - 1 - x, y));
    public static PixelBuffer FlipVertical(PixelBuffer s) => Map(s, s.Width, s.Height, (x, y) => (x, s.Height - 1 - y));

    public static PixelBuffer Crop(PixelBuffer s, RectI r)
    {
        r = r.Intersect(s.Bounds);
        return Map(s, r.Width, r.Height, (x, y) => (r.X + x, r.Y + y));
    }

    /// <summary>Nouveau canevas <paramref name="r"/>, en coordonnées de <paramref name="s"/> : plus petit, il recadre ;
    /// plus grand, la partie ajoutée prend la couleur <paramref name="fill"/> (0 = transparent).</summary>
    public static PixelBuffer Canvas(PixelBuffer s, RectI r, uint fill = 0)
    {
        var dst = new PixelBuffer(r.Width, r.Height);
        if (fill != 0)
            for (int y = 0; y < r.Height; y++)
                for (int x = 0; x < r.Width; x++) dst.SetBgra(x, y, fill);
        var keep = r.Intersect(s.Bounds);
        for (int y = keep.Y; y < keep.Bottom; y++)
            Buffer.BlockCopy(s.Pixels, (y * s.Width + keep.X) * 4, dst.Pixels, ((y - r.Y) * r.Width + keep.X - r.X) * 4, keep.Width * 4);
        return dst;
    }

    /// <summary>Redimensionnement par moyenne de zone (réduction sans crénelage ; agrandissement au plus proche voisin).</summary>
    public static PixelBuffer Resize(PixelBuffer s, int w, int h)
    {
        w = Math.Max(1, w); h = Math.Max(1, h);
        var dst = new PixelBuffer(w, h);
        double fx = (double)s.Width / w, fy = (double)s.Height / h;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                // zone source couverte par le pixel cible (au moins 1 px)
                double x0 = x * fx, y0 = y * fy, x1 = Math.Max(x0 + 1, (x + 1) * fx), y1 = Math.Max(y0 + 1, (y + 1) * fy);
                int ix0 = Math.Min((int)x0, s.Width - 1), iy0 = Math.Min((int)y0, s.Height - 1);
                int ix1 = Math.Clamp((int)Math.Ceiling(x1), ix0 + 1, s.Width), iy1 = Math.Clamp((int)Math.Ceiling(y1), iy0 + 1, s.Height);
                long b = 0, g = 0, r = 0, a = 0, n = 0;
                for (int sy = iy0; sy < iy1; sy++)
                    for (int sx = ix0; sx < ix1; sx++)
                    {
                        int o = (sy * s.Width + sx) * 4;
                        b += s.Pixels[o]; g += s.Pixels[o + 1]; r += s.Pixels[o + 2]; a += s.Pixels[o + 3]; n++;
                    }
                int d = (y * w + x) * 4;
                dst.Pixels[d] = (byte)(b / n); dst.Pixels[d + 1] = (byte)(g / n); dst.Pixels[d + 2] = (byte)(r / n); dst.Pixels[d + 3] = (byte)(a / n);
            }
        return dst;
    }

    /// <summary>Retire la bande [start, end) (colonnes si vertical, sinon lignes) et recolle les deux bords. Null si rien ne resterait.</summary>
    public static PixelBuffer? CutOut(PixelBuffer s, bool vertical, int start, int end)
    {
        int size = vertical ? s.Width : s.Height;
        start = Math.Clamp(start, 0, size); end = Math.Clamp(end, start, size);
        int cut = end - start;
        if (cut == 0 || cut >= size) return cut == 0 ? s.Clone() : null;
        return vertical
            ? Map(s, s.Width - cut, s.Height, (x, y) => (x < start ? x : x + cut, y))
            : Map(s, s.Width, s.Height - cut, (x, y) => (x, y < start ? y : y + cut));
    }
}
