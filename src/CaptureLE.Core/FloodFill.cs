namespace CaptureLE.Core;

/// <summary>Pot de peinture : zone contiguë (4-connexité) de couleur proche du pixel cliqué.</summary>
public static class FloodFill
{
    /// <summary>Masque Width*Height (index y*Width+x). Un voisin est inclus si chaque canal B,G,R,A
    /// diffère du pixel de départ d'au plus tolerancePercent*255/100.</summary>
    public static bool[] ComputeMask(PixelBuffer img, int x, int y, int tolerancePercent)
    {
        int w = img.Width, h = img.Height;
        var mask = new bool[w * h];
        if (x < 0 || y < 0 || x >= w || y >= h) return mask;

        int tol = (int)Math.Round(Math.Clamp(tolerancePercent, 0, 100) * 255 / 100.0);
        var px = img.Pixels;
        int s = (y * w + x) * 4;
        byte sb = px[s], sg = px[s + 1], sr = px[s + 2], sa = px[s + 3];

        bool Match(int i)
        {
            int o = i * 4;
            return Math.Abs(px[o] - sb) <= tol && Math.Abs(px[o + 1] - sg) <= tol
                && Math.Abs(px[o + 2] - sr) <= tol && Math.Abs(px[o + 3] - sa) <= tol;
        }

        var stack = new Stack<int>();
        stack.Push(y * w + x);
        mask[y * w + x] = true;
        while (stack.Count > 0)
        {
            int i = stack.Pop(), cx = i % w, cy = i / w;
            void Visit(int j) { if (!mask[j] && Match(j)) { mask[j] = true; stack.Push(j); } }
            if (cx > 0) Visit(i - 1);
            if (cx < w - 1) Visit(i + 1);
            if (cy > 0) Visit(i - w);
            if (cy < h - 1) Visit(i + w);
        }
        return mask;
    }

    public static RectI Bounds(bool[] mask, int width, int height)
    {
        int minX = width, minY = height, maxX = -1, maxY = -1;
        for (int i = 0; i < mask.Length; i++)
        {
            if (!mask[i]) continue;
            int x = i % width, y = i / width;
            if (x < minX) minX = x;
            if (x > maxX) maxX = x;
            if (y < minY) minY = y;
            if (y > maxY) maxY = y;
        }
        return maxX < 0 ? default : new RectI(minX, minY, maxX - minX + 1, maxY - minY + 1);
    }
}
