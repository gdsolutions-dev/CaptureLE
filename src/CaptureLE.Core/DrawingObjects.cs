namespace CaptureLE.Core;

static class GeometryMath
{
    public static double DistanceToSegment(PointI p, PointI a, PointI b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, len2 = dx * dx + dy * dy;
        double t = len2 == 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2, 0, 1);
        double cx = a.X + t * dx - p.X, cy = a.Y + t * dy - p.Y;
        return Math.Sqrt(cx * cx + cy * cy);
    }

    public static double DistanceToPath(PointI p, IReadOnlyList<PointI> points) =>
        points.Count == 1 ? DistanceToSegment(p, points[0], points[0])
            : Enumerable.Range(0, points.Count - 1).Min(i => DistanceToSegment(p, points[i], points[i + 1]));

    public static RectI PathBounds(IReadOnlyList<PointI> points, int margin)
    {
        int l = points.Min(p => p.X), t = points.Min(p => p.Y), r = points.Max(p => p.X), b = points.Max(p => p.Y);
        return VectorRender.Inflate(new RectI(l, t, r - l, b - t), margin);
    }
}

// ---------------- Loupe ----------------

/// <summary>Zoom en pourcentage (200 = x2). Bordure transparente ou d'épaisseur 0 = sans contour.</summary>
public sealed record MagnifyStyle(bool Circle, int Zoom, uint Border, int BorderWidth)
{
    public static MagnifyStyle Default => new(true, 200, 0xFFE53935, 5);
}

/// <summary>Loupe : grossit, dans sa zone, ce qui se trouve sous son centre (image et objets posés avant elle).</summary>
public sealed record MagnifyObject(RectI Rect, MagnifyStyle Style) : IRectObject, IMovable
{
    public RectI Bounds => Rect;
    public IEditorObject WithRect(RectI rect) => this with { Rect = rect };
    public IEditorObject Offset(int dx, int dy) => this with { Rect = Rect with { X = Rect.X + dx, Y = Rect.Y + dy } };

    public void Render(PixelBuffer target)
    {
        var area = Rect.Intersect(target.Bounds);
        if (area.IsEmpty) return;
        double cx = Rect.X + Rect.Width / 2.0, cy = Rect.Y + Rect.Height / 2.0, rx = Rect.Width / 2.0, ry = Rect.Height / 2.0;
        double f = 100.0 / Math.Clamp(Style.Zoom, 100, 1600);
        // Copie de la seule zone lue (la zone grossie, autour du centre) avant de modifier l'image.
        var read = new RectI((int)Math.Floor(cx - rx * f) - 1, (int)Math.Floor(cy - ry * f) - 1, (int)Math.Ceiling(Rect.Width * f) + 3, (int)Math.Ceiling(Rect.Height * f) + 3)
            .Intersect(target.Bounds);
        if (read.IsEmpty) return;
        var source = ImageOps.Crop(target, read);
        int bw = Style.Border >> 24 == 0 ? 0 : Math.Max(0, Style.BorderWidth);
        for (int y = area.Y; y < area.Bottom; y++)
            for (int x = area.X; x < area.Right; x++)
            {
                double nx = (x + 0.5 - cx) / rx, ny = (y + 0.5 - cy) / ry;
                double edge; // distance au bord, en pixels (approchée pour l'ellipse)
                if (Style.Circle)
                {
                    double n = Math.Sqrt(nx * nx + ny * ny);
                    if (n > 1) continue;
                    edge = (1 - n) * Math.Min(rx, ry);
                }
                else edge = Math.Min(Math.Min(x - Rect.X, Rect.Right - 1 - x), Math.Min(y - Rect.Y, Rect.Bottom - 1 - y));
                if (edge < bw) { target.SetBgra(x, y, Style.Border); continue; }
                int sx = Math.Clamp((int)Math.Floor(cx + (x + 0.5 - cx) * f) - read.X, 0, source.Width - 1);
                int sy = Math.Clamp((int)Math.Floor(cy + (y + 0.5 - cy) * f) - read.Y, 0, source.Height - 1);
                target.SetBgra(x, y, source.GetBgra(sx, sy));
            }
    }
}

// ---------------- Projecteur ----------------

