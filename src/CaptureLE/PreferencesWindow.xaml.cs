using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CaptureLE.Core;

namespace CaptureLE;

/// <summary>Préférences à la Snagit : Général, Capture, Raccourcis. Chaque réglage s'applique et s'enregistre tout de suite.</summary>
public partial class PreferencesWindow : Window
{
    readonly App _app;
    readonly List<Action> _refreshKeys = [];
    bool _loading; // chargement des contrôles depuis les réglages : pas un choix de l'utilisateur
    Action? _stopRecording; // termine la saisie en cours (une seule zone à la fois)

    internal PreferencesWindow(App app)
    {
        _app = app;
        InitializeComponent();
        var s = app.Settings;
        IsVisibleChanged += (_, _) => { if (IsVisible) Load(); };
        StartupBox.Click += (_, _) => { s.StartWithWindows = StartupBox.IsChecked == true; Startup.Apply(s.StartWithWindows); app.SaveSettings(); };
        FullPanel.Checked += (_, _) => { if (!_loading) app.SetCompactCapture(false); };
        CompactPanel.Checked += (_, _) => { if (!_loading) app.SetCompactCapture(true); };
        LightTheme.Checked += (_, _) => { if (!_loading) app.SetTheme(AppTheme.Light); };
        DarkTheme.Checked += (_, _) => { if (!_loading) app.SetTheme(AppTheme.Dark); };
        MagnifierBox.Click += (_, _) => { s.Magnifier = MagnifierBox.IsChecked == true; app.SaveSettings(); };
        SimplePointerBox.Click += (_, _) => { s.SimplePointer = SimplePointerBox.IsChecked == true; app.SaveSettings(); };
        CursorBox.Click += (_, _) => { s.CaptureCursor = CursorBox.IsChecked == true; app.SaveSettings(); };
        SystemBox.Click += (_, _) => app.SetSystemCaptures(SystemBox.IsChecked == true);
        AutoRecordBox.Click += (_, _) => { s.AutoRecord = AutoRecordBox.IsChecked == true; AutoRecordPanel.IsEnabled = s.AutoRecord; app.SaveSettings(); };
        OverwriteBox.Click += (_, _) => { s.AutoRecordOverwrite = OverwriteBox.IsChecked == true; app.SaveSettings(); };
        FolderBox.TextChanged += (_, _) => { if (_loading) return; s.AutoRecordFolder = FolderBox.Text.Trim(); app.SaveSettings(); };
        PatternBox.TextChanged += (_, _) => { if (_loading) return; s.AutoRecordPattern = PatternBox.Text.Trim(); app.SaveSettings(); };

        foreach (var (radio, provider) in new[] { (AnthropicRadio, AiProvider.Anthropic), (OpenAiRadio, AiProvider.OpenAI), (GeminiRadio, AiProvider.Gemini) })
            radio.Checked += (_, _) => { if (_loading) return; s.AiProvider = provider; app.SaveSettings(); LoadAiFields(); };
        KeyBox.LostFocus += (_, _) => { s.SetAiKey(s.AiProvider, KeyBox.Password.Trim()); app.SaveSettings(); };
        ModelBox.LostFocus += (_, _) =>
        {
            var m = ModelBox.Text.Trim();
            if (m.Length == 0 || m == AiClient.DefaultModel(s.AiProvider)) s.AiModels.Remove(s.AiProvider); else s.AiModels[s.AiProvider] = m;
            app.SaveSettings();
        };
        FfmpegBox.LostFocus += (_, _) => { s.FfmpegPath = FfmpegBox.Text.Trim(); app.SaveSettings(); ShowFfmpegState(); };

        HotkeyRow("Capturer", () => app.ActiveHotkey, h => h is { } k && app.TryChangeHotkey(k), clearable: false);
        HotkeyRow("Capturer (second raccourci)", () => s.CaptureHotkey2, h => app.TryChangeExtraHotkey(App.ExtraKey.Capture2, h), clearable: true);
        HotkeyRow("Refaire la dernière capture", () => s.RedoHotkey, h => app.TryChangeExtraHotkey(App.ExtraKey.Redo, h), clearable: true);
        HotkeyRow("Afficher / masquer CaptureLE", () => s.ToggleHotkey, h => app.TryChangeExtraHotkey(App.ExtraKey.Toggle, h), clearable: true);
    }

