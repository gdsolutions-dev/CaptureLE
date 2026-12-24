using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CaptureLE.Core;

namespace CaptureLE.Editor;

/// <summary>Zone de saisie posée sur l'image (calque Overlay) : partagée par les outils Texte et Légende.
/// Échap valide ; l'outil valide aussi au clic ailleurs ou quand on change d'outil.</summary>
sealed class InlineTextEditor(EditorContext ctx)
{
    TextBox? _box;
    Action<string>? _onCommit;

    public bool IsOpen => _box != null;

    public void Open(RectI rect, bool autoWidth, string text, TextStyle style, Action<string> onCommit)
    {
        Commit();
        _onCommit = onCommit;
        _box = new TextBox { Text = text, AcceptsReturn = true, BorderBrush = Brushes.DeepSkyBlue, MinWidth = 20 };
        _box.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Commit(); } };
        Restyle(rect, autoWidth, style);
        ctx.Overlay.Children.Add(_box);
        _box.Dispatcher.BeginInvoke(() =>
        {
            if (_box == null) return;
            _box.Focus();
            Keyboard.Focus(_box);
            _box.CaretIndex = _box.Text.Length;
        }, System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>Place et met en forme la zone (taille, police, couleurs, alignement).</summary>
    public void Restyle(RectI rect, bool autoWidth, TextStyle s, bool transparent = false)
    {
        if (_box == null) return;
        double pad = VectorRenderer.Padding(s);
        Canvas.SetLeft(_box, rect.X);
        Canvas.SetTop(_box, rect.Y);
        _box.FontFamily = new FontFamily(s.Font);
        _box.FontSize = s.Size;
        _box.FontWeight = s.Bold ? FontWeights.Bold : FontWeights.Normal;
        _box.FontStyle = s.Italic ? FontStyles.Italic : FontStyles.Normal;
        _box.Foreground = new SolidColorBrush(StepRenderer.ToColor(s.Color));
        _box.Background = transparent || s.Background >> 24 == 0 ? Brushes.Transparent : new SolidColorBrush(StepRenderer.ToColor(s.Background));
        _box.TextAlignment = s.Align switch { TextAlign.Center => TextAlignment.Center, TextAlign.Right => TextAlignment.Right, _ => TextAlignment.Left };
        _box.Padding = new Thickness(Math.Max(0, pad - 3)); // la bordure et la marge interne du TextBox ajoutent ~3 px
        _box.BorderThickness = new Thickness(ctx.PixelSize);
        _box.CaretBrush = _box.Foreground;
        _box.TextWrapping = autoWidth ? TextWrapping.NoWrap : TextWrapping.Wrap;
        _box.Width = autoWidth ? double.NaN : rect.Width;
        _box.MinHeight = autoWidth ? 0 : rect.Height;
        _box.VerticalContentAlignment = VerticalAlignment.Center;
    }

    public void Commit()
    {
        if (_box == null) return;
        var text = _box.Text.TrimEnd('\r', '\n');
        ctx.Overlay.Children.Remove(_box);
        _box = null;
        var done = _onCommit;
        _onCommit = null;
        done?.Invoke(text);
    }
}
