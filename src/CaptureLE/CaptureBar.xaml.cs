using System.Windows;
using System.Windows.Input;
using CaptureLE.Core;

namespace CaptureLE;

public partial class CaptureBar : Window
{
    readonly App _app;

    internal CaptureBar(App app)
    {
        _app = app;
        InitializeComponent();
        var s = app.Settings;
        CursorToggle.Click += (_, _) => { s.CaptureCursor = CursorToggle.IsChecked == true; app.SaveSettings(); };
        EditorToggle.Click += (_, _) => { s.OpenEditor = EditorToggle.IsChecked == true; TempToggle.IsEnabled = !s.OpenEditor; app.SaveSettings(); };
        CopyToggle.Click += (_, _) => { s.CopyWithEditor = CopyToggle.IsChecked == true; app.SaveSettings(); };
        TempToggle.Click += (_, _) => { s.AddToTempWithoutEditor = TempToggle.IsChecked == true; app.SaveSettings(); };
        IsVisibleChanged += (_, _) => { if (IsVisible) Sync(); };
        Activated += (_, _) => Sync(); // retour des Préférences
        // Coin haut-centre de l'écran principal au premier affichage.
        Loaded += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            Left = area.Left + (area.Width - ActualWidth) / 2;
            Top = area.Top + 8;
        };
    }

    /// <summary>Reflète les réglages (ils peuvent avoir changé dans le panneau).</summary>
    public void Sync()
    {
        CursorToggle.IsChecked = _app.Settings.CaptureCursor;
        AutoDot.Visibility = _app.Settings.AutoRecord ? Visibility.Visible : Visibility.Collapsed;
        AutoDot.ToolTip = _app.Settings.AutoRecordNote;
        EditorToggle.IsChecked = _app.Settings.OpenEditor;
        CopyToggle.IsChecked = _app.Settings.CopyWithEditor;
        TempToggle.IsChecked = _app.Settings.AddToTempWithoutEditor;
        TempToggle.IsEnabled = !_app.Settings.OpenEditor;
        HotkeyLabel.Content = _app.ActiveHotkey?.ToString() ?? "(aucun)";
        ModeButton.Content = ModeName(_app.Settings.CaptureMode);
    }

    void Bar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    internal static string ModeName(CaptureArea m) => m switch
    {
        CaptureArea.Window => "Fenêtre",
        CaptureArea.FullScreen => "Plein écran",
        _ => "Zone",
    };

    // Zone → Fenêtre → Plein écran → Zone
    void Mode_Click(object sender, RoutedEventArgs e)
    {
        _app.Settings.CaptureMode = (CaptureArea)(((int)_app.Settings.CaptureMode + 1) % 3);
        _app.SaveSettings();
        Sync();
    }

    void Capture_Click(object sender, RoutedEventArgs e) => _ = _app.CaptureAsync();
    void Expand_Click(object sender, RoutedEventArgs e) => _app.SetCompactCapture(false);
    void OpenEditor_Click(object sender, RoutedEventArgs e) => _app.ShowEditor();
    void Preferences_Click(object sender, RoutedEventArgs e) => _app.ShowPreferences();
    void Hide_Click(object sender, RoutedEventArgs e) => Hide();
}