    void Load()
    {
        _loading = true;
        var s = _app.Settings;
        StartupBox.IsChecked = s.StartWithWindows;
        (s.CompactCaptureBar ? CompactPanel : FullPanel).IsChecked = true;
        (s.Theme == AppTheme.Dark ? DarkTheme : LightTheme).IsChecked = true;
        MagnifierBox.IsChecked = s.Magnifier;
        SimplePointerBox.IsChecked = s.SimplePointer;
        CursorBox.IsChecked = s.CaptureCursor;
        SystemBox.IsChecked = s.OpenSystemCaptures;
        StorageBox.Text = AutoSave.DefaultDirectory;
        AutoRecordBox.IsChecked = s.AutoRecord;
        AutoRecordPanel.IsEnabled = s.AutoRecord;
        OverwriteBox.IsChecked = s.AutoRecordOverwrite;
        FolderBox.Text = s.AutoRecordFolder;
        PatternBox.Text = s.AutoRecordPattern;
        foreach (var r in _refreshKeys) r();
        (s.AiProvider switch { AiProvider.OpenAI => OpenAiRadio, AiProvider.Gemini => GeminiRadio, _ => AnthropicRadio }).IsChecked = true;
        LoadAiFields();
        FfmpegBox.Text = s.FfmpegPath ?? "";
        ShowFfmpegState();
        _loading = false;
    }

    void LoadAiFields()
    {
        var s = _app.Settings;
        KeyBox.Password = s.AiKey(s.AiProvider);
        ModelBox.Text = s.AiModel(s.AiProvider);
    }

    void ShowFfmpegState()
    {
        var found = Video.FfmpegExporter.Find(_app.Settings.FfmpegPath);
        FfmpegState.Text = found != null ? "ffmpeg trouvé : " + found : "ffmpeg introuvable : MP4 avec le moteur Windows uniquement, pas de GIF. Installation : winget install ffmpeg";
    }

