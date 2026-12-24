using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CaptureLE.Core;

namespace CaptureLE.Video;

/// <summary>Dessine les images de la vidéo : la capture cadrée par la caméra (<see cref="Camera"/>), la légende en bandeau, le fondu entre plans.
/// À utiliser sur le thread de l'interface (WPF).</summary>
sealed class StoryboardRenderer(Storyboard sb, IReadOnlyList<BitmapSource> images)
{
    static readonly Brush Background = Freeze(new SolidColorBrush(Color.FromRgb(16, 18, 24)));
    static readonly Brush CaptionBack = Freeze(new SolidColorBrush(Color.FromArgb(200, 0, 0, 0)));
    static readonly Typeface Face = new("Segoe UI Semibold");

    readonly int _w = sb.Width, _h = sb.Height;
    readonly RenderTargetBitmap _target = new(sb.Width, sb.Height, 96, 96, PixelFormats.Pbgra32);

    static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

    /// <summary>Image de la vidéo en BGRA ; le tampon est le même à chaque appel si on le fournit.</summary>
    public PixelBuffer Render(FrameSpec f, PixelBuffer? into = null)
    {
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Background, null, new Rect(0, 0, _w, _h));
            DrawScene(dc, f.Scene, f.T);
            if (f.FadeFrom >= 0)
            {
                // Le plan précédent, figé sur son dernier cadrage, s'efface par-dessus.
                dc.PushOpacity(f.FadeAlpha);
                dc.DrawRectangle(Background, null, new Rect(0, 0, _w, _h));
                DrawScene(dc, f.FadeFrom, 1);
                dc.Pop();
            }
        }
        _target.Clear();
        _target.Render(visual);
        var buf = into ?? new PixelBuffer(_w, _h);
        _target.CopyPixels(buf.Pixels, _w * 4, 0);
        return buf;
    }

    void DrawScene(DrawingContext dc, int index, double t)
    {
        var scene = sb.Scenes[index];
        var img = images[scene.Image];
        var v = Camera.ViewAt(scene.Focus, t, img.PixelWidth, img.PixelHeight);
        double k = _w / v.W; // pixels vidéo par pixel de capture
        dc.PushTransform(new MatrixTransform(k, 0, 0, k, -v.X * k, -v.Y * k));
        dc.DrawImage(img, new Rect(0, 0, img.PixelWidth, img.PixelHeight));
        dc.Pop();
        if (scene.Caption.Length > 0) DrawCaption(dc, scene.Caption);
    }

    void DrawCaption(DrawingContext dc, string caption)
    {
        double size = _h / 24.0, pad = size * 0.7, maxW = _w * 0.8;
        var text = new FormattedText(caption, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, size, Brushes.White, 1.0)
        {
            MaxTextWidth = maxW - 2 * pad,
            MaxTextHeight = _h * 0.3,
            Trimming = TextTrimming.CharacterEllipsis,
        };
        double w = text.Width + 2 * pad, h = text.Height + pad;
        dc.DrawRoundedRectangle(CaptionBack, null, new Rect((_w - w) / 2, _h - h - _h * 0.05, w, h), pad * 0.6, pad * 0.6);
        dc.DrawText(text, new Point((_w - text.Width) / 2, _h - h - _h * 0.05 + pad / 2));
    }
}
