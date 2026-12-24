namespace CaptureLE.Core;

/// <summary>Morceau d'image découpé dans la capture (outil Déplacement) : déplaçable et redimensionnable.</summary>
public sealed record ImageObject(RectI Rect, PixelBuffer Pixels) : IRectObject, IMovable
{
    public RectI Bounds => Rect;
    public IEditorObject WithRect(RectI rect) => this with { Rect = rect };
    public IEditorObject Offset(int dx, int dy) => this with { Rect = Rect with { X = Rect.X + dx, Y = Rect.Y + dy } };

    // Pixels redimensionnés, calculés une fois par objet (immuable) plutôt qu'à chaque affichage.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ImageObject, PixelBuffer> Scaled = new();

    public void Render(PixelBuffer target)
    {
        var src = Rect.Width == Pixels.Width && Rect.Height == Pixels.Height ? Pixels
            : Scaled.GetValue(this, o => ImageOps.Resize(o.Pixels, o.Rect.Width, o.Rect.Height));
        target.BlendOver(src, Rect.X, Rect.Y, 100);
    }

    /// <summary>Couleur moyenne de l'anneau de pixels qui entoure la zone (pour combler le trou laissé).</summary>
    public static uint SurroundingColor(PixelBuffer img, RectI area)
    {
        var ring = new RectI(area.X - 1, area.Y - 1, area.Width + 2, area.Height + 2).Intersect(img.Bounds);
        long b = 0, g = 0, r = 0, n = 0;
        for (int y = ring.Y; y < ring.Bottom; y++)
            for (int x = ring.X; x < ring.Right; x++)
            {
                if (area.Contains(new PointI(x, y))) continue;
                uint p = img.GetBgra(x, y);
                b += p & 0xFF; g += (p >> 8) & 0xFF; r += (p >> 16) & 0xFF; n++;
            }
        if (n == 0) return 0xFFFFFFFF;
        return 0xFF000000 | (uint)(r / n) << 16 | (uint)(g / n) << 8 | (uint)(b / n);
    }
}
