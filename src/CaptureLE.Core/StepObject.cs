namespace CaptureLE.Core;

public enum StepShape { Circle, Square }
public enum StepSequence { Numeric, Upper, Lower }

/// <summary>Apparence d'une pastille. Size 0 = taille automatique (voir AutoSize).</summary>
public sealed record StepStyle(StepShape Shape, bool Pointed, StepSequence Sequence, uint Fill, uint TextColor, int Size, int Opacity, bool Shadow)
{
    public static StepStyle Default => new(StepShape.Circle, false, StepSequence.Numeric, 0xFFE53935, 0xFFFFFFFF, 0, 100, false);

    /// <summary>Taille par défaut proportionnelle à la capture : lisible sans masquer le contenu.</summary>
    public static int AutoSize(int width, int height) => Math.Clamp((int)Math.Round(Math.Min(width, height) / 18.0), 24, 120);
}

/// <summary>Objet dont le numéro dépend de sa place parmi ses semblables ; le document renumérote après chaque changement.</summary>
public interface ISequenced : IEditorObject
{
    int Index { get; }
    IEditorObject WithIndex(int index);
}

/// <summary>Pastille numérotée. Angle en degrés (0 = pointe vers la droite), utilisé seulement si Style.Pointed.</summary>
public sealed record StepObject(PointI Center, int Index, StepStyle Style, double Angle = 0) : ISequenced, IMovable
{

    public string Label => Style.Sequence switch
    {
        StepSequence.Upper => Letters(Index, 'A'),
        StepSequence.Lower => Letters(Index, 'a'),
        _ => Index.ToString(),
    };

    /// <summary>Distance du centre à la pointe, en fraction de la taille.</summary>
    public const double TipReach = 0.95;

    public RectI Bounds
    {
        get
        {
            double half = Style.Size / 2.0;
            double l = Center.X - half, t = Center.Y - half, r = Center.X + half, b = Center.Y + half;
            if (Style.Pointed)
            {
                double rad = Angle * Math.PI / 180, reach = Style.Size * TipReach;
                double tx = Center.X + Math.Cos(rad) * reach, ty = Center.Y + Math.Sin(rad) * reach;
                l = Math.Min(l, tx - 1); r = Math.Max(r, tx + 1); t = Math.Min(t, ty - 1); b = Math.Max(b, ty + 1);
            }
            if (Style.Shadow)
            {
                double m = Math.Max(2, Style.Size / 8.0);
                l -= m; t -= m; r += m; b += m;
            }
            int x = (int)Math.Floor(l), y = (int)Math.Floor(t);
            return new RectI(x, y, (int)Math.Ceiling(r) - x, (int)Math.Ceiling(b) - y);
        }
    }

    public IEditorObject WithIndex(int index) => this with { Index = index };

    public IEditorObject Offset(int dx, int dy) => this with { Center = new PointI(Center.X + dx, Center.Y + dy) };

    public void Render(PixelBuffer target) => VectorRender.Draw(this, target, Style.Opacity);

    static string Letters(int n, char first)
    {
        var s = "";
        for (; n > 0; n = (n - 1) / 26) s = (char)(first + (n - 1) % 26) + s;
        return s;
    }
}
