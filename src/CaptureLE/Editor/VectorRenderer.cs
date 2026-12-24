using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using CaptureLE.Core;

namespace CaptureLE.Editor;

/// <summary>Rendu WPF des objets vectoriels (formes, flèches, pastilles) en tampon BGRA de la taille de leurs Bounds.</summary>
static class VectorRenderer
{
    public static PixelBuffer Rasterize(IEditorObject o) => o switch
    {
        StepObject s => StepRenderer.Rasterize(s),
        ShapeObject s => Shape(s),
        ArrowObject a => Arrow(a),
        TextObject t => Text(t),
        CalloutObject c => Callout(c),
        StampObject s => StampRenderer.Rasterize(s),
        PenObject p => Stroke(p.Points, p.Bounds, p.Style.Color, p.Style.Thickness),
        EraserObject e => Stroke(e.Points, e.Bounds, 0xFF000000, e.Size), // masque : seule l'opacité compte
        _ => throw new NotSupportedException(o.GetType().Name),
    };

    /// <summary>Aperçu fidèle d'un objet pendant qu'on le trace ou le déplace.</summary>
    public static ImageSource Preview(IEditorObject o) => ImageConvert.ToBitmapSource(Rasterize(o));

    static PixelBuffer Shape(ShapeObject s)
    {
        var b = s.Bounds;
        var st = s.Style;
        var r = new Rect(s.Rect.X - b.X, s.Rect.Y - b.Y, s.Rect.Width, s.Rect.Height);
        Geometry g = st.Kind switch
        {
            ShapeKind.Ellipse => new EllipseGeometry(r),
            ShapeKind.RoundedRectangle => new RectangleGeometry(r, Math.Min(r.Width, r.Height) * 0.15, Math.Min(r.Width, r.Height) * 0.15),
            _ => new RectangleGeometry(r),
        };
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
            dc.DrawGeometry(st.Fill >> 24 == 0 ? null : new SolidColorBrush(StepRenderer.ToColor(st.Fill)),
                st.Stroke >> 24 == 0 || st.Thickness <= 0 ? null : new Pen(new SolidColorBrush(StepRenderer.ToColor(st.Stroke)), st.Thickness) { LineJoin = PenLineJoin.Round },
                g);
        return ToBuffer(visual, b, st.Shadow, Math.Min(s.Rect.Width, s.Rect.Height));
    }

