using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CaptureLE.Core;

namespace CaptureLE;

static class ImageConvert
{
    public static BitmapSource ToBitmapSource(PixelBuffer p)
    {
        var bs = BitmapSource.Create(p.Width, p.Height, 96, 96, PixelFormats.Bgra32, null, p.Pixels, p.Width * 4);
        bs.Freeze();
        return bs;
    }

    /// <summary>Charge un fichier image en BGRA (fichier libéré aussitôt : il peut être supprimé ensuite).</summary>
    public static PixelBuffer Load(string path)
    {
        var frame = BitmapFrame.Create(new Uri(path), BitmapCreateOptions.IgnoreImageCache, BitmapCacheOption.OnLoad);
        var bgra = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        var p = new PixelBuffer(bgra.PixelWidth, bgra.PixelHeight);
        bgra.CopyPixels(p.Pixels, p.Width * 4, 0);
        return p;
    }

    public static PixelBuffer FromBitmapSource(BitmapSource source)
    {
        var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var p = new PixelBuffer(bgra.PixelWidth, bgra.PixelHeight);
        bgra.CopyPixels(p.Pixels, p.Width * 4, 0);
        return p;
    }

    /// <summary>Vignette décodée directement en petit : pas d'image pleine taille en mémoire pour le bandeau.</summary>
    public static BitmapSource LoadThumbnail(string path, int height)
    {
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.UriSource = new Uri(path);
        bi.DecodePixelHeight = height;
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
        bi.EndInit();
        bi.Freeze();
        return bi;
    }

    public static BitmapSource Thumbnail(BitmapSource full, int height)
    {
        if (full.PixelHeight <= height) return full;
        double s = (double)height / full.PixelHeight;
        var t = new TransformedBitmap(full, new ScaleTransform(s, s));
        t.Freeze();
        return t;
    }

    public static PixelBuffer Crop(PixelBuffer p, RectI r)
    {
        r = r.Intersect(p.Bounds);
        var dst = new PixelBuffer(r.Width, r.Height);
        for (int y = 0; y < r.Height; y++)
            Buffer.BlockCopy(p.Pixels, ((r.Y + y) * p.Width + r.X) * 4, dst.Pixels, y * r.Width * 4, r.Width * 4);
        return dst;
    }

    public static void SavePng(PixelBuffer p, Stream s)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(ToBitmapSource(p)));
        enc.Save(s);
    }

    /// <summary>JPEG n'a pas d'alpha : le transparent est aplati sur du blanc.</summary>
    public static void SaveJpg(PixelBuffer p, Stream s, int quality = 90)
    {
        var flat = p.Clone();
        var px = flat.Pixels;
        for (int i = 0; i < px.Length; i += 4)
        {
            int a = px[i + 3];
            for (int c = 0; c < 3; c++) px[i + c] = (byte)((px[i + c] * a + 255 * (255 - a)) / 255);
            px[i + 3] = 255;
        }
        var enc = new JpegBitmapEncoder { QualityLevel = quality };
        enc.Frames.Add(BitmapFrame.Create(ToBitmapSource(flat)));
        enc.Save(s);
    }
}
