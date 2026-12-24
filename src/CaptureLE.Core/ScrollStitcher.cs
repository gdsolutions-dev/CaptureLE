namespace CaptureLE.Core;

/// <summary>Assemble les images successives d'une zone qu'on fait défiler vers le bas (capture défilante).
/// Les bandes fixes en haut et en bas (barre d'outils, en-tête collant, barre d'état) ne sont gardées qu'une fois.
/// Pour un défilement horizontal : tourner les images d'un quart de tour à droite, puis le résultat à gauche.</summary>
public sealed class ScrollStitcher
{
    readonly PixelBuffer _first;
    readonly int _w, _h;
    readonly List<(PixelBuffer Frame, int Shift)> _steps = [];
    int[] _prev;
    int _header = -1, _footer;
    PixelBuffer _last;

    public ScrollStitcher(PixelBuffer first)
    {
        _first = _last = first;
        (_w, _h) = (first.Width, first.Height);
        _prev = RowHashes(first);
    }

    /// <summary>Hauteur gagnée au dernier ajout (pixels).</summary>
    public int LastShift { get; private set; }

    /// <summary>Hauteur de l'image assemblée.</summary>
    public int Height => _h + _steps.Sum(s => s.Shift);

    /// <summary>Ajoute l'image suivante. Faux si rien n'a défilé (fin de page) ou si le décalage est introuvable.</summary>
    public bool Add(PixelBuffer frame)
    {
        if (frame.Width != _w || frame.Height != _h) return false;
        var cur = RowHashes(frame);
        if (_header < 0)
        {
            // Bandes fixes : lignes identiques au même endroit. Plafonnées pour ne pas prendre une page unie pour un en-tête.
            int top = 0, bottom = 0;
            while (top < _h && cur[top] == _prev[top]) top++;
            if (top == _h) return false; // rien n'a bougé
            while (cur[_h - 1 - bottom] == _prev[_h - 1 - bottom]) bottom++;
            _header = Math.Min(top, _h / 3);
            _footer = Math.Min(bottom, _h / 3);
        }
        int shift = FindShift(_prev, cur);
        if (shift <= 0) return false;
        _steps.Add((frame, shift));
        _prev = cur;
        _last = frame;
        LastShift = shift;
        return true;
    }

    /// <summary>En-tête de la première image, puis le contenu défilé, puis le pied de la dernière.</summary>
    public PixelBuffer Result()
    {
        int header = Math.Max(_header, 0);
        var result = new PixelBuffer(_w, Height);
        int row = _w * 4, y = 0;
        void Copy(PixelBuffer src, int from, int count)
        {
            Array.Copy(src.Pixels, from * row, result.Pixels, y * row, count * row);
            y += count;
        }
        Copy(_first, 0, _h - _footer);
        foreach (var (frame, shift) in _steps) Copy(frame, _h - _footer - shift, shift);
        Copy(_last, _h - _footer, _footer);
        return result;
    }

    /// <summary>Décalage s tel que la ligne y de l'image courante = la ligne y + s de la précédente, dans la partie qui défile.
    /// Les lignes unies (fond) ne comptent pas : elles collent à n'importe quel décalage.</summary>
    int FindShift(int[] prev, int[] cur)
    {
        int top = _header, bottom = _h - _footer, span = bottom - top;
        var skip = Array.ConvertAll(prev, UniformRows.Contains);
        int best = 0, bestMatches = 0;
        // ponytail: contenu périodique (lignes de tableau identiques) → le plus petit décalage gagne ; s'aider du pas attendu si ça gêne.
        for (int s = 1; s < span - 8; s++)
        {
            int matches = 0, compared = 0;
            for (int y = top; y + s < bottom; y++)
            {
                if (skip[y + s]) continue;
                compared++;
                if (cur[y] == prev[y + s]) matches++;
            }
            // Au moins 8 lignes de contenu en commun, et presque toutes identiques.
            if (compared >= 8 && matches > bestMatches && matches >= compared * 0.95) (best, bestMatches) = (s, matches);
        }
        return best;
    }

    // ponytail: comparaison exacte des lignes ; une page qui s'anime pendant la capture (vidéo, carrousel) arrête l'assemblage.
    readonly HashSet<int> UniformRows = [];

    /// <summary>Empreinte de chaque ligne, sans les bords (barres de défilement dont le curseur bouge d'une image à l'autre).</summary>
    int[] RowHashes(PixelBuffer p)
    {
        int x0 = _w / 10, x1 = _w - _w / 10;
        var hashes = new int[p.Height];
        for (int y = 0; y < p.Height; y++)
        {
            var line = p.Pixels.AsSpan((y * p.Width + x0) * 4, (x1 - x0) * 4);
            var h = new HashCode();
            h.AddBytes(line);
            hashes[y] = h.ToHashCode();
            if (IsUniform(line)) UniformRows.Add(hashes[y]);
        }
        return hashes;
    }

    static bool IsUniform(ReadOnlySpan<byte> line)
    {
        var px = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(line);
        foreach (var v in px) if (v != px[0]) return false;
        return true;
    }
}
