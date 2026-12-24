namespace CaptureLE.Core;

/// <summary>Quelle fenêtre est sous la souris pendant la sélection.</summary>
public static class WindowHit
{
    /// <summary>windowsTopFirst : rectangles des fenêtres, celle du dessus en premier.</summary>
    public static RectI? At(IReadOnlyList<RectI> windowsTopFirst, PointI p)
    {
        foreach (var w in windowsTopFirst)
            if (w.Contains(p)) return w;
        return null;
    }

    const int WS_EX_TRANSPARENT = 0x20, WS_EX_NOACTIVATE = 0x08000000;

    /// <summary>Faux positifs invisibles pour l'utilisateur : calques transparents aux clics (encre Windows) ou
    /// qui ne prennent jamais le premier plan (overlays GPU, claviers virtuels). Ils couvrent souvent tout l'écran.</summary>
    public static bool IsCapturable(int exStyle) => (exStyle & (WS_EX_TRANSPARENT | WS_EX_NOACTIVATE)) == 0;

    /// <summary>Une fenêtre maximisée déborde de quelques pixels hors de l'écran : on ne garde que la partie visible.</summary>
    public static RectI ClipToScreen(RectI window, RectI screen) => window.Intersect(screen);
}
