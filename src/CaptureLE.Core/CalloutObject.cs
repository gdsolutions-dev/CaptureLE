namespace CaptureLE.Core;

public enum CalloutShape { Rounded, Rectangle, Ellipse }

public sealed record CalloutStyle(CalloutShape Shape, uint Fill, uint Stroke, int Thickness, uint TextColor, int TextSize, bool Bold, bool Shadow, int Opacity)
{
    public static CalloutStyle Default => new(CalloutShape.Rounded, 0xFFFFFFFF, 0xFFE53935, 3, 0xFF222222, 22, false, true, 100);

    /// <summary>Style du texte à l'intérieur de la bulle (centré).</summary>
    public TextStyle InnerText => new("Segoe UI", TextSize, Bold, false, TextColor, 0, TextAlign.Center, false, false, 100);
}

/// <summary>Légende : bulle (Rect) avec une queue qui pointe vers Tail, et du texte centré dedans.</summary>
public sealed record CalloutObject(RectI Rect, PointI Tail, string Text, CalloutStyle Style) : IRectObject, IMovable
{
    /// <summary>Queue par défaut : sous la bulle, vers la gauche.</summary>
    public static PointI DefaultTail(RectI body) => new(body.X + body.Width / 4, body.Bottom + body.Height * 6 / 10);

    public RectI Bounds
    {
        get
        {
            var r = Rect;
            int l = Math.Min(r.X, Tail.X), t = Math.Min(r.Y, Tail.Y), rr = Math.Max(r.Right, Tail.X), b = Math.Max(r.Bottom, Tail.Y);
            int m = Style.Thickness + 2 + (Style.Shadow ? VectorRender.ShadowMargin(Math.Min(r.Width, r.Height)) : 0);
            return VectorRender.Inflate(new RectI(l, t, rr - l, b - t), m);
        }
    }

    /// <summary>Redimensionner change la bulle ; la pointe reste où elle est.</summary>
    public IEditorObject WithRect(RectI rect) => this with { Rect = rect };

    public IEditorObject Offset(int dx, int dy) =>
        this with { Rect = Rect with { X = Rect.X + dx, Y = Rect.Y + dy }, Tail = new PointI(Tail.X + dx, Tail.Y + dy) };

    public void Render(PixelBuffer target) => VectorRender.Draw(this, target, Style.Opacity);
}
