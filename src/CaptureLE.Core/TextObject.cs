namespace CaptureLE.Core;

public enum TextAlign { Left, Center, Right }

/// <summary>Background 0 = pas de fond. Outline = contour clair autour des lettres (lisible sur n'importe quelle capture).</summary>
public sealed record TextStyle(string Font, int Size, bool Bold, bool Italic, uint Color, uint Background, TextAlign Align, bool Outline, bool Shadow, int Opacity)
{
    public static TextStyle Default => new("Segoe UI", 28, true, false, 0xFFE53935, 0, TextAlign.Left, false, false, 100);
}

/// <summary>Zone de texte. AutoWidth : créée d'un clic, sa largeur suit le texte ; sinon largeur fixe et retour à la ligne.
/// La hauteur suit toujours le texte (calculée par l'app, voir Measurer).</summary>
public sealed record TextObject(RectI Rect, string Text, TextStyle Style, bool AutoWidth) : IRectObject, IMovable
{
    // ponytail: mesurer du texte demande un moteur de polices ; l'app WPF le fournit, comme VectorRender.Rasterizer.
    public static Func<TextObject, TextObject>? Measurer { get; set; }

    /// <summary>Recalcule la taille de la zone d'après son texte (inchangée sans moteur de mesure).</summary>
    public static TextObject Fit(TextObject t) => Measurer?.Invoke(t) ?? t;

    public bool IsBlank => string.IsNullOrWhiteSpace(Text);

    public RectI Bounds
    {
        get
        {
            int m = (Style.Outline ? Math.Max(2, Style.Size / 8) : 0) + (Style.Shadow ? VectorRender.ShadowMargin(Style.Size * 2) : 0);
            return VectorRender.Inflate(Rect, m);
        }
    }

    /// <summary>Redimensionner fixe la largeur ; la hauteur se recalcule d'après le texte.</summary>
    public IEditorObject WithRect(RectI rect) => Fit(this with { Rect = rect, AutoWidth = false });

    public IEditorObject Offset(int dx, int dy) => this with { Rect = Rect with { X = Rect.X + dx, Y = Rect.Y + dy } };

    public void Render(PixelBuffer target) => VectorRender.Draw(this, target, Style.Opacity);
}
