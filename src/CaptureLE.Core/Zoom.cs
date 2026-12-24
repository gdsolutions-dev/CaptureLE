namespace CaptureLE.Core;

/// <summary>Paliers de zoom de l'Editor (1 = 100 %, un pixel de capture par pixel écran).</summary>
public static class Zoom
{
    static readonly double[] Levels = [0.1, 0.25, 0.33, 0.5, 0.67, 0.75, 1, 1.5, 2, 3, 4, 6, 8];
    public static double Min => Levels[0];
    public static double Max => Levels[^1];

    public static double In(double z) => Levels.FirstOrDefault(l => l > z + 1e-6, Max);
    public static double Out(double z) => Levels.LastOrDefault(l => l < z - 1e-6, Min);
    public static double Clamp(double z) => Math.Clamp(z, Min, Max);

    /// <summary>Zoom pour voir toute l'image dans la zone visible, sans jamais agrandir au-delà de 100 %.</summary>
    public static double Fit(int imageW, int imageH, double viewW, double viewH) =>
        Clamp(Math.Min(1, Math.Min(viewW / imageW, viewH / imageH)));
}
