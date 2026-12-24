namespace CaptureLE.Core;

public static class ScreenMath
{
    /// <summary>Rectangle tracé entre deux points (DIP, relatifs au moniteur) → pixels physiques de l'écran virtuel.
    /// Chaque bord est arrondi en pixels physiques (pas de décalage d'un pixel à 125/150 %).
    /// null si plus petit que minSize pixels (simple clic).</summary>
    public static RectI? SelectionToPhysical(double x1, double y1, double x2, double y2, double scale, int monitorLeftPx, int monitorTopPx, int minSize = 3)
    {
        int l = (int)Math.Round(Math.Min(x1, x2) * scale), r = (int)Math.Round(Math.Max(x1, x2) * scale);
        int t = (int)Math.Round(Math.Min(y1, y2) * scale), b = (int)Math.Round(Math.Max(y1, y2) * scale);
        return r - l < minSize || b - t < minSize ? null : new RectI(monitorLeftPx + l, monitorTopPx + t, r - l, b - t);
    }
}
