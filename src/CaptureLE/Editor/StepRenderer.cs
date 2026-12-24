using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using CaptureLE.Core;

namespace CaptureLE.Editor;

/// <summary>Dessine une pastille (forme, pointe, texte, ombre) avec WPF puis la renvoie en tampon BGRA.</summary>
static class StepRenderer
{
    public static PixelBuffer Rasterize(StepObject s)
    {
        var b = s.Bounds;
        var style = s.Style;
        double size = style.Size, r = size / 2;
        var c = new Point(s.Center.X - b.X, s.Center.Y - b.Y);

        Geometry body = style.Shape == StepShape.Circle
            ? new EllipseGeometry(c, r, r)
            : new RectangleGeometry(new Rect(c.X - r, c.Y - r, size, size), r * 0.3, r * 0.3);
        if (style.Pointed)
        {
            double a = s.Angle * Math.PI / 180, reach = size * StepObject.TipReach;
            var dir = new Vector(Math.Cos(a), Math.Sin(a));
            var side = new Vector(-dir.Y, dir.X) * r * 0.72;
            var tip = new PathFigure { StartPoint = c + side, IsClosed = true };
            tip.Segments.Add(new LineSegment(c + dir * reach, true));
            tip.Segments.Add(new LineSegment(c - side, true));
            body = Geometry.Combine(body, new PathGeometry([tip]), GeometryCombineMode.Union, null);
        }

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawGeometry(new SolidColorBrush(ToColor(style.Fill)), null, body);
            var label = s.Label;
            var text = new FormattedText(label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                size * (label.Length > 1 ? 0.42 : 0.56), new SolidColorBrush(ToColor(style.TextColor)), 1.0);
            dc.DrawText(text, new Point(c.X - text.Width / 2, c.Y - text.Height / 2));
        }

        return VectorRenderer.ToBuffer(visual, b, style.Shadow, (int)size);
    }

    /// <summary>Aperçu pour les styles rapides du panneau.</summary>
    public static ImageSource Preview(StepStyle style, int index = 1)
    {
        var s = new StepObject(new PointI(0, 0), index, style with { Size = 26, Opacity = 100 });
        s = s with { Center = new PointI(-s.Bounds.X, -s.Bounds.Y) };
        return ImageConvert.ToBitmapSource(Rasterize(s));
    }

    public static Color ToColor(uint bgra) => Color.FromArgb((byte)(bgra >> 24), (byte)(bgra >> 16), (byte)(bgra >> 8), (byte)bgra);
}