    static PixelBuffer Arrow(ArrowObject a)
    {
        var b = a.Bounds;
        var st = a.Style;
        var p0 = new Point(a.Start.X - b.X, a.Start.Y - b.Y);
        var p1 = new Point(a.End.X - b.X, a.End.Y - b.Y);
        var dir = p1 - p0;
        double len = dir.Length;
        var brush = new SolidColorBrush(StepRenderer.ToColor(st.Color));
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            if (len >= 1)
            {
                dir /= len;
                double head = Math.Min(a.HeadLength, len * 0.6);
                bool atEnd = st.Ends != ArrowEnds.None, atStart = st.Ends == ArrowEnds.Both;
                // Le trait s'arrête sous la pointe pour qu'elle reste nette.
                var from = atStart ? p0 + dir * head * 0.8 : p0;
                var to = atEnd ? p1 - dir * head * 0.8 : p1;
                var pen = new Pen(brush, st.Thickness)
                {
                    StartLineCap = st.Dashed ? PenLineCap.Flat : PenLineCap.Round,
                    EndLineCap = st.Dashed ? PenLineCap.Flat : PenLineCap.Round,
                    DashStyle = st.Dashed ? new DashStyle([2.2, 1.6], 0) : DashStyles.Solid,
                };
                dc.DrawLine(pen, from, to);
                if (atEnd) dc.DrawGeometry(brush, null, Head(p1, dir, head));
                if (atStart) dc.DrawGeometry(brush, null, Head(p0, -dir, head));
            }
        }
        return ToBuffer(visual, b, st.Shadow, (int)a.HeadLength * 2);
    }

    /// <summary>Tracé à main levée, lissé (courbes entre les points), bouts et angles arrondis.</summary>
    static PixelBuffer Stroke(PointI[] points, RectI b, uint color, int thickness)
    {
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            var pts = points.Select(p => new Point(p.X - b.X, p.Y - b.Y)).ToList();
            g.BeginFigure(pts[0], false, false);
            if (pts.Count == 1) g.LineTo(pts[0] + new Vector(0.1, 0), true, true);
            for (int i = 1; i < pts.Count; i++)
            {
                // milieu entre deux points comme fin de courbe : tracé doux sans angles
                var mid = i < pts.Count - 1 ? new Point((pts[i].X + pts[i + 1].X) / 2, (pts[i].Y + pts[i + 1].Y) / 2) : pts[i];
                g.QuadraticBezierTo(pts[i], mid, true, true);
            }
        }
        var pen = new Pen(new SolidColorBrush(StepRenderer.ToColor(color)), thickness)
        {
            StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round,
        };
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen()) dc.DrawGeometry(null, pen, geometry);
        return ToBuffer(visual, b, false, 0);
    }

    // ---- Légende ----

    static Geometry CalloutBody(Rect r, CalloutShape shape) => shape switch
    {
        CalloutShape.Ellipse => new EllipseGeometry(r),
        CalloutShape.Rectangle => new RectangleGeometry(r),
        _ => new RectangleGeometry(r, Math.Min(r.Width, r.Height) * 0.2, Math.Min(r.Width, r.Height) * 0.2),
    };

    static PixelBuffer Callout(CalloutObject c)
    {
        var b = c.Bounds;
        var s = c.Style;
        var r = new Rect(c.Rect.X - b.X, c.Rect.Y - b.Y, c.Rect.Width, c.Rect.Height);
        var center = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        var tip = new Point(c.Tail.X - b.X, c.Tail.Y - b.Y);
        Geometry shape = CalloutBody(r, s.Shape);
        var dir = tip - center;
        if (dir.Length > 1 && !shape.FillContains(tip))
        {
            dir.Normalize();
            // queue : triangle partant du centre (caché sous la bulle) jusqu'à la pointe
            var side = new Vector(-dir.Y, dir.X) * Math.Min(r.Width, r.Height) * 0.16;
            var f = new PathFigure { StartPoint = center + side, IsClosed = true };
            f.Segments.Add(new LineSegment(tip, true));
            f.Segments.Add(new LineSegment(center - side, true));
            shape = Geometry.Combine(shape, new PathGeometry([f]), GeometryCombineMode.Union, null);
        }
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawGeometry(s.Fill >> 24 == 0 ? null : new SolidColorBrush(StepRenderer.ToColor(s.Fill)),
                s.Stroke >> 24 == 0 || s.Thickness <= 0 ? null : new Pen(new SolidColorBrush(StepRenderer.ToColor(s.Stroke)), s.Thickness) { LineJoin = PenLineJoin.Round },
                shape);
            if (c.Text.Length > 0)
            {
                var ts = s.InnerText;
                double pad = Padding(ts);
                var ft = Format(c.Text, ts, Math.Max(1, r.Width - 2 * pad));
                dc.DrawText(ft, new Point(r.X + pad, r.Y + Math.Max(pad, (r.Height - ft.Height) / 2)));
            }
        }
        return ToBuffer(visual, b, s.Shadow, Math.Min(c.Rect.Width, c.Rect.Height));
    }

    /// <summary>Agrandit la bulle en hauteur si le texte ne tient pas (jamais de texte coupé).</summary>
    public static CalloutObject FitCallout(CalloutObject c)
    {
        var ts = c.Style.InnerText;
        double pad = Padding(ts);
        var ft = Format(c.Text, ts, Math.Max(1, c.Rect.Width - 2 * pad));
        int needed = (int)Math.Ceiling(ft.Height + 2 * pad) + (c.Style.Shape == CalloutShape.Ellipse ? (int)(ft.Height * 0.6) : 0);
        return needed > c.Rect.Height ? c with { Rect = c.Rect with { Height = needed } } : c;
    }

    // ---- Texte ----

    public static double Padding(TextStyle s) => Math.Max(4, s.Size * 0.2);

    static FormattedText Format(string text, TextStyle s, double maxWidth)
    {
        var ft = new FormattedText(text.Length == 0 ? " " : text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily(s.Font), s.Italic ? FontStyles.Italic : FontStyles.Normal, s.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal),
            s.Size, new SolidColorBrush(StepRenderer.ToColor(s.Color)), 1.0)
        {
            TextAlignment = s.Align switch { TextAlign.Center => TextAlignment.Center, TextAlign.Right => TextAlignment.Right, _ => TextAlignment.Left },
        };
        if (maxWidth > 0) ft.MaxTextWidth = maxWidth;
        return ft;
    }

    /// <summary>Taille de la zone d'après son texte : largeur du texte si AutoWidth, sinon largeur fixe ; hauteur toujours ajustée.</summary>
    public static TextObject MeasureText(TextObject t)
    {
        double pad = Padding(t.Style);
        var ft = t.AutoWidth ? Format(t.Text, t.Style, 0) : Format(t.Text, t.Style, Math.Max(1, t.Rect.Width - 2 * pad));
        int width = t.AutoWidth ? (int)Math.Ceiling(ft.WidthIncludingTrailingWhitespace + 2 * pad) : t.Rect.Width;
        int height = (int)Math.Ceiling(ft.Height + 2 * pad);
        return t with { Rect = t.Rect with { Width = Math.Max(width, 10), Height = height } };
    }

    static PixelBuffer Text(TextObject t)
    {
        var b = t.Bounds;
        var s = t.Style;
        double pad = Padding(s);
        var r = new Rect(t.Rect.X - b.X, t.Rect.Y - b.Y, t.Rect.Width, t.Rect.Height);
        var ft = Format(t.Text, s, Math.Max(1, r.Width - 2 * pad));
        var geometry = ft.BuildGeometry(new Point(r.X + pad, r.Y + pad));
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            if (s.Background >> 24 != 0)
                dc.DrawRoundedRectangle(new SolidColorBrush(StepRenderer.ToColor(s.Background)), null, r, pad * 0.6, pad * 0.6);
            if (s.Outline)
            {
                // Contour clair sous un texte foncé, foncé sous un texte clair.
                uint c = s.Color;
                double luminance = 0.299 * ((c >> 16) & 0xFF) + 0.587 * ((c >> 8) & 0xFF) + 0.114 * (c & 0xFF);
                var halo = new Pen(luminance < 140 ? Brushes.White : Brushes.Black, Math.Max(2, s.Size / 4.0)) { LineJoin = PenLineJoin.Round };
                dc.DrawGeometry(null, halo, geometry);
            }
            dc.DrawGeometry(new SolidColorBrush(StepRenderer.ToColor(s.Color)), null, geometry);
        }
        return ToBuffer(visual, b, s.Shadow, s.Size * 2);
    }

    static Geometry Head(Point tip, Vector dir, double length)
    {
        var side = new Vector(-dir.Y, dir.X) * length * 0.45;
        var baseCenter = tip - dir * length;
        var f = new PathFigure { StartPoint = tip, IsClosed = true, IsFilled = true };
        f.Segments.Add(new LineSegment(baseCenter + side, true));
        f.Segments.Add(new LineSegment(baseCenter - side, true));
        return new PathGeometry([f]);
    }

    /// <summary>Rend un visuel (avec ombre portée si demandé) dans un tampon BGRA non prémultiplié de la taille de bounds.</summary>
    public static PixelBuffer ToBuffer(Visual visual, RectI bounds, bool shadow, int size)
    {
        Visual root = visual;
        if (shadow)
        {
            var host = new ContainerVisual { Effect = new DropShadowEffect { BlurRadius = Math.Max(3, size / 6.0), ShadowDepth = Math.Max(1, size / 16.0), Opacity = 0.45 } };
            host.Children.Add(visual);
            root = host;
        }
        var rtb = new RenderTargetBitmap(Math.Max(1, bounds.Width), Math.Max(1, bounds.Height), 96, 96, PixelFormats.Pbgra32);
        rtb.Render(root);
        var buf = new PixelBuffer(rtb.PixelWidth, rtb.PixelHeight);
        rtb.CopyPixels(buf.Pixels, buf.Width * 4, 0);
        var px = buf.Pixels;
        for (int i = 0; i < px.Length; i += 4)
        {
            int alpha = px[i + 3];
            if (alpha == 0 || alpha == 255) continue;
            for (int k = 0; k < 3; k++) px[i + k] = (byte)Math.Min(255, px[i + k] * 255 / alpha);
        }
        return buf;
    }
}
