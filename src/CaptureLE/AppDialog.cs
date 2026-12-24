using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CaptureLE;

/// <summary>Fenêtre de message aux couleurs de l'app (thème clair/sombre). Mêmes signatures que MessageBox.Show.</summary>
static class AppDialog
{
    public static MessageBoxResult Show(string text, string caption, MessageBoxButton buttons, MessageBoxImage icon) =>
        Show(null, text, caption, buttons, icon);

    public static MessageBoxResult Show(Window? owner, string text, string caption, MessageBoxButton buttons, MessageBoxImage icon)
    {
        var result = MessageBoxResult.None;
        var window = new Window
        {
            Title = caption,
            Width = 420,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Topmost = owner is null,
            Style = (Style)Application.Current.FindResource("AppWindow"),
            Background = (Brush)Application.Current.FindResource("PanelBrush"),
            Owner = owner,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
        };

        var panel = new StackPanel { Margin = new Thickness(22, 20, 22, 18) };

        // Icône Segoe MDL2 : avertissement, erreur, information, question.
        string? glyph = icon switch
        {
            MessageBoxImage.Warning => "",
            MessageBoxImage.Error => "",
            MessageBoxImage.Information => "",
            MessageBoxImage.Question => "",
            _ => null,
        };
        var top = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition() } };
        if (glyph is not null)
        {
            var accent = icon is MessageBoxImage.Warning or MessageBoxImage.Error ? "CaptureBrush" : "AccentBrush";
            top.Children.Add(new TextBlock
            {
                Text = glyph,
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 22,
                Foreground = (Brush)Application.Current.FindResource(accent),
                Margin = new Thickness(0, 0, 16, 0),
                VerticalAlignment = VerticalAlignment.Top,
            });
        }
        var message = new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 13,
            Foreground = (Brush)Application.Current.FindResource("TextBrush"),
        };
        Grid.SetColumn(message, 1);
        top.Children.Add(message);
        panel.Children.Add(top);

        var buttonRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
        void Add(string label, MessageBoxResult value, bool primary)
        {
            var button = new Button
            {
                Content = label,
                MinWidth = 90,
                Margin = new Thickness(8, 0, 0, 0),
                Style = (Style)Application.Current.FindResource(primary ? "PrimaryButton" : "SecondaryButton"),
                IsDefault = primary,
                IsCancel = value is MessageBoxResult.Cancel or MessageBoxResult.No,
            };
            button.Click += (_, _) => { result = value; window.Close(); };
            buttonRow.Children.Add(button);
        }
        switch (buttons)
        {
            case MessageBoxButton.YesNo:
                Add("Oui", MessageBoxResult.Yes, true);
                Add("Non", MessageBoxResult.No, false);
                break;
            case MessageBoxButton.YesNoCancel:
                Add("Oui", MessageBoxResult.Yes, true);
                Add("Non", MessageBoxResult.No, false);
                Add("Annuler", MessageBoxResult.Cancel, false);
                break;
            case MessageBoxButton.OKCancel:
                Add("OK", MessageBoxResult.OK, true);
                Add("Annuler", MessageBoxResult.Cancel, false);
                break;
            default:
                Add("OK", MessageBoxResult.OK, true);
                break;
        }
        panel.Children.Add(buttonRow);

        window.Content = panel;
        window.ShowDialog();
        return result;
    }
}
