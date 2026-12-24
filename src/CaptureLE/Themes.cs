using System.Windows;
using System.Windows.Media;
using CaptureLE.Core;

namespace CaptureLE;

static class Themes
{
    // Couleurs des pinceaux de Theme.xaml qui changent d'un thème à l'autre (l'accent et le rouge capture restent).
    static readonly Dictionary<string, (string Light, string Dark)> Palette = new()
    {
        ["AppBackgroundBrush"] = ("#F4F5F7", "#1E1F22"),
        ["CanvasBrush"] = ("#E9EBEF", "#17181A"),
        ["PanelBrush"] = ("#FFFFFF", "#2B2D31"),
        ["BorderBrush"] = ("#E1E3E8", "#3C3F45"),
        ["SubtleBrush"] = ("#EEF0F3", "#383A40"),
        ["SubtleHoverBrush"] = ("#E3E6EA", "#44474E"),
        ["TextBrush"] = ("#222222", "#E6E7EA"),
        ["MutedTextBrush"] = ("#6B7280", "#9AA0AA"),
        ["TrackBrush"] = ("#D5D9E0", "#4A4D55"),
        ["AccentSoftBrush"] = ("#DFE9FB", "#26395C"),
    };

    /// <summary>Remplace les pinceaux (les styles figent les leurs, donc pas de mutation) : le XAML les référence en DynamicResource.</summary>
    public static void Apply(AppTheme theme)
    {
        foreach (var (key, (light, dark)) in Palette)
            Application.Current.Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(theme == AppTheme.Dark ? dark : light));
    }
}
