using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CaptureLE.Editor;

/// <summary>Curseur façon Snagit : fine croix de visée et, en bas à droite, l'icône de l'outil.
/// Seuls les outils qui tracent (croix ou stylo) en ont un ; Sélection, Texte, Déplacement gardent le curseur système.</summary>
static class ToolCursor
{
    static readonly Dictionary<(string, double), Cursor> Cache = [];

    public static Cursor For(ITool tool, double scale)
    {
        if (tool.Cursor != Cursors.Cross && tool.Cursor != Cursors.Pen) return tool.Cursor;
        var key = (tool.IconKey, scale);
        if (!Cache.TryGetValue(key, out var cursor))
            Cache[key] = cursor = Build((Geometry)Application.Current.FindResource(tool.IconKey), scale);
        return cursor;
    }

    static Cursor Build(Geometry icon, double scale)
    {
        const double hot = 9, arm = 8, gap = 2, iconSize = 14;
        int size = (int)Math.Round(32 * scale);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(scale, scale));
            var halo = Pen(Brushes.White, 3);
            var ink = Pen(Brushes.Black, 1);
            foreach (var pen in new[] { halo, ink })
            {
                dc.DrawLine(pen, new Point(hot - arm, hot + .5), new Point(hot - gap, hot + .5));
                dc.DrawLine(pen, new Point(hot + gap + 1, hot + .5), new Point(hot + arm + 1, hot + .5));
                dc.DrawLine(pen, new Point(hot + .5, hot - arm), new Point(hot + .5, hot - gap));
                dc.DrawLine(pen, new Point(hot + .5, hot + gap + 1), new Point(hot + .5, hot + arm + 1));
            }
            // Icônes dessinées sur une grille 24×24 : épaisseurs exprimées dans cette grille.
            double k = iconSize / 24;
            dc.PushTransform(new TranslateTransform(hot + 4, hot + 4));
            dc.PushTransform(new ScaleTransform(k, k));
            dc.DrawGeometry(null, Pen(Brushes.White, 3 / k), icon);
            dc.DrawGeometry(null, Pen(Brushes.Black, 1.1 / k), icon);
        }
        var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        var straight = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[size * size * 4];
        straight.CopyPixels(pixels, size * 4, 0);
        int h = (int)Math.Round(hot * scale);
        return new Cursor(new MemoryStream(Cur(pixels, size, h, h)), false);
    }

    static Pen Pen(Brush brush, double width) =>
        new(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

    /// <summary>Fichier .cur d'une seule image 32 bits (BGRA, alpha non prémultiplié).</summary>
    static byte[] Cur(byte[] bgra, int size, int hotX, int hotY)
    {
        int maskStride = (size + 31) / 32 * 4;
        int dib = 40 + bgra.Length + maskStride * size;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((short)0); w.Write((short)2); w.Write((short)1);                       // en-tête : type curseur, 1 image
        w.Write((byte)(size >= 256 ? 0 : size)); w.Write((byte)(size >= 256 ? 0 : size));
        w.Write((byte)0); w.Write((byte)0);
        w.Write((short)hotX); w.Write((short)hotY); w.Write(dib); w.Write(22);
        w.Write(40); w.Write(size); w.Write(size * 2); w.Write((short)1); w.Write((short)32); // BITMAPINFOHEADER
        w.Write(0); w.Write(bgra.Length + maskStride * size); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        for (int y = size - 1; y >= 0; y--) w.Write(bgra, y * size * 4, size * 4);          // lignes de bas en haut
        w.Write(new byte[maskStride * size]);                                                // masque ET : tout opaque, l'alpha décide
        return ms.ToArray();
    }
}