    void BrowseFfmpeg_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "ffmpeg (ffmpeg.exe)|ffmpeg.exe|Programmes (*.exe)|*.exe" };
        if (dlg.ShowDialog(this) != true) return;
        FfmpegBox.Text = _app.Settings.FfmpegPath = dlg.FileName;
        _app.SaveSettings();
        ShowFfmpegState();
    }

    void SetStorage(string? folder)
    {
        _app.Settings.StorageFolder = folder;
        _app.SaveSettings();
        StorageBox.Text = AutoSave.DefaultDirectory;
    }

    void StorageBrowse_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = StorageBox.Text };
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK) SetStorage(dlg.SelectedPath);
    }

    void StorageReset_Click(object sender, RoutedEventArgs e) => SetStorage(null);

    void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = FolderBox.Text };
        if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        FolderBox.Text = _app.Settings.AutoRecordFolder = dlg.SelectedPath;
        _app.SaveSettings();
    }

    void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (PanelGeneral == null) return; // pendant InitializeComponent
        PanelGeneral.Visibility = TabGeneral.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelCapture.Visibility = TabCapture.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelHotkeys.Visibility = TabHotkeys.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelAi.Visibility = TabAi.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Une ligne « nom — zone de saisie du raccourci — effacer ». Clic, puis la combinaison ; Échap annule.</summary>
    void HotkeyRow(string label, Func<Hotkey?> get, Func<Hotkey?, bool> set, bool clearable)
    {
        var box = new TextBox
        {
            IsReadOnly = true, Cursor = Cursors.Hand, Width = 170, HorizontalContentAlignment = HorizontalAlignment.Center,
            FontFamily = new FontFamily("Consolas"), BorderThickness = new Thickness(0), Padding = new Thickness(8, 4, 8, 4),
            
        };
        box.SetResourceReference(Control.BackgroundProperty, "SubtleBrush");
        box.SetResourceReference(Control.ForegroundProperty, "TextBrush");
        void Show() => box.Text = get()?.ToString() ?? "(aucun)";
        _refreshKeys.Add(Show);

        bool recording = false;
        void Stop()
        {
            if (!recording) return;
            recording = false;
            _stopRecording = null;
            _app.ResumeHotkey();
            Show();
        }
        void Apply(Key key)
        {
            var m = Keyboard.Modifiers;
            var mods = HotkeyModifiers.None;
            if (m.HasFlag(ModifierKeys.Control)) mods |= HotkeyModifiers.Ctrl;
            if (m.HasFlag(ModifierKeys.Alt)) mods |= HotkeyModifiers.Alt;
            if (m.HasFlag(ModifierKeys.Shift)) mods |= HotkeyModifiers.Shift;
            if (m.HasFlag(ModifierKeys.Windows)) mods |= HotkeyModifiers.Win;
            var hotkey = new Hotkey(mods, KeyInterop.VirtualKeyFromKey(key));
            if (!hotkey.IsAllowed) { ShowError("Ajoutez Ctrl, Alt, Maj ou Win (seules Impr. écran, Pause et F1–F24 marchent seules)"); Stop(); return; }
            recording = false;
            _stopRecording = null;
            if (!set(hotkey)) ShowError("Raccourci déjà utilisé");
            Show();
        }
        box.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _stopRecording?.Invoke();
            recording = true;
            _stopRecording = Stop;
            _app.SuspendHotkey(); // sinon la combinaison actuelle déclencherait son action
            HotkeyError.Visibility = Visibility.Collapsed;
            box.Text = "Appuyez sur la combinaison…";
            box.Focus();
            e.Handled = true;
        };
        box.PreviewKeyDown += (_, e) =>
        {
            if (!recording) return;
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape) { Stop(); return; }
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
            Apply(key);
        };
        box.PreviewKeyUp += (_, e) => { if (recording && e.Key == Key.Snapshot) { e.Handled = true; Apply(Key.Snapshot); } }; // Impr. écran n'émet souvent qu'un KeyUp
        box.LostKeyboardFocus += (_, _) => Stop();

        var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
        if (clearable)
        {
            var clear = new Button { Content = "", Style = (Style)FindResource("IconButton"), Background = Brushes.Transparent, ToolTip = "Aucun raccourci", Margin = new Thickness(4, 0, 0, 0) };
            clear.Click += (_, _) => { set(null); Show(); };
            DockPanel.SetDock(clear, Dock.Right);
            row.Children.Add(clear);
        }
        DockPanel.SetDock(box, Dock.Right);
        row.Children.Add(box);
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        HotkeyRows.Children.Add(row);
    }

    void ShowError(string text)
    {
        HotkeyError.Text = text;
        HotkeyError.Visibility = Visibility.Visible;
    }

    void ResetHotkeys_Click(object sender, RoutedEventArgs e)
    {
        var defaults = new AppSettings();
        HotkeyError.Visibility = Visibility.Collapsed;
        if (!_app.TryChangeHotkey(Hotkey.Default)) ShowError("Impr. écran est déjà utilisé par Windows : raccourci de capture inchangé");
        _app.TryChangeExtraHotkey(App.ExtraKey.Capture2, defaults.CaptureHotkey2);
        _app.TryChangeExtraHotkey(App.ExtraKey.Redo, defaults.RedoHotkey);
        _app.TryChangeExtraHotkey(App.ExtraKey.Toggle, defaults.ToggleHotkey);
        foreach (var r in _refreshKeys) r();
    }

    void Close_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = true; // masquée, pas détruite : rouverte depuis la zone de notification ou la fenêtre de capture
        _stopRecording?.Invoke();
        Hide();
    }
}
