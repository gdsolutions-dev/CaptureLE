namespace CaptureLE.Core;

/// <summary>Objet défini par un rectangle (redimensionnable par ses coins).</summary>
public interface IRectObject : IEditorObject
{
    RectI Rect { get; }
    IEditorObject WithRect(RectI rect);
}

/// <summary>Objet qu'on peut déplacer d'un bloc.</summary>
public interface IMovable : IEditorObject
{
    IEditorObject Offset(int dx, int dy);
}

/// <summary>Le dessin vectoriel (formes, flèches, pastilles avec texte) a besoin d'un moteur de rendu : l'app WPF le fournit.
/// Sans lui (tests), ces objets ne dessinent rien.</summary>
public static class VectorRender
{
    // ponytail: point d'injection global ; un rasteriseur Core pur si l'app quitte un jour WPF.
    public static Func<IEditorObject, PixelBuffer>? Rasterizer { get; set; }

    /// <summary>Dessine l'objet (sprite de la taille de ses Bounds) par-dessus l'image, avec son opacité.</summary>
    public static void Draw(IEditorObject o, PixelBuffer target, int opacity)
    {
        if (Rasterizer is null) return;
        var b = o.Bounds;
        target.BlendOver(Rasterizer(o), b.X, b.Y, opacity);
    }

    /// <summary>Marge autour d'un objet pour son ombre portée.</summary>
    public static int ShadowMargin(int size) => Math.Max(3, size / 6);

    internal static RectI Inflate(RectI r, int m) => new(r.X - m, r.Y - m, r.Width + 2 * m, r.Height + 2 * m);
}

/// <summary>Surligneur : teinte l'image comme un fluo (multiplication) — le texte noir reste lisible.</summary>
public sealed record HighlightObject(RectI Rect, uint Color) : IRectObject, IMovable
{
    public RectI Bounds => Rect;
    public IEditorObject WithRect(RectI rect) => this with { Rect = rect };
    public IEditorObject Offset(int dx, int dy) => this with { Rect = Rect with { X = Rect.X + dx, Y = Rect.Y + dy } };

    public void Render(PixelBuffer target)
    {
        var r = Rect.Intersect(target.Bounds);
        byte cb = (byte)Color, cg = (byte)(Color >> 8), cr = (byte)(Color >> 16);
        for (int y = r.Y; y < r.Bottom; y++)
            for (int x = r.X; x < r.Right; x++)
            {
                int o = (y * target.Width + x) * 4;
                target.Pixels[o] = (byte)((target.Pixels[o] * cb + 127) / 255);
                target.Pixels[o + 1] = (byte)((target.Pixels[o + 1] * cg + 127) / 255);
                target.Pixels[o + 2] = (byte)((target.Pixels[o + 2] * cr + 127) / 255);
            }
    }
}

public enum ShapeKind { Rectangle, RoundedRectangle, Ellipse }

/// <summary>Fill 0 = pas de remplissage ; Stroke 0 = pas de contour.</summary>
public sealed record ShapeStyle(ShapeKind Kind, uint Stroke, uint Fill, int Thickness, int Opacity, bool Shadow)
{
    public static ShapeStyle Default => new(ShapeKind.Rectangle, 0xFFE53935, 0, 4, 100, false);
}

public sealed record ShapeObject(RectI Rect, ShapeStyle Style) : IRectObject, IMovable
{
    public RectI Bounds => VectorRender.Inflate(Rect, (Style.Thickness + 1) / 2 + (Style.Shadow ? VectorRender.ShadowMargin(Math.Min(Rect.Width, Rect.Height)) : 0));
    public IEditorObject WithRect(RectI rect) => this with { Rect = rect };
    public IEditorObject Offset(int dx, int dy) => this with { Rect = Rect with { X = Rect.X + dx, Y = Rect.Y + dy } };
    public void Render(PixelBuffer target) => VectorRender.Draw(this, target, Style.Opacity);
}

public enum ArrowEnds { None, End, Both }

public sealed record ArrowStyle(uint Color, int Thickness, ArrowEnds Ends, bool Dashed, int Opacity, bool Shadow)
{
    public static ArrowStyle Default => new(0xFFE53935, 5, ArrowEnds.End, false, 100, false);
}

/// <summary>Ligne ou flèche de Start vers End (la pointe est côté End).</summary>
public sealed record ArrowObject(PointI Start, PointI End, ArrowStyle Style) : IMovable
{
    public double HeadLength => Math.Max(10, Style.Thickness * 3.5);

    public RectI Bounds
    {
        get
        {
            int m = (int)Math.Ceiling(HeadLength / 2 + Style.Thickness / 2.0) + 1 + (Style.Shadow ? VectorRender.ShadowMargin((int)HeadLength * 2) : 0);
            return VectorRender.Inflate(RectI.FromPoints(Start.X, Start.Y, End.X, End.Y), m);
        }
    }

    public IEditorObject Offset(int dx, int dy) =>
        this with { Start = new PointI(Start.X + dx, Start.Y + dy), End = new PointI(End.X + dx, End.Y + dy) };

    /// <summary>Clic sur le trait (et pas seulement dans le rectangle englobant).</summary>
    public bool IsNear(PointI p) => GeometryMath.DistanceToSegment(p, Start, End) <= Style.Thickness / 2.0 + 6;

    public void Render(PixelBuffer target) => VectorRender.Draw(this, target, Style.Opacity);
}
