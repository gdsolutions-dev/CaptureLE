namespace CaptureLE.Core;

// ---------------- Tampons ----------------

public enum StampKind { Check, Cross, Warning, Info, Question, Exclamation, Star, Heart, ArrowRight, Plus }

public sealed record StampStyle(StampKind Kind, int Size)
{
    public static StampStyle Default => new(StampKind.Check, 64);
}

/// <summary>Tampon : pictogramme prêt à poser (coche, croix, attention…), toujours carré.</summary>
public sealed record StampObject(RectI Rect, StampKind Kind) : IRectObject, IMovable
{
    public RectI Bounds => Rect;
    public IEditorObject WithRect(RectI rect) => this with { Rect = rect with { Height = rect.Width } };
    public IEditorObject Offset(int dx, int dy) => this with { Rect = Rect with { X = Rect.X + dx, Y = Rect.Y + dy } };
    public void Render(PixelBuffer target) => VectorRender.Draw(this, target, 100);
}

// ---------------- Effets d'image ----------------

public enum TornEdges { None, Bottom, Right, BottomRight, All }

/// <summary>Effets appliqués à toute l'image, après les annotations. L'ombre portée agrandit l'image : elle n'est appliquée
/// qu'à l'export (Copier, Enregistrer).</summary>
public sealed record ImageEffects(int BorderWidth, uint BorderColor, TornEdges Torn, bool Grayscale, string Watermark, bool Shadow)
{
    public static ImageEffects None => new(0, 0xFF000000, TornEdges.None, false, "", false);

    public ImageEffects With(bool grayscale) => this with { Grayscale = grayscale };

    public void Apply(PixelBuffer img)
    {
        if (Grayscale) ToGrayscale(img);
        if (Watermark.Trim().Length > 0) DrawWatermark(img, Watermark.Trim());
        if (BorderWidth > 0) DrawBorder(img, BorderWidth, BorderColor);
        if (Torn != TornEdges.None) Tear(img, Torn);
    }

    /// <summary>Image finale à copier ou enregistrer.</summary>
    public PixelBuffer Finish(PixelBuffer composed) => Shadow ? AddShadow(composed) : composed;

    static void ToGrayscale(PixelBuffer img)
    {
        var p = img.Pixels;
        for (int i = 0; i < p.Length; i += 4)
        {
            byte l = (byte)Math.Round(0.114 * p[i] + 0.587 * p[i + 1] + 0.299 * p[i + 2]);
            p[i] = p[i + 1] = p[i + 2] = l;
        }
    }

    static void DrawBorder(PixelBuffer img, int width, uint color)
    {
        for (int y = 0; y < img.Height; y++)
            for (int x = 0; x < img.Width; x++)
                if (x < width || y < width || x >= img.Width - width || y >= img.Height - width) img.SetBgra(x, y, color);
    }

    static void DrawWatermark(PixelBuffer img, string text)
    {
        var style = TextStyle.Default with { Size = Math.Max(16, img.Width / 12), Color = 0xFF808080, Bold = true, Align = TextAlign.Center };
        var t = TextObject.Fit(new TextObject(new RectI(0, 0, 0, 0), text, style, AutoWidth: true));
        t = t with { Rect = t.Rect with { X = (img.Width - t.Rect.Width) / 2, Y = (img.Height - t.Rect.Height) / 2 } };
        VectorRender.Draw(t, img, 35);
    }

    /// <summary>Bords déchirés : une ligne en dents irrégulières, au-delà de laquelle l'image devient transparente.</summary>
    static void Tear(PixelBuffer img, TornEdges edges)
    {
        int depth = Math.Max(6, Math.Min(img.Width, img.Height) / 30);
        int Jag(int i) // profondeur 2..depth, motif pseudo-aléatoire stable
        {
            uint h = (uint)(i / Math.Max(3, depth / 2)) * 2654435761u;
            int a = (int)(h >> 28) % (depth - 1) + 2, b = (int)((h * 2246822519u) >> 28) % (depth - 1) + 2;
            double t = (double)(i % Math.Max(3, depth / 2)) / Math.Max(3, depth / 2);
            return (int)Math.Round(a + (b - a) * t);
        }
        bool bottom = edges is TornEdges.Bottom or TornEdges.BottomRight or TornEdges.All;
        bool right = edges is TornEdges.Right or TornEdges.BottomRight or TornEdges.All;
        bool all = edges == TornEdges.All;
        for (int y = 0; y < img.Height; y++)
            for (int x = 0; x < img.Width; x++)
            {
                bool cut = (bottom && y >= img.Height - Jag(x)) || (right && x >= img.Width - Jag(y + 7919))
                        || (all && (y < Jag(x + 104729) || x < Jag(y + 1299709)));
                if (cut) img.SetBgra(x, y, 0);
            }
    }

    static PixelBuffer AddShadow(PixelBuffer img)
    {
        int m = Math.Max(8, Math.Min(img.Width, img.Height) / 40), off = m / 2;
        var result = new PixelBuffer(img.Width + 2 * m, img.Height + 2 * m);
        var shadow = new PixelBuffer(result.Width, result.Height);
        for (int y = 0; y < img.Height; y++)
            for (int x = 0; x < img.Width; x++)
                shadow.Pixels[((y + m + off) * shadow.Width + x + m + off) * 4 + 3] = (byte)(img.Pixels[(y * img.Width + x) * 4 + 3] / 2);
        Effects.Blur(shadow, shadow.Bounds, Math.Min(100, m * 2));
        result.BlendOver(shadow, 0, 0, 100);
        result.BlendOver(img, m, m, 100);
        return result;
    }
}
