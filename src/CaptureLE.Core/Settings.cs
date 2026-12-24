using System.Text.Json;

namespace CaptureLE.Core;

/// <summary>Valeurs = MOD_* de RegisterHotKey.</summary>
[Flags]
public enum HotkeyModifiers { None = 0, Alt = 1, Ctrl = 2, Shift = 4, Win = 8 }

public readonly record struct Hotkey(HotkeyModifiers Modifiers, int VirtualKey)
{
    public static Hotkey Default => new(HotkeyModifiers.None, 0x2C);
    public static Hotkey Fallback => new(HotkeyModifiers.Ctrl | HotkeyModifiers.Shift, 0x43);

    /// <summary>Sans modificateur, seules Impr. écran, Pause et F1–F24 sont acceptées : Entrée ou une lettre
    /// seule deviendraient inutilisables dans tout Windows.</summary>
    public bool IsAllowed => Modifiers != HotkeyModifiers.None || VirtualKey is 0x2C or 0x13 or >= 0x70 and <= 0x87;

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.Ctrl)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Maj");
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
        parts.Add(KeyName(VirtualKey));
        return string.Join("+", parts);
    }

    static string KeyName(int vk) => vk switch
    {
        0x2C => "Impr. écran",
        0x13 => "Pause",
        0x14 => "Verr. Maj",
        0x91 => "Arrêt défil",
        0x2D => "Inser",
        0x2E => "Suppr",
        0x24 => "Origine",
        0x23 => "Fin",
        0x21 => "Page préc.",
        0x22 => "Page suiv.",
        0x20 => "Espace",
        0x09 => "Tab",
        >= 0x60 and <= 0x69 => "Pavé " + (vk - 0x60),
        >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A => ((char)vk).ToString(),
        >= 0x70 and <= 0x87 => "F" + (vk - 0x6F),
        _ => $"VK 0x{vk:X2}",
    };
}

/// <summary>Ce que fait une capture : glisser une zone, cliquer une fenêtre, ou tout l'écran sous le pointeur.</summary>
public enum CaptureArea { Region, Window, FullScreen }

/// <summary>Retardateur. Délai : décompte avant de figer l'écran. Intervalle : la zone choisie est reprise
/// toutes les N secondes jusqu'à l'arrêt. Planifier : la zone est choisie tout de suite, prise à l'heure dite.</summary>
public enum TimerMode { Delay, Interval, Schedule }

public enum DestinationKind { Folder, Program, Email, Printer }

/// <summary>Où partir après la capture. <paramref name="Path"/> : le dossier (Folder) ou l'exécutable (Program).</summary>
public sealed record Destination(string Name, DestinationKind Kind, string Path = "")
{
    public static List<Destination> Defaults =>
    [
        new("Fichier", DestinationKind.Folder,
            System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "CaptureLE")),
        new("Paint", DestinationKind.Program, "mspaint.exe"),
        new("E-mail", DestinationKind.Email),
        new("Imprimante", DestinationKind.Printer),
    ];
}

public enum AppTheme { Light, Dark }