/// <summary>Dim : assombrissement de l'extérieur en % ; Blur : flou de l'extérieur (0 = aucun).</summary>
public sealed record SpotlightStyle(int Dim, int Blur, bool Ellipse)
{
    public static SpotlightStyle Default => new(50, 0, false);
}

/// <summary>Projecteur : la zone reste nette, tout le reste est assombri (et flouté si demandé).</summary>
public sealed record SpotlightObject(RectI Rect, SpotlightStyle Style) : IRectObject, IMovable
{
    public RectI Bounds => Rect;
    public IEditorObject WithRect(RectI rect) => this with { Rect = rect };
    public IEditorObject Offset(int dx, int dy) => this with { Rect = Rect with { X = Rect.X + dx, Y = Rect.Y + dy } };

    bool Inside(int x, int y)
    {
        if (!Style.Ellipse) return Rect.Contains(new PointI(x, y));
        double nx = (x + 0.5 - (Rect.X + Rect.Width / 2.0)) / (Rect.Width / 2.0), ny = (y + 0.5 - (Rect.Y + Rect.Height / 2.0)) / (Rect.Height / 2.0);
        return nx * nx + ny * ny <= 1;
    }

    public void Render(PixelBuffer target)
    {
        var outside = target.Clone();
        if (Style.Blur > 0)
        {
            // Flou sur une copie réduite au quart puis ré-agrandie : même rendu flou, 16 fois moins de calcul.
            var small = ImageOps.Resize(target, Math.Max(1, target.Width / 4), Math.Max(1, target.Height / 4));
            Effects.Blur(small, small.Bounds, Math.Max(1, Style.Blur / 2));
            outside = ImageOps.Resize(small, target.Width, target.Height);
            Effects.Blur(outside, outside.Bounds, 8); // adoucit les blocs de l'agrandissement
        }
        int keep = 100 - Math.Clamp(Style.Dim, 0, 100);
        for (int y = 0; y < target.Height; y++)
            for (int x = 0; x < target.Width; x++)
            {
                if (Inside(x, y)) continue;
                int o = (y * target.Width + x) * 4;
                for (int c = 0; c < 3; c++) target.Pixels[o + c] = (byte)(outside.Pixels[o + c] * keep / 100);
                target.Pixels[o + 3] = outside.Pixels[o + 3];
            }
    }
}

// ---------------- Stylo / Gomme ----------------

public sealed record PenStyle(uint Color, int Thickness, int Opacity)
{
    public static PenStyle Default => new(0xFFE53935, 4, 100);
}

/// <summary>Tracé à main levée.</summary>
public sealed record PenObject(PointI[] Points, PenStyle Style) : IMovable
{
    public RectI Bounds => GeometryMath.PathBounds(Points, Style.Thickness / 2 + 1);
    public bool IsNear(PointI p) => GeometryMath.DistanceToPath(p, Points) <= Style.Thickness / 2.0 + 6;
    public IEditorObject Offset(int dx, int dy) => this with { Points = Points.Select(p => new PointI(p.X + dx, p.Y + dy)).ToArray() };
    public void Render(PixelBuffer target) => VectorRender.Draw(this, target, Style.Opacity);
}

/// <summary>Gomme : rend transparent ce qui est sous le tracé (image et objets posés avant elle).</summary>
public sealed record EraserObject(PointI[] Points, int Size) : IEditorObject
{
    public RectI Bounds => GeometryMath.PathBounds(Points, Size / 2 + 1);
    public bool IsNear(PointI p) => GeometryMath.DistanceToPath(p, Points) <= Size / 2.0 + 4;

    public void Render(PixelBuffer target)
    {
        if (VectorRender.Rasterizer is null) return;
        var b = Bounds;
        var mask = VectorRender.Rasterizer(this);
        var area = b.Intersect(target.Bounds);
        for (int y = area.Y; y < area.Bottom; y++)
            for (int x = area.X; x < area.Right; x++)
            {
                int a = mask.Pixels[((y - b.Y) * mask.Width + (x - b.X)) * 4 + 3];
                if (a == 0) continue;
                int o = (y * target.Width + x) * 4 + 3;
                target.Pixels[o] = (byte)(target.Pixels[o] * (255 - a) / 255);
            }
    }
}
