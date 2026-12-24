using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using CaptureLE.Core;

namespace CaptureLE;

public partial class CaptureWindow : Window
{
    readonly App _app;
    bool _recording;
    bool _filling; // remplissage de la liste Partage : pas un choix de l'utilisateur

    internal CaptureWindow(App app)
    {
        _app = app;
        InitializeComponent();
        var s = app.Settings;
        IsVisibleChanged += (_, _) => Refresh();
        void ShowAutoNote()
        {
            AutoRecordBox.IsChecked = s.AutoRecord;
            AutoRecordFolderText.Text = "Dossier :\n" + s.AutoRecordFolder;
            AutoRecordFolderText.ToolTip = s.AutoRecordFolder;
            AutoRecordFolderText.Visibility = s.AutoRecord ? Visibility.Visible : Visibility.Collapsed;
        }
        Activated += (_, _) => { ShowAutoNote(); if (!_recording) ShowHotkey(); }; // retour des Préférences : dossier auto ou raccourcis changés
        void Refresh()
        {
            if (!IsVisible) return;
            // Les réglages ont pu changer dans la mini-barre.
            ShowAutoNote();
            CursorBox.IsChecked = s.CaptureCursor;
            EditorBox.IsChecked = s.OpenEditor;
            CopyBox.IsChecked = s.CopyWithEditor;
            TempBox.IsChecked = s.AddToTempWithoutEditor;
            TempBox.IsEnabled = !s.OpenEditor;
            AutoSaveBox.Text = s.AutoSaveCount.ToString();
            TimerToggle.IsChecked = s.Timer;
            (s.TimerMode switch { TimerMode.Interval => IntervalMode, TimerMode.Schedule => ScheduleMode, _ => DelayMode }).IsChecked = true;
            DelaySecondsBox.Text = s.DelaySeconds.ToString();
            IntervalSecondsBox.Text = s.IntervalSeconds.ToString();
            ScheduleBox.Text = s.ScheduleTime.ToString("HH:mm");
            (s.CaptureMode switch { CaptureArea.Window => WindowMode, CaptureArea.FullScreen => FullScreenMode, _ => RegionMode }).IsChecked = true;
            FillShare();
            ShowHotkey();
        }
        ShareBox.SelectionChanged += (_, _) => ShareChanged();
        CursorBox.Click += (_, _) => { s.CaptureCursor = CursorBox.IsChecked == true; app.SaveSettings(); };
        void Mode(System.Windows.Controls.RadioButton b, CaptureArea m) => b.Checked += (_, _) => { if (s.CaptureMode != m) { s.CaptureMode = m; app.SaveSettings(); } };
        Mode(RegionMode, CaptureArea.Region);
        Mode(WindowMode, CaptureArea.Window);
        Mode(FullScreenMode, CaptureArea.FullScreen);
        EditorBox.Click += (_, _) => { s.OpenEditor = EditorBox.IsChecked == true; TempBox.IsEnabled = !s.OpenEditor; app.SaveSettings(); };
        CopyBox.Click += (_, _) => { s.CopyWithEditor = CopyBox.IsChecked == true; app.SaveSettings(); };
        TempBox.Click += (_, _) => { s.AddToTempWithoutEditor = TempBox.IsChecked == true; app.SaveSettings(); };
        AutoRecordBox.Click += (_, _) => { s.AutoRecord = AutoRecordBox.IsChecked == true; app.SaveSettings(); ShowAutoNote(); };
        // Nombre de captures gardées : chiffres seulement, appliqué en quittant le champ ou avec Entrée.
        AutoSaveBox.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(char.IsDigit);
        AutoSaveBox.LostKeyboardFocus += (_, _) => ApplyAutoSave();
        AutoSaveBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) ApplyAutoSave(); };
        TimerToggle.Click += (_, _) => { s.Timer = TimerToggle.IsChecked == true; app.SaveSettings(); };
        void Timer(RadioButton b, TimerMode m) => b.Checked += (_, _) => { if (s.TimerMode != m) { s.TimerMode = m; app.SaveSettings(); } };
        Timer(DelayMode, TimerMode.Delay);
        Timer(IntervalMode, TimerMode.Interval);
        Timer(ScheduleMode, TimerMode.Schedule);
        // Champs appliqués en quittant le champ ou avec Entrée ; saisie invalide → valeur précédente.
        void Field(TextBox box, Action apply, Func<string, bool> allowed)
        {
            box.PreviewTextInput += (_, e) => e.Handled = !allowed(e.Text);
            box.LostKeyboardFocus += (_, _) => { apply(); app.SaveSettings(); };
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { apply(); app.SaveSettings(); } };
        }
        static bool Digits(string t) => t.All(char.IsDigit);
        Field(DelaySecondsBox, () => DelaySecondsBox.Text = (s.DelaySeconds = Seconds(DelaySecondsBox, s.DelaySeconds, 60)).ToString(), Digits);
        Field(IntervalSecondsBox, () => IntervalSecondsBox.Text = (s.IntervalSeconds = Seconds(IntervalSecondsBox, s.IntervalSeconds, 3600)).ToString(), Digits);
        Field(ScheduleBox, () =>
        {
            if (TimeOnly.TryParse(ScheduleBox.Text.Replace('h', ':'), CultureInfo.InvariantCulture, out var t)) s.ScheduleTime = t;
            ScheduleBox.Text = s.ScheduleTime.ToString("HH:mm");
        }, t => t.All(c => char.IsDigit(c) || c is ':' or 'h'));
        ShowHotkey();
    }

    public void ShowHotkey()
    {
        HotkeyBox.Text = _app.ActiveHotkey?.ToString() ?? "(aucun)";
        var second = _app.Settings.CaptureHotkey2;
        Hotkey2Text.Text = "ou " + second;
        Hotkey2Text.Visibility = second is null ? Visibility.Collapsed : Visibility.Visible;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = true; // fermer = masquer, l'app reste dans la zone de notification
        StopRecording();
        Hide();
    }

    void CaptureButton_Click(object sender, RoutedEventArgs e) => _ = _app.CaptureAsync();

    void ApplyAutoSave()
    {
        int n = int.TryParse(AutoSaveBox.Text, out var v) ? Math.Clamp(v, 0, 999) : _app.Settings.AutoSaveCount;
        AutoSaveBox.Text = n.ToString();
        if (n != _app.Settings.AutoSaveCount) _app.SetAutoSaveCount(n);
    }

    static int Seconds(TextBox box, int current, int max) => int.TryParse(box.Text, out var v) ? Math.Clamp(v, 1, max) : current;

    void OpenAutoSaveFolder_Click(object sender, RoutedEventArgs e)
    {
        System.IO.Directory.CreateDirectory(AutoSave.DefaultDirectory);
        System.Diagnostics.Process.Start("explorer.exe", AutoSave.DefaultDirectory);
    }

    // Aucun, les destinations, puis les actions « Ajouter » / « Supprimer » (comme dans Snagit).
    void FillShare()
    {
        var s = _app.Settings;
        _filling = true;
        ShareBox.Items.Clear();
        ShareBox.Items.Add(new ComboBoxItem { Content = "Aucun" });
        foreach (var d in s.Destinations) ShareBox.Items.Add(new ComboBoxItem { Content = d.Name, Tag = d });
        ShareBox.Items.Add(new ComboBoxItem { Content = new Separator(), IsEnabled = false });
        ShareBox.Items.Add(new ComboBoxItem { Content = "Ajouter une destination…", Tag = "add" });
        ShareBox.Items.Add(new ComboBoxItem { Content = "Supprimer cette destination", Tag = "remove", IsEnabled = s.ShareTo != null });
        ShareBox.SelectedIndex = s.ShareTo is { } cur ? s.Destinations.IndexOf(cur) + 1 : 0; // introuvable → Aucun
        _filling = false;
    }

    void ShareChanged()
    {
        if (_filling || ShareBox.SelectedItem is not ComboBoxItem item) return;
        var s = _app.Settings;
        switch (item.Tag)
        {
            case "add":
                // Après la fermeture de la liste, sinon le menu se refermerait aussitôt.
                Dispatcher.InvokeAsync(() => AddMenu().IsOpen = true);
                break;
            case "remove":
                s.Destinations.Remove(s.ShareTo!);
                s.ShareTo = null;
                break;
            default:
                s.ShareTo = item.Tag as Destination;
                break;
        }
        _app.SaveSettings();
        FillShare();
    }

    ContextMenu AddMenu()
    {
        var menu = new ContextMenu { PlacementTarget = ShareBox, Placement = PlacementMode.Bottom };
        void Item(string text, Func<Destination?> make)
        {
            var mi = new MenuItem { Header = text };
            mi.Click += (_, _) => { if (make() is { } d) Add(d); };
            menu.Items.Add(mi);
        }
        Item("Dossier… (OneDrive, Dropbox, Google Drive, réseau…)", PickFolder);
        Item("Programme… (Word, PowerPoint, Paint…)", PickProgram);
        Item("E-mail", () => new Destination("E-mail", DestinationKind.Email));
        Item("Imprimante", () => new Destination("Imprimante", DestinationKind.Printer));
        return menu;
    }

    void Add(Destination d)
    {
        var s = _app.Settings;
        if (!s.Destinations.Contains(d)) s.Destinations.Add(d);
        s.ShareTo = d;
        _app.SaveSettings();
        FillShare();
    }

    Destination? PickFolder()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Dossier où enregistrer les captures" };
        if (dlg.ShowDialog(this) != true) return null;
        var name = Path.GetFileName(dlg.FolderName.TrimEnd('\\'));
        return new Destination(name.Length > 0 ? name : dlg.FolderName, DestinationKind.Folder, dlg.FolderName);
    }

    Destination? PickProgram()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Programme qui ouvrira les captures",
            Filter = "Programmes (*.exe)|*.exe",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        };
        if (dlg.ShowDialog(this) != true) return null;
        var desc = FileVersionInfo.GetVersionInfo(dlg.FileName).FileDescription;
        return new Destination(string.IsNullOrWhiteSpace(desc) ? Path.GetFileNameWithoutExtension(dlg.FileName) : desc.Trim(),
            DestinationKind.Program, dlg.FileName);
    }

    void OpenEditor_Click(object sender, RoutedEventArgs e) => _app.ShowEditor();

    void Library_Click(object sender, RoutedEventArgs e) => _app.ShowLibrary();

    void CompactButton_Click(object sender, RoutedEventArgs e) => _app.SetCompactCapture(true);

    void Preferences_Click(object sender, RoutedEventArgs e) => _app.ShowPreferences(this);

    void About_Click(object sender, RoutedEventArgs e) => App.ShowAbout(this);

    void TimerMore_Click(object sender, RoutedEventArgs e) => TimerPopup.IsOpen = true;

    void HotkeyBox_Click(object sender, MouseButtonEventArgs e)
    {
        _recording = true;
        _app.SuspendHotkey(); // sinon la combinaison actuelle déclencherait une capture
        HotkeyError.Visibility = Visibility.Collapsed;
        HotkeyBox.Text = "Appuyez sur la combinaison…";
        HotkeyBox.Focus();
        e.Handled = true;
    }

    void HotkeyBox_Key(object sender, KeyEventArgs e)
    {
        if (!_recording) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape) { StopRecording(); return; }
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        Apply(key);
    }

    // Impr. écran n'émet souvent qu'un KeyUp.
    void HotkeyBox_KeyUp(object sender, KeyEventArgs e)
    {
        if (_recording && e.Key == Key.Snapshot) { e.Handled = true; Apply(Key.Snapshot); }
    }

    void HotkeyBox_LostFocus(object sender, KeyboardFocusChangedEventArgs e) => StopRecording();

    void Apply(Key key)
    {
        var m = Keyboard.Modifiers;
        var mods = HotkeyModifiers.None;
        if (m.HasFlag(ModifierKeys.Control)) mods |= HotkeyModifiers.Ctrl;
        if (m.HasFlag(ModifierKeys.Alt)) mods |= HotkeyModifiers.Alt;
        if (m.HasFlag(ModifierKeys.Shift)) mods |= HotkeyModifiers.Shift;
        if (m.HasFlag(ModifierKeys.Windows)) mods |= HotkeyModifiers.Win;
        var hotkey = new Hotkey(mods, KeyInterop.VirtualKeyFromKey(key));
        if (!hotkey.IsAllowed)
        {
            ShowError("Ajoutez Ctrl, Alt, Maj ou Win (seules Impr. écran, Pause et F1–F24 marchent seules)");
            StopRecording();
            return;
        }
        _recording = false;
        if (!_app.TryChangeHotkey(hotkey)) ShowError("Raccourci déjà utilisé");
        ShowHotkey();
    }

    void ShowError(string text)
    {
        HotkeyError.Text = text;
        HotkeyError.Visibility = Visibility.Visible;
    }

    void StopRecording()
    {
        if (!_recording) return;
        _recording = false;
        _app.ResumeHotkey();
        ShowHotkey();
    }
}
