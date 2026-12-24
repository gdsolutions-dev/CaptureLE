namespace CaptureLE.Core;

/// <summary>Détecte la « boîte » sous un point : région de couleur quasi uniforme (boîte de dialogue, carte, panneau…),
/// renvoyée sous forme de rectangle englobant. Les textes et champs intérieurs sont des trous, ils n'ôtent rien.</summary>
public static class RegionFinder
{
    const int Tolerance = 10; // écart max par canal avec la couleur de départ

    /// <summary>Rectangle de la région uniforme autour de p, ou null (hors image, région = image entière ou trop petite).</summary>
    public static RectI? Find(PixelBuffer img, PointI p)
    {
        if (!img.Bounds.Contains(p)) return null;
        uint seed = Dominant(img, p);
        int w = img.Width, h = img.Height;
        var px = img.Pixels;
        var seen = new bool[w * h];
        var stack = new Stack<int>();
        int x0 = p.X, y0 = p.Y, x1 = p.X, y1 = p.Y;

        bool Match(int i) => !seen[i] && Close(px, i * 4, seed);
        void Push(int x, int y)
        {
            int i = y * w + x;
            if (Match(i)) { seen[i] = true; stack.Push(i); }
        }

        // Départ : le pixel dominant voisin du point (on peut viser un texte), pas forcément le point lui-même.
        int start = FindSeedPixel(img, p, seed);
        if (start < 0) return null;
        seen[start] = true;
        stack.Push(start);
        x0 = x1 = start % w;
        y0 = y1 = start / w;
        while (stack.Count > 0)
        {
            int i = stack.Pop(), x = i % w, y = i / w;
            if (x < x0) x0 = x; else if (x > x1) x1 = x;
            if (y < y0) y0 = y; else if (y > y1) y1 = y;
            if (x > 0) Push(x - 1, y);
            if (x < w - 1) Push(x + 1, y);
            if (y > 0) Push(x, y - 1);
            if (y < h - 1) Push(x, y + 1);
        }
        var r = new RectI(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
        return r.Width < 20 || r.Height < 20 || r == img.Bounds ? null : r;
    }

    static bool Close(byte[] px, int o, uint c) =>
        Math.Abs(px[o] - (int)(c & 0xFF)) <= Tolerance
        && Math.Abs(px[o + 1] - (int)((c >> 8) & 0xFF)) <= Tolerance
        && Math.Abs(px[o + 2] - (int)((c >> 16) & 0xFF)) <= Tolerance;

    /// <summary>Couleur la plus fréquente (valeurs groupées par 8) dans le voisinage 21×21 du point.</summary>
    static uint Dominant(PixelBuffer img, PointI p)
    {
        var counts = new Dictionary<uint, int>();
        uint best = img.GetBgra(p.X, p.Y);
        int bestN = 0;
        for (int y = Math.Max(0, p.Y - 10); y <= Math.Min(img.Height - 1, p.Y + 10); y++)
            for (int x = Math.Max(0, p.X - 10); x <= Math.Min(img.Width - 1, p.X + 10); x++)
            {
                uint c = img.GetBgra(x, y);
                uint key = c & 0x00F8F8F8;
                int n = counts.GetValueOrDefault(key) + 1;
                counts[key] = n;
                if (n > bestN) { bestN = n; best = c; }
            }
        return best;
    }

    /// <summary>Pixel du voisinage dont la couleur colle à seed, le plus proche du point (anneaux croissants).</summary>
    static int FindSeedPixel(PixelBuffer img, PointI p, uint seed)
    {
        for (int d = 0; d <= 10; d++)
            for (int y = Math.Max(0, p.Y - d); y <= Math.Min(img.Height - 1, p.Y + d); y++)
                for (int x = Math.Max(0, p.X - d); x <= Math.Min(img.Width - 1, p.X + d); x++)
                    if (Close(img.Pixels, (y * img.Width + x) * 4, seed)) return y * img.Width + x;
        return -1;
    }
}
