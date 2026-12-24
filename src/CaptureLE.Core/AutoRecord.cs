namespace CaptureLE.Core;

/// <summary>Enregistrement automatique de chaque capture : dossier + modèle de nom.</summary>
public static class AutoRecord
{
    public const string DefaultPattern = "Capture_{yyyy-MM-dd_HH-mm-ss}";

    /// <summary>Chemin du .png à écrire. Modèle : <c>{n}</c> = plus petit numéro libre (1 si on écrase),
    /// <c>{format}</c> = date/heure au format .NET (ex. <c>{yyyy-MM-dd}</c>). Le reste est copié tel quel.
    /// Nom déjà pris et pas d'écrasement : « (2) », « (3) »… ajouté.</summary>
    public static string Resolve(string folder, string pattern, bool overwrite, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(pattern)) pattern = DefaultPattern;
        string Name(int n)
        {
            var s = System.Text.RegularExpressions.Regex.Replace(pattern, @"\{([^{}]+)\}", m =>
            {
                if (m.Groups[1].Value == "n") return n.ToString();
                try { return now.ToString(m.Groups[1].Value); } catch (FormatException) { return m.Value; }
            });
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Trim().TrimEnd('.');
        }
        string Full(string name) => Path.Combine(folder, name + ".png");

        bool counter = pattern.Contains("{n}");
        if (overwrite) return Full(Name(1));
        for (int i = 1; ; i++)
        {
            var path = counter ? Full(Name(i)) : Full(Name(1) + (i == 1 ? "" : $" ({i})"));
            if (!File.Exists(path)) return path;
        }
    }
}
