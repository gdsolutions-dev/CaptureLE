namespace CaptureLE.Core;

/// <summary>Copie de sécurité des dernières captures dans un dossier temporaire.</summary>
public static class AutoSave
{
    const string Prefix = "Capture_";

    /// <summary>Dossier de stockage choisi dans les Préférences ; vide = %TEMP%\CaptureLE.</summary>
    public static string? Custom { get; set; }

    public static string DefaultDirectory => string.IsNullOrWhiteSpace(Custom) ? Path.Combine(Path.GetTempPath(), "CaptureLE") : Custom;

    /// <summary>Nom horodaté à la milliseconde : l'ordre alphabétique est l'ordre chronologique.</summary>
    public static string FileName(DateTime when) => $"{Prefix}{when:yyyy-MM-dd_HH-mm-ss-fff}.png";

    /// <summary>Captures du dossier, la plus récente en premier.</summary>
    public static IReadOnlyList<string> List(string directory) =>
        Directory.Exists(directory)
            ? Directory.GetFiles(directory, Prefix + "*.png").OrderByDescending(Path.GetFileName, StringComparer.Ordinal).ToList()
            : [];

    /// <summary>Ne garde que les <paramref name="keep"/> captures les plus récentes ; les autres fichiers du dossier ne sont pas touchés.</summary>
    public static void Prune(string directory, int keep)
    {
        foreach (var old in List(directory).Skip(Math.Max(0, keep)))
            try { File.Delete(old); } catch (IOException) { } // ouvert ailleurs : on réessaiera à la prochaine capture
    }
}
