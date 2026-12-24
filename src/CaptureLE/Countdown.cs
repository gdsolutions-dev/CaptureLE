using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CaptureLE;

/// <summary>Compte à rebours du retardateur, en bas à droite de l'écran ; un clic dessus annule.
/// Ne prend pas le focus : un menu ouvert pendant le décompte reste ouvert pour la capture.</summary>
static class Countdown
{
    /// <returns>false si l'utilisateur a annulé.</returns>
    public static async Task<bool> RunAsync(TimeSpan wait)
    {
        const double size = 64;
        var end = DateTime.Now + wait; // horloge murale : juste aussi après une mise en veille (Planifier)
        var text = new TextBlock
        {
            FontWeight = FontWeights.SemiBold, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var area = SystemParameters.WorkArea;
        var w = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize,
            Topmost = true, ShowActivated = false, ShowInTaskbar = false, Width = size, Height = size,
            Left = area.Right - size - 24, Top = area.Bottom - size - 24,
            Content = new Border
            {
                CornerRadius = new CornerRadius(size / 2), Background = (Brush)Application.Current.FindResource("CaptureBrush"),
                Child = text, Cursor = Cursors.Hand, ToolTip = "Cliquer pour arrêter",
            },
        };
        bool cancelled = false;
        w.MouseLeftButtonDown += (_, _) => cancelled = true;
        w.Show();
        try
        {
            while (!cancelled && DateTime.Now < end)
            {
                var left = TimeSpan.FromSeconds(Math.Ceiling((end - DateTime.Now).TotalSeconds));
                text.Text = left.TotalSeconds < 60 ? left.Seconds.ToString()
                    : left.TotalHours < 1 ? left.ToString(@"m\:ss") : ((int)left.TotalHours) + left.ToString(@"\:mm\:ss");
                text.FontSize = text.Text.Length <= 2 ? 28 : text.Text.Length <= 5 ? 18 : 13;
                await Task.Delay(100);
            }
        }
        finally { w.Close(); }
        if (!cancelled) await Task.Delay(100); // laisser le décompte disparaître de l'écran
        return !cancelled;
    }
}
