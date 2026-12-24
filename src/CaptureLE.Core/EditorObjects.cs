namespace CaptureLE.Core;

public enum BlurMode { Smooth, Pixelate }

/// <summary>Objet posé sur la capture. Immuable : modifier = remplacer (voir CaptureDocument.Replace).</summary>
[System.Text.Json.Serialization.JsonPolymorphic]
[System.Text.Json.Serialization.JsonDerivedType(typeof(BlurObject), "blur")]
[System.Text.Json.Serialization.JsonDerivedType(typeof(FillObject), "fill")]
[System.Text.Json.Serialization.JsonDerivedType(typeof(ImageObject), "image")]
[System.Text.Json.Serialization.JsonDerivedType(typeof(HighlightObject), "highlight")]
[System.Text.Json.Serialization.JsonDerivedType(typeof(ShapeObject), "shape")]
[System.Text.Json.Serialization.JsonDerivedType(typeof(CalloutObject), "callout")]
[System.Text.Json.Serialization.JsonDerivedType(typeof(MagnifyObject), "magnify")]
[System.Text.Json.Serialization.JsonDerivedType(typeof(SpotlightObject), "spotlight")]
[System.Text.Json.Serialization.JsonDerivedType(typeof(EraserObject), "eraser")]
[System.Text.Json.Serialization.JsonDerivedType(typeof(ArrowObject), "arrow")]
[System.Text.Json.Serialization.JsonDerivedType(typeof(PenObject), "pen")]
[System.Text.Json.Serialization.JsonDerivedType(typeof(StampObject), "stamp")]
[System.Text.Json.Serialization.JsonDerivedType(typeof(StepObject), "step")]
[System.Text.Json.Serialization.JsonDerivedType(typeof(TextObject), "text")]
public interface IEditorObject
{
    RectI Bounds { get; }
    void Render(PixelBuffer target);
}

public sealed record BlurObject(RectI Bounds, BlurMode Mode, int Intensity) : IRectObject, IMovable
{
    public RectI Rect => Bounds;
    public IEditorObject WithRect(RectI rect) => this with { Bounds = rect };
    public IEditorObject Offset(int dx, int dy) => this with { Bounds = Bounds with { X = Bounds.X + dx, Y = Bounds.Y + dy } };

    public void Render(PixelBuffer target)
    {
        if (Mode == BlurMode.Pixelate) Effects.Pixelate(target, Bounds, Intensity);
        else Effects.Blur(target, Bounds, Intensity);
    }
}

/// <summary>Remplissage figé : masque calculé au clic, couleur 0xAARRGGBB (0 = transparent).</summary>
public sealed record FillObject(bool[] Mask, RectI Bounds, uint Bgra) : IEditorObject
{
    /// <summary>Même remplissage sur un canevas changé : le masque (taille de l'image) suit le décalage.</summary>
    public FillObject OnCanvas(int dx, int dy, int oldWidth, int width, int height)
    {
        var mask = new bool[width * height];
        for (int y = Bounds.Y; y < Bounds.Bottom; y++)
            for (int x = Bounds.X; x < Bounds.Right; x++)
                if (Mask[y * oldWidth + x] && x + dx >= 0 && x + dx < width && y + dy >= 0 && y + dy < height)
                    mask[(y + dy) * width + x + dx] = true;
        var b = new RectI(Bounds.X + dx, Bounds.Y + dy, Bounds.Width, Bounds.Height).Intersect(new RectI(0, 0, width, height));
        return this with { Mask = mask, Bounds = b };
    }

    public void Render(PixelBuffer target)
    {
        for (int y = Bounds.Y; y < Bounds.Bottom; y++)
            for (int x = Bounds.X; x < Bounds.Right; x++)
                if (Mask[y * target.Width + x]) target.SetBgra(x, y, Bgra);
    }
}
