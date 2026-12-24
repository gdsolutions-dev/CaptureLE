using System.Text.Json;

namespace CaptureLE.Core;

/// <summary>Rectangle en fractions de l'image (0–1).</summary>
public readonly record struct RectD(double X, double Y, double W, double H);

/// <summary>Un plan de la vidéo : une capture montrée <see cref="Seconds"/>, avec une légende et, au choix, un zoom progressif sur <see cref="Focus"/>.</summary>
public sealed class Scene
{
    /// <summary>Position de la capture dans la liste fournie au rendu (0 = première).</summary>
    public int Image { get; set; }
    public double Seconds { get; set; } = 3;
    public string Caption { get; set; } = "";
    public RectD? Focus { get; set; }
}

public sealed class Storyboard
{
    public const double AspectRatio = 16.0 / 9;
    public const double FadeSeconds = 0.4;

    public List<Scene> Scenes { get; set; } = [];
    public int Fps { get; set; } = 30;
    /// <summary>Hauteur de la vidéo ; la largeur suit (16:9, paire pour H.264).</summary>
    public int Height { get; set; } = 1080;
    public int Width => (int)Math.Round(Height * AspectRatio / 2) * 2;
}

/// <summary>Qu'afficher à l'image n° N : le plan, l'instant dans le plan (0–1) et, au début d'un plan, le fondu depuis la fin du précédent.</summary>
public readonly record struct FrameSpec(int Scene, double T, int FadeFrom, double FadeAlpha);

public static class Timeline
{
    static int SceneFrames(Storyboard sb, Scene s) => Math.Max(1, (int)Math.Round(s.Seconds * sb.Fps));

    public static int FrameCount(Storyboard sb) => sb.Scenes.Sum(s => SceneFrames(sb, s));

    public static IEnumerable<FrameSpec> Frames(Storyboard sb)
    {
        for (int i = 0; i < sb.Scenes.Count; i++)
        {
            int n = SceneFrames(sb, sb.Scenes[i]);
            for (int f = 0; f < n; f++)
            {
                double t = n == 1 ? 1 : f / (double)(n - 1);
                double fade = i > 0 ? 1 - f / (double)sb.Fps / Storyboard.FadeSeconds : 0;
                yield return fade > 0 ? new FrameSpec(i, t, i - 1, fade) : new FrameSpec(i, t, -1, 0);
            }
        }
    }
}

public static class Camera
{
    public static double Ease(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    /// <summary>Zone de l'image (en pixels) à montrer à l'instant <paramref name="t"/> (0–1) du plan : l'image entière, puis un zoom doux sur
    /// <paramref name="focus"/>. Le rectangle a toujours le rapport du cadre vidéo et reste dans l'image (centré si l'image est plus petite).</summary>
    public static RectD ViewAt(RectD? focus, double t, int imgW, int imgH, double canvasAspect = Storyboard.AspectRatio)
    {
        var f = focus ?? new RectD(0, 0, 1, 1);
        double k = focus is null ? 0 : Ease((t - 0.1) / 0.5); // 10 % de pause sur l'image entière, puis zoom
        double x = Lerp(0, f.X * imgW, k), y = Lerp(0, f.Y * imgH, k), w = Lerp(imgW, f.W * imgW, k), h = Lerp(imgH, f.H * imgH, k);
        double cx = x + w / 2, cy = y + h / 2;
        if (w / h < canvasAspect) w = h * canvasAspect; else h = w / canvasAspect;
        return new(Place(cx - w / 2, w, imgW), Place(cy - h / 2, h, imgH), w, h);
    }

    static double Lerp(double a, double b, double k) => a + (b - a) * k;
    static double Place(double pos, double size, double limit) => size <= limit ? Math.Clamp(pos, 0, limit - size) : (limit - size) / 2;
}

/// <summary>Lit le plan de la vidéo rendu par l'IA : <c>{"scenes":[{"image":1,"seconds":3,"caption":"…","focus":[x,y,w,h]}]}</c>,
/// image numérotée à partir de 1, focus en fractions de l'image. Tolère le texte autour et les valeurs hors limites.</summary>
public static class StoryboardJson
{
    public const double MinFocus = 0.15;

    /// <exception cref="FormatException">Aucun plan exploitable dans la réponse.</exception>
    public static List<Scene> Parse(string text, int imageCount)
    {
        int a = text.IndexOf('{'), b = text.LastIndexOf('}');
        if (a < 0 || b < a) throw new FormatException("La réponse de l'IA ne contient pas de plan.");
        var scenes = new List<Scene>();
        try
        {
            using var doc = JsonDocument.Parse(text[a..(b + 1)]);
            if (!doc.RootElement.TryGetProperty("scenes", out var list) || list.ValueKind != JsonValueKind.Array)
                throw new FormatException("La réponse de l'IA ne contient pas de plan.");
            foreach (var e in list.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("image", out var im) || !im.TryGetInt32(out int image) || image < 1 || image > imageCount) continue;
                double seconds = e.TryGetProperty("seconds", out var s) && s.TryGetDouble(out var sv) ? Math.Clamp(sv, 1, 15) : 3;
                string caption = e.TryGetProperty("caption", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString()!.Trim() : "";
                scenes.Add(new Scene { Image = image - 1, Seconds = seconds, Caption = caption.Length > 200 ? caption[..200] : caption, Focus = ReadFocus(e) });
            }
        }
        catch (JsonException ex) { throw new FormatException("Réponse de l'IA illisible : " + ex.Message, ex); }
        return scenes.Count > 0 ? scenes : throw new FormatException("La réponse de l'IA ne contient aucun plan utilisable.");
    }

    static RectD? ReadFocus(JsonElement scene)
    {
        if (!scene.TryGetProperty("focus", out var f) || f.ValueKind != JsonValueKind.Array || f.GetArrayLength() != 4) return null;
        var v = new double[4];
        int i = 0;
        foreach (var n in f.EnumerateArray())
            if (n.ValueKind != JsonValueKind.Number || !n.TryGetDouble(out v[i++])) return null;
        double w = Math.Clamp(v[2], MinFocus, 1), h = Math.Clamp(v[3], MinFocus, 1);
        double x = Math.Clamp(v[0], 0, 1 - w), y = Math.Clamp(v[1], 0, 1 - h);
        return w >= 0.95 && h >= 0.95 ? null : new RectD(x, y, w, h); // quasi toute l'image : pas de zoom
    }
}