public sealed class AppSettings
{
    public List<Destination> Destinations { get; set; } = Destination.Defaults;
    /// <summary>Destination appliquée à chaque capture ; null = aucune.</summary>
    public Destination? ShareTo { get; set; }
    public CaptureArea CaptureMode { get; set; } = CaptureArea.Window; // comme Snagit : fenêtre au survol par défaut
    public bool CaptureCursor { get; set; }
    /// <summary>Retardateur actif, selon <see cref="TimerMode"/>.</summary>
    public bool Timer { get; set; }
    public TimerMode TimerMode { get; set; }
    public int DelaySeconds { get; set; } = 5;
    public int IntervalSeconds { get; set; } = 10;
    public TimeOnly ScheduleTime { get; set; } = new(12, 0);
    public bool OpenEditor { get; set; } = true;
    /// <summary>Copier aussi l'image dans le presse-papiers, avec ou sans l'Editor.</summary>
    public bool CopyWithEditor { get; set; }
    /// <summary>Sans l'Editor : garder aussi la capture dans le dossier temporaire (sinon elle ne va qu'au presse-papiers).</summary>
    public bool AddToTempWithoutEditor { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public BlurMode BlurMode { get; set; } = BlurMode.Pixelate;
    public int BlurIntensity { get; set; } = 60;
    public int FillTolerance { get; set; } = 15;
    public uint FillColor { get; set; }
    public Hotkey Hotkey { get; set; } = Hotkey.Default;
    /// <summary>Raccourcis secondaires (Préférences) ; null = aucun.</summary>
    public Hotkey? ToggleHotkey { get; set; } = new(HotkeyModifiers.Ctrl | HotkeyModifiers.Shift, 0x58); // Ctrl+Maj+X
    public Hotkey? RedoHotkey { get; set; } = new(HotkeyModifiers.Ctrl | HotkeyModifiers.Shift, 0x52); // Ctrl+Maj+R
    /// <summary>Second raccourci « Capturer », en plus de <see cref="Hotkey"/>.</summary>
    public Hotkey? CaptureHotkey2 { get; set; }
    public AppTheme Theme { get; set; }
    /// <summary>Loupe pendant la sélection ; « pointeur simplifié » = croix du système sans viseur plein écran.</summary>
    public bool Magnifier { get; set; } = true;
    public bool SimplePointer { get; set; }
    /// <summary>Ouvre dans l'Editor les captures faites avec l'outil Windows (Win+Maj+S).</summary>
    public bool OpenSystemCaptures { get; set; } = true;
    public bool CompactCaptureBar { get; set; }
    public StepStyle Step { get; set; } = StepStyle.Default;
    public ShapeStyle Shape { get; set; } = ShapeStyle.Default;
    public ArrowStyle Arrow { get; set; } = ArrowStyle.Default;
    public uint HighlightColor { get; set; } = 0xFFFFEB3B;
    public TextStyle Text { get; set; } = TextStyle.Default;
    public MagnifyStyle Magnify { get; set; } = MagnifyStyle.Default;
    public SpotlightStyle Spotlight { get; set; } = SpotlightStyle.Default;
    public PenStyle Pen { get; set; } = PenStyle.Default;
    public int EraserSize { get; set; } = 20;
    public CalloutStyle Callout { get; set; } = CalloutStyle.Default;
    public StampStyle Stamp { get; set; } = StampStyle.Default;
    /// <summary>Types de données masquées par le masquage intelligent (SensitiveKinds).</summary>
    public int RedactKinds { get; set; } = (int)SensitiveKinds.All;
    /// <summary>Nombre de captures gardées dans le dossier temporaire ; 0 = aucune copie.</summary>
    public int AutoSaveCount { get; set; } = 30;
    /// <summary>Enregistrement automatique de chaque capture (voir <see cref="AutoRecord"/>).</summary>
    public bool AutoRecord { get; set; }
    public string AutoRecordFolder { get; set; } = Destination.Defaults[0].Path;
    public string AutoRecordPattern { get; set; } = Core.AutoRecord.DefaultPattern;
    public bool AutoRecordOverwrite { get; set; }
    /// <summary>Rappel affiché quand l'enregistrement automatique est actif, sinon null.</summary>
    public string? AutoRecordNote => AutoRecord ? "Enregistrement auto : " + AutoRecordFolder : null;
    /// <summary>Dossier de stockage des captures récentes (bandeau de l'Editor) ; null = %TEMP%\CaptureLE.</summary>
    public string? StorageFolder { get; set; }
    /// <summary>Dossier d'images de « Créer une vidéo » ; null = dossier d'enregistrement automatique (s'il est actif), sinon le dossier de stockage.</summary>
    public string? VideoFolder { get; set; }
    public string EffectiveVideoFolder =>
        !string.IsNullOrWhiteSpace(VideoFolder) ? VideoFolder
        : AutoRecord && !string.IsNullOrWhiteSpace(AutoRecordFolder) ? AutoRecordFolder
        : AutoSave.DefaultDirectory;
    /// <summary>Dossier et format (1 = PNG, 2 = JPEG) du dernier « Enregistrer sous ».</summary>
    public string? LastSaveFolder { get; set; }
    public int LastSaveFormat { get; set; } = 1;

    /// <summary>IA du client (clé API) : fournisseur actif, clé et modèle de chacun. Les clés sont chiffrées pour l'utilisateur Windows (voir <see cref="Secrets"/>).</summary>
    public AiProvider AiProvider { get; set; }
    public Dictionary<AiProvider, string> AiKeys { get; set; } = [];
    public Dictionary<AiProvider, string> AiModels { get; set; } = [];
    /// <summary>Vidéo : chemin de ffmpeg (vide = chercher dans le PATH), hauteur, moteur (0 auto, 1 ffmpeg, 2 Windows) et format (0 MP4, 1 GIF).</summary>
    public string? FfmpegPath { get; set; }
    public int VideoHeight { get; set; } = 1080;
    public int VideoEngine { get; set; }
    public int VideoFormat { get; set; }

    public string AiKey(AiProvider p) => AiKeys.TryGetValue(p, out var v) ? Secrets.Unprotect(v) : "";
    public void SetAiKey(AiProvider p, string key) { if (key.Length == 0) AiKeys.Remove(p); else AiKeys[p] = Secrets.Protect(key); }
    public string AiModel(AiProvider p) => AiModels.TryGetValue(p, out var m) && m.Length > 0 ? m : AiClient.DefaultModel(p);

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CaptureLE", "settings.json");

    /// <summary>Fichier absent ou illisible → réglages par défaut, jamais d'exception.</summary>
    public static AppSettings Load(string path)
    {
        try { return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
