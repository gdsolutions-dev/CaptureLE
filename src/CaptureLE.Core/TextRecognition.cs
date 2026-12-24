using System.Text.RegularExpressions;

namespace CaptureLE.Core;

/// <summary>Mot reconnu par l'OCR et sa position dans l'image.</summary>
public sealed record OcrWord(string Text, RectI Rect);

/// <summary>Ligne reconnue : ses mots dans l'ordre, séparés par une espace.</summary>
public sealed record OcrLine(IReadOnlyList<OcrWord> Words)
{
    public string Text => string.Join(" ", Words.Select(w => w.Text));

    public RectI Rect => Union(Words.Select(w => w.Rect));

    internal static RectI Union(IEnumerable<RectI> rects)
    {
        var list = rects.ToList();
        if (list.Count == 0) return default;
        int l = list.Min(r => r.X), t = list.Min(r => r.Y), r = list.Max(r => r.Right), b = list.Max(r => r.Bottom);
        return new RectI(l, t, r - l, b - t);
    }
}

[Flags]
public enum SensitiveKinds
{
    None = 0, Email = 1, Phone = 2, Url = 4, Iban = 8, CardNumber = 16, IpAddress = 32,
    All = Email | Phone | Url | Iban | CardNumber | IpAddress,
}

/// <summary>Masquage intelligent : repère les données sensibles dans le texte reconnu et renvoie les zones à flouter.</summary>
public static class SensitiveData
{
    // Délai maximal par recherche : un texte OCR inattendu ne doit jamais bloquer l'interface.
    static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(200);

    static readonly (SensitiveKinds Kind, Regex Pattern)[] Patterns =
    [
        (SensitiveKinds.Email, new(@"[\w.+-]+@[\w-]+(\.[\w-]+)+", RegexOptions.IgnoreCase, Timeout)),
        (SensitiveKinds.Url, new(@"\b(https?://\S+|www\.\S+)", RegexOptions.IgnoreCase, Timeout)),
        (SensitiveKinds.Iban, new(@"\b[A-Z]{2}\d{2}(?: ?[A-Z0-9]{4}){3,7}(?: ?[A-Z0-9]{1,4})?\b", RegexOptions.None, Timeout)),
        (SensitiveKinds.CardNumber, new(@"\b(?:\d{4}[ -]?){3}\d{4}\b", RegexOptions.None, Timeout)),
        (SensitiveKinds.IpAddress, new(@"\b(?:\d{1,3}\.){3}\d{1,3}\b", RegexOptions.None, Timeout)),
        // Téléphones : 8 à 15 chiffres, séparés ou non par espace, point ou tiret (06 12 34 56 78, 06.12.34.56.78,
        // +33 6 12 34 56 78). Chaque groupe consomme exactement un chiffre : pas de retour arrière explosif.
        (SensitiveKinds.Phone, new(@"(?<![\w.+])(?:\+\d{1,3}[ .]?)?(?:\d[ .-]?){7,14}\d(?![\w.])", RegexOptions.None, Timeout)),
    ];

    public static List<RectI> Find(IReadOnlyList<OcrLine> lines, SensitiveKinds kinds)
    {
        var result = new List<RectI>();
        foreach (var line in lines)
        {
            // position de chaque mot dans le texte de la ligne
            var starts = new List<int>();
            int pos = 0;
            foreach (var w in line.Words) { starts.Add(pos); pos += w.Text.Length + 1; }
            var text = line.Text;
            var taken = new bool[text.Length]; // un même passage n'est masqué qu'une fois
            foreach (var (kind, pattern) in Patterns)
            {
                if (!kinds.HasFlag(kind)) continue;
                List<Match> matches;
                try { matches = pattern.Matches(text).ToList(); }
                catch (RegexMatchTimeoutException) { continue; } // ligne illisible pour ce motif : on passe
                foreach (var m in matches)
                {
                    if (kind == SensitiveKinds.Phone && m.Value.Count(char.IsDigit) < 8) continue; // pas un téléphone
                    if (Enumerable.Range(m.Index, m.Length).Any(i => taken[i])) continue;
                    for (int i = m.Index; i < m.Index + m.Length; i++) taken[i] = true;
                    var words = line.Words.Where((w, i) => starts[i] < m.Index + m.Length && starts[i] + w.Text.Length > m.Index);
                    result.Add(OcrLine.Union(words.Select(w => w.Rect)));
                }
            }
        }
        return result;
    }
}

/// <summary>Simplifier : chaque ligne de texte devient une barre (style maquette).</summary>
public static class Simplify
{
    public static List<RectI> Bars(IReadOnlyList<OcrLine> lines) =>
        lines.Select(l => l.Rect).Where(r => !r.IsEmpty).Select(r =>
        {
            int h = Math.Max(2, (int)Math.Round(r.Height * 0.6));
            return new RectI(r.X, r.Y + (r.Height - h) / 2, r.Width, h);
        }).ToList();
}
