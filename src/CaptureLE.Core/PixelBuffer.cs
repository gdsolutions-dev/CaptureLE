namespace CaptureLE.Core;

/// <summary>Image BGRA 32 bits en mémoire, stride = Width * 4.</summary>
public sealed class PixelBuffer
{
    public int Width { get; }
    public int Height { get; }
    public byte[] Pixels { get; }

    public PixelBuffer(int width, int height, byte[]? pixels = null)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (pixels != null && pixels.Length != width * height * 4) throw new ArgumentException("Taille de tampon invalide.", nameof(pixels));
        Width = width;
        Height = height;
        Pixels = pixels ?? new byte[width * height * 4];
    }

    public RectI Bounds => new(0, 0, Width, Height);

    public PixelBuffer Clone() => new(Width, Height, (byte[])Pixels.Clone());

    /// <summary>Pixel au format 0xAARRGGBB.</summary>
    public uint GetBgra(int x, int y) => BitConverter.ToUInt32(Pixels, (y * Width + x) * 4);

    public void SetBgra(int x, int y, uint bgra) => BitConverter.TryWriteBytes(Pixels.AsSpan((y * Width + x) * 4, 4), bgra);

    /// <summary>Pose src (alpha non prémultiplié) par-dessus, coin en (x, y), avec une opacité globale 0–100. Hors image : ignoré.</summary>
    public void BlendOver(PixelBuffer src, int x, int y, int opacityPercent)
    {
        var area = new RectI(x, y, src.Width, src.Height).Intersect(Bounds);
        double opacity = Math.Clamp(opacityPercent, 0, 100) / 100.0;
        for (int py = area.Y; py < area.Bottom; py++)
            for (int px = area.X; px < area.Right; px++)
            {
                int s = ((py - y) * src.Width + (px - x)) * 4, d = (py * Width + px) * 4;
                int sa = (int)Math.Round(src.Pixels[s + 3] * opacity);
                if (sa == 0) continue;
                int da = Pixels[d + 3];
                int oa = sa + da * (255 - sa) / 255;
                for (int c = 0; c < 3; c++)
                    Pixels[d + c] = (byte)((src.Pixels[s + c] * sa * 255 + Pixels[d + c] * da * (255 - sa) + oa * 127) / (oa * 255));
                Pixels[d + 3] = (byte)oa;
            }
    }
}
