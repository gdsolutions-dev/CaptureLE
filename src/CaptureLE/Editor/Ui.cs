using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CaptureLE.Editor;

/// <summary>Petits constructeurs pour les panneaux d'options écrits en code.</summary>
static class Ui
{
    public static Style Style(string key) => (Style)Application.Current.FindResource(key);
    public static Brush Brush(string key) => (Brush)Application.Current.FindResource(key);

    /// <summary>Lie la propriété à une ressource : suit le changement de thème en direct.</summary>
    public static T Dyn<T>(T el, DependencyProperty p, string key) where T : FrameworkElement { el.SetResourceReference(p, key); return el; }

    /// <summary>Titre de section en petites capitales, avec une valeur alignée à droite si fournie.</summary>
    public static FrameworkElement Header(string text, TextBlock? value = null)
    {
        var dock = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        if (value != null)
        {
            value.Style = Style("SectionLabel");
            value.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            DockPanel.SetDock(value, Dock.Right);
            dock.Children.Add(value);
        }
        dock.Children.Add(new TextBlock { Text = text.ToUpperInvariant(), Style = Style("SectionLabel") });
        return dock;
    }
}
