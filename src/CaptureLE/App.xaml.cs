using System.Drawing;
using System.IO;
using System.Windows;
using CaptureLE.Core;
using CaptureLE.Editor;
using Forms = System.Windows.Forms;

namespace CaptureLE;

public partial class App : Application
{
    Mutex? _mutex;
    EventWaitHandle? _showEditor; // signalé par un second lancement « --editor » (raccourci CaptureLE Editor)
    Forms.NotifyIcon? _tray;
    HotkeyManager? _hotkeys, _toggleKey, _redoKey, _captureKey2;
    SystemCaptureWatcher? _systemCaptures;
    PreferencesWindow? _prefs;
    RectI? _lastArea; // dernière zone capturée, pour « Refaire la dernière capture »
    CaptureWindow? _captureWindow;
    CaptureBar? _captureBar;
    EditorWindow? _editor;
    bool _capturing;

    internal AppSettings Settings { get; private set; } = new();
    internal Hotkey? ActiveHotkey => _hotkeys?.Current;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Filet de sécurité : une erreur imprévue ne doit pas fermer l'app et perdre les captures du bandeau.
        DispatcherUnhandledException += (_, ev) =>
        {
            // Détail complet dans un journal, pour pouvoir corriger ; message court à l'écran.
            try
            {
                var log = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CaptureLE", "erreurs.log");
                Directory.CreateDirectory(Path.GetDirectoryName(log)!);
                File.AppendAllText(log, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}{ev.Exception}{Environment.NewLine}{Environment.NewLine}");
            }
            catch (IOException) { }
            AppDialog.Show("Erreur inattendue : " + ev.Exception.Message, "CaptureLE", MessageBoxButton.OK, MessageBoxImage.Error);
            ev.Handled = true;
        };
        // Double-clic sur un .capturele ou une image (« Ouvrir avec ») : l'exe reçoit le chemin du fichier.
        string? file = e.Args.FirstOrDefault(a => IsOpenable(a) && File.Exists(a));
        bool editor = e.Args.Contains("--editor") || file != null;
        _mutex = new Mutex(true, "CaptureLE.SingleInstance", out bool first);
        _showEditor = new EventWaitHandle(false, EventResetMode.AutoReset, "CaptureLE.ShowEditor");
        if (!first)
        {
            if (file != null) try { File.WriteAllText(PendingFile, Path.GetFullPath(file)); } catch (IOException) { }
            if (editor) _showEditor.Set(); // l'instance déjà lancée ouvre l'éditeur (et le fichier déposé ci-dessus)
            Shutdown();
            return;
        }
        ThreadPool.RegisterWaitForSingleObject(_showEditor, (_, _) => Dispatcher.BeginInvoke(ShowEditorAndPendingFile), null, Timeout.Infinite, false);

        MoveLegacy(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)); // réglages
        MoveLegacy(Path.GetTempPath()); // captures récentes (AutoSave)
        Settings = AppSettings.Load(AppSettings.DefaultPath);
        AutoSave.Custom = Settings.StorageFolder;
        if (Settings.StartWithWindows) CaptureLE.Startup.Apply(true); // chemin de l'exe à jour (nouveau dossier, nouveau nom)
        VectorRender.Rasterizer = VectorRenderer.Rasterize;
        TextObject.Measurer = VectorRenderer.MeasureText;
        Themes.Apply(Settings.Theme);
        _hotkeys = new HotkeyManager(() => _ = CaptureAsync());
        _toggleKey = new HotkeyManager(ToggleCaptureWindow);
        _redoKey = new HotkeyManager(() => _ = CaptureAsync(redo: true));
        _captureKey2 = new HotkeyManager(() => _ = CaptureAsync());
        if (Settings.ToggleHotkey is { } t) _toggleKey.TryRegister(t); // en conflit : simplement inactif, réglable dans les Préférences
        if (Settings.RedoHotkey is { } r) _redoKey.TryRegister(r);
        if (Settings.CaptureHotkey2 is { } c2) _captureKey2.TryRegister(c2);
        SetSystemCaptures(Settings.OpenSystemCaptures);
        _tray = CreateTray();
        _captureWindow = new CaptureWindow(this);
        _captureBar = new CaptureBar(this);

        if (!_hotkeys.TryRegister(Settings.Hotkey))
        {
            bool fallback = _hotkeys.TryRegister(Hotkey.Fallback);
            var msg = $"Le raccourci {Settings.Hotkey} est déjà utilisé" + (fallback ? $" ; {Hotkey.Fallback} est actif à la place." : ".");
            if (Settings.Hotkey == Hotkey.Default)
                msg += " Pour libérer Impr. écran : Paramètres Windows > Accessibilité > Clavier > « Utiliser Impr. écran pour ouvrir la Capture d'écran ».";
            _tray.ShowBalloonTip(8000, "CaptureLE", msg, Forms.ToolTipIcon.Warning);
            _captureWindow.ShowHotkey();
        }

        if (editor) { ShowEditor(); if (file != null) Editor.OpenFile(file); }
        else if (!e.Args.Contains("--tray")) ShowCaptureWindow();
    }

    static readonly string[] OpenableImages = [".png", ".jpg", ".jpeg", ".bmp", ".gif"];

    static bool IsOpenable(string path) =>
        path.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)
        || OpenableImages.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    static string PendingFile => Path.Combine(Path.GetTempPath(), "CaptureLE", "open-project.txt");

    /// <summary>Un second lancement a déposé le chemin d'un fichier à ouvrir (double-clic alors que l'appli tourne).</summary>
    void ShowEditorAndPendingFile()
    {
        ShowEditor();
        try
        {
            if (!File.Exists(PendingFile)) return;
            var path = File.ReadAllText(PendingFile).Trim();
            File.Delete(PendingFile);
            if (File.Exists(path)) Editor.OpenFile(path);
        }
        catch (IOException) { }
    }

    /// <summary>CaptureIt (ancien nom) → CaptureLE : reprend le dossier s'il n'y a pas encore de dossier CaptureLE.</summary>
    static void MoveLegacy(string parent)
    {
        string old = Path.Combine(parent, "CaptureIt"), now = Path.Combine(parent, "CaptureLE");
        try { if (Directory.Exists(old) && !Directory.Exists(now)) Directory.Move(old, now); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkeys?.Dispose();
        _toggleKey?.Dispose();
        _redoKey?.Dispose();
        _captureKey2?.Dispose();
        _systemCaptures?.Dispose();
        if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
        _mutex?.Dispose();
        base.OnExit(e);
    }

    Forms.NotifyIcon CreateTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Capturer", null, (_, _) => _ = CaptureAsync());
        menu.Items.Add("Fenêtre de capture", null, (_, _) => ShowCaptureWindow());
        menu.Items.Add("Editor", null, (_, _) => ShowEditor());
        menu.Items.Add("Bibliothèque", null, (_, _) => ShowLibrary());
        menu.Items.Add("Préférences…", null, (_, _) => ShowPreferences());
        menu.Items.Add("À propos de CaptureLE", null, (_, _) => ShowAbout());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Quitter", null, (_, _) => Quit());
        var tray = new Forms.NotifyIcon { Icon = MakeIcon(), Text = "CaptureLE", ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += (_, _) => ShowCaptureWindow();
        return tray;
    }

    // Même fichier que l'icône de l'exe, en petite taille pour la zone de notification.
    static Icon MakeIcon()
    {
        using var stream = GetResourceStream(new Uri("pack://application:,,,/Assets/CaptureLE.ico")).Stream;
        return new Icon(stream, Forms.SystemInformation.SmallIconSize);
    }

    /// <summary>Affiche la fenêtre de capture dans le dernier mode choisi (panneau ou mini-barre).</summary>
    internal void ShowCaptureWindow()
    {
        Window w = Settings.CompactCaptureBar ? _captureBar! : _captureWindow!;
        w.Show();
        w.WindowState = WindowState.Normal;
        w.Activate();
    }

    internal void SetCompactCapture(bool compact)
    {
        Settings.CompactCaptureBar = compact;
        SaveSettings();
        (compact ? (Window)_captureWindow! : _captureBar!).Hide();
        ShowCaptureWindow();
    }

    EditorWindow Editor => _editor ??= new EditorWindow(Settings, SaveSettings, ShowCaptureWindow, () => ShowPreferences(_editor), ShowLibrary);

    internal void ShowEditor() => Editor.ShowAndActivate();

    LibraryWindow? _library;

    internal void ShowLibrary()
    {
        _library ??= new LibraryWindow();
        _library.Reload(); // captures faites depuis la dernière ouverture
        _library.Show();
        _library.WindowState = WindowState.Normal;
        _library.Activate();
    }

    internal static void ShowAbout(Window? owner = null)
    {
        var version = typeof(App).Assembly.GetName().Version!.ToString(3); // <Version> du csproj, incrémentée par setup.ps1
        var text = $"CaptureLE\nVersion {version}\n\n© SARL IN SET";
        if (owner is null) AppDialog.Show(text, "À propos de CaptureLE", MessageBoxButton.OK, MessageBoxImage.Information);
        else AppDialog.Show(owner, text, "À propos de CaptureLE", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    internal void SaveSettings()
    {
        AutoSave.Custom = Settings.StorageFolder;
        Settings.Save(AppSettings.DefaultPath);
    }

    internal void ShowPreferences(Window? owner = null)
    {
        _prefs ??= new PreferencesWindow(this);
        _prefs.Owner = owner is { IsVisible: true } ? owner : null;
        _prefs.Show();
        _prefs.WindowState = WindowState.Normal;
        _prefs.Activate();
    }

    void ToggleCaptureWindow()
    {
        Window w = Settings.CompactCaptureBar ? _captureBar! : _captureWindow!;
        if (w.IsVisible) w.Hide(); else ShowCaptureWindow();
    }

    internal void SetTheme(AppTheme theme)
    {
        Settings.Theme = theme;
        SaveSettings();
        Themes.Apply(theme);
    }

    internal void SetSystemCaptures(bool on)
    {
        Settings.OpenSystemCaptures = on;
        SaveSettings();
        _systemCaptures?.Dispose();
        _systemCaptures = on ? new SystemCaptureWatcher(image => { var recorded = RecordAuto(image); OpenInEditor(image, KeepCopy(image), recorded); }) : null;
    }

    // Tous les raccourcis sont suspendus ensemble pendant la saisie d'une combinaison (sinon l'un déclencherait une action).
    internal void SuspendHotkey()
    {
        _hotkeys?.Unregister();
        _toggleKey?.Unregister();
        _redoKey?.Unregister();
        _captureKey2?.Unregister();
    }

    internal void ResumeHotkey()
    {
        if (_hotkeys!.Current is null && !_hotkeys.TryRegister(Settings.Hotkey)) _hotkeys.TryRegister(Hotkey.Fallback);
        if (_toggleKey!.Current is null && Settings.ToggleHotkey is { } t) _toggleKey.TryRegister(t);
        if (_redoKey!.Current is null && Settings.RedoHotkey is { } r) _redoKey.TryRegister(r);
        if (_captureKey2!.Current is null && Settings.CaptureHotkey2 is { } c2) _captureKey2.TryRegister(c2);
    }

    internal enum ExtraKey { Redo, Toggle, Capture2 }

    /// <summary>Raccourci secondaire (Refaire, Afficher/masquer, second Capturer) ; null = aucun.
    /// Échec (déjà pris) → l'ancien est conservé.</summary>
    internal bool TryChangeExtraHotkey(ExtraKey which, Hotkey? h)
    {
        ResumeHotkey();
        var (manager, old) = which switch
        {
            ExtraKey.Redo => (_redoKey!, Settings.RedoHotkey),
            ExtraKey.Toggle => (_toggleKey!, Settings.ToggleHotkey),
            _ => (_captureKey2!, Settings.CaptureHotkey2),
        };
        manager.Unregister();
        if (h is { } k && !manager.TryRegister(k))
        {
            if (old is { } o) manager.TryRegister(o);
            return false;
        }
        switch (which)
        {
            case ExtraKey.Redo: Settings.RedoHotkey = h; break;
            case ExtraKey.Toggle: Settings.ToggleHotkey = h; break;
            default: Settings.CaptureHotkey2 = h; break;
        }
        SaveSettings();
        return true;
    }

    internal bool TryChangeHotkey(Hotkey h)
    {
        ResumeHotkey(); // l'ancien doit être actif pour être restauré en cas d'échec
        if (!_hotkeys!.TryRegister(h)) return false;
        Settings.Hotkey = h;
        SaveSettings();
        return true;
    }

    /// <param name="redo">Reprend la dernière zone sans la re-sélectionner (ni retardateur).</param>
    internal async Task CaptureAsync(bool redo = false)
    {
        if (_capturing) return;
        if (redo && _lastArea is null)
        {
            _tray?.ShowBalloonTip(3000, "CaptureLE", "Aucune capture à refaire pour l'instant.", Forms.ToolTipIcon.Info);
            return;
        }
        // Sans Editor, il faut une destination (dossier auto ou temporaire) : sinon la capture serait perdue.
        if (!Settings.OpenEditor && !Settings.CopyWithEditor && !Settings.AutoRecord && !(Settings.AddToTempWithoutEditor && Settings.AutoSaveCount > 0))
        {
            // Fenêtre et non bulle : la bulle de la zone de notification peut être masquée par Windows (Concentration / notifications désactivées).
            AppDialog.Show("Capture bloquée : aucune destination.\n\nCochez « Ouvrir l'Editor après capture », « Copier aussi dans le presse-papiers », « Ajouter au dossier temporaire » ou activez l'enregistrement automatique.", "CaptureLE", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _capturing = true;
        try
        {
            // Masquer la fenêtre de capture pendant la prise de vue, puis la remettre telle quelle.
            var shown = new Window[] { _captureWindow!, _captureBar! }.Where(w => w.IsVisible).ToList();
            foreach (var w in shown) w.Hide();
            if (shown.Count > 0) await Task.Delay(150); // laisser la fenêtre disparaître de l'écran
            var images = new List<PixelBuffer>();
            bool toEditor = false;
            try
            {
                TimerMode? timer = Settings.Timer && !redo ? Settings.TimerMode : null;
                if (timer == TimerMode.Delay && !await Countdown.RunAsync(TimeSpan.FromSeconds(Settings.DelaySeconds))) return;
                var (image, area, shift) = redo ? (Grab(_lastArea!.Value), _lastArea.Value, false) : await SelectAsync();
                toEditor = shift;
                if (image is null) return;
                _lastArea = area;
                if (timer == TimerMode.Schedule)
                {
                    if (!await Countdown.RunAsync(Until(Settings.ScheduleTime))) return;
                    image = Grab(area);
                }
                images.Add(image);
                // ponytail: la série reste en mémoire jusqu'à l'arrêt (~8 Mo par écran Full HD) ; livrer au fil de l'eau si les séries s'allongent.
                // Livrées à la fin seulement : l'Editor ouvert à chaque prise se retrouverait dans la suivante.
                if (timer == TimerMode.Interval)
                    while (await Countdown.RunAsync(TimeSpan.FromSeconds(Settings.IntervalSeconds))) images.Add(Grab(area));
            }
            finally
            {
                // Sans Editor (copie ou enregistrement auto seulement) : CaptureLE ne revient pas au premier plan.
                bool quiet = images.Count > 0 && !(toEditor || Settings.OpenEditor);
                if (!quiet) foreach (var w in shown) w.Show();
            }
            foreach (var image in images) Deliver(image, toEditor);
        }
        catch (Exception ex)
        {
            _tray?.ShowBalloonTip(5000, "CaptureLE", "Capture impossible : " + ex.Message, Forms.ToolTipIcon.Error);
        }
        finally { _capturing = false; }
    }

    /// <summary>Écran figé puis zone choisie (ou l'écran sous le pointeur en Plein écran), avec sa position en pixels physiques.</summary>
    async Task<(PixelBuffer? Image, RectI Area, bool ToEditor)> SelectAsync()
    {
        var windows = WindowList.TopLevelWindows(); // avant l'overlay, qui serait sinon la fenêtre du dessus
        var frozen = ScreenCapturer.CaptureVirtualScreen(Settings.CaptureCursor, out var bounds);
        if (Settings.CaptureMode == CaptureArea.FullScreen)
        {
            var m = Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds; // l'écran sous le pointeur
            return (ImageConvert.Crop(frozen, new RectI(m.X - bounds.X, m.Y - bounds.Y, m.Width, m.Height)), new RectI(m.X, m.Y, m.Width, m.Height), false);
        }
        var (selected, area, scroll, toEditor) = await SelectionOverlay.SelectAsync(frozen, bounds, windows, Settings.CaptureMode,
            m => { Settings.CaptureMode = m; SaveSettings(); }, Settings.Magnifier, Settings.SimplePointer, Settings.AutoRecordNote);
        if (scroll is null) return (selected, area, toEditor);
        await Task.Delay(150); // laisser l'écran figé disparaître : on capture l'écran réel
        return (await ScrollCapture.RunAsync(scroll.Window, scroll.Horizontal), area, toEditor);
    }

    /// <summary>Reprend la même zone de l'écran (Intervalle, Planifier).</summary>
    PixelBuffer Grab(RectI area)
    {
        var screen = ScreenCapturer.CaptureVirtualScreen(Settings.CaptureCursor, out var b);
        return ImageConvert.Crop(screen, new RectI(area.X - b.X, area.Y - b.Y, area.Width, area.Height));
    }

    /// <summary>Temps restant jusqu'à la prochaine occurrence de l'heure : aujourd'hui, sinon demain.</summary>
    static TimeSpan Until(TimeOnly time)
    {
        var now = DateTime.Now;
        var at = now.Date + time.ToTimeSpan();
        return (at > now ? at : at.AddDays(1)) - now;
    }

    /// <param name="toEditor">Maj tenue au relâcher : envoie dans l'Editor même si l'option est désactivée.</param>
    void Deliver(PixelBuffer image, bool toEditor)
    {
        bool editor = toEditor || Settings.OpenEditor;
        var copy = editor || Settings.AddToTempWithoutEditor ? KeepCopy(image) : null;
        var recorded = RecordAuto(image);
        if (editor) OpenInEditor(image, copy, recorded);
        if (Settings.CopyWithEditor) ClipboardService.SetImage(image);
        if (Settings.ShareTo is { } dest)
        {
            try
            {
                if (Share.Send(dest, image) is { } msg) _tray?.ShowBalloonTip(3000, "CaptureLE", msg, Forms.ToolTipIcon.Info);
            }
            catch (Exception ex) // la capture, elle, est bien faite
            {
                _tray?.ShowBalloonTip(5000, "CaptureLE", $"Partage vers « {dest.Name} » impossible : {ex.Message}", Forms.ToolTipIcon.Error);
            }
        }
    }

    /// <summary>Enregistrement automatique (dossier + modèle des Préférences), pour toute capture : raccourci ou outil Windows.</summary>
    /// <returns>true si la capture a été enregistrée.</returns>
    bool RecordAuto(PixelBuffer image)
    {
        if (!Settings.AutoRecord) return false;
        try
        {
            var path = AutoRecord.Resolve(Settings.AutoRecordFolder, Settings.AutoRecordPattern, Settings.AutoRecordOverwrite, DateTime.Now);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var s = File.Create(path);
            ImageConvert.SavePng(image, s);
            return true;
        }
        catch (Exception ex) // la capture, elle, est bien faite : on signale sans bloquer l'Editor
        {
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "capturele-autorecord.log"), $"{DateTime.Now:s} {ex}\n");
            // Création refusée sans raison apparente : « Accès contrôlé aux dossiers » de Windows Defender (Images, Documents…).
            var hint = ex is FileNotFoundException or UnauthorizedAccessException
                ? " Windows bloque peut-être l'écriture (Sécurité Windows › Protection contre les virus › Accès contrôlé aux dossiers) : autorisez CaptureLE ou choisissez un autre dossier."
                : "";
            _tray?.ShowBalloonTip(8000, "CaptureLE", "Enregistrement automatique impossible : " + ex.Message + hint, Forms.ToolTipIcon.Error);
            return false;
        }
    }

    void OpenInEditor(PixelBuffer image, string? copy, bool recorded) => Editor.AddCapture(image, copy, recorded);

    /// <summary>Copie de sécurité dans le dossier temporaire (les N dernières), sans bloquer l'affichage.</summary>
    /// <returns>Chemin de la copie (écrite en arrière-plan), ou null si les copies sont désactivées.</returns>
    string? KeepCopy(PixelBuffer image)
    {
        int keep = Settings.AutoSaveCount;
        if (keep <= 0) return null;
        var bitmap = ImageConvert.ToBitmapSource(image); // figé : utilisable hors du thread d'interface
        var path = Path.Combine(AutoSave.DefaultDirectory, AutoSave.FileName(DateTime.Now));
        _ = Task.Run(() =>
        {
            try
            {
                Directory.CreateDirectory(AutoSave.DefaultDirectory);
                using (var s = File.Create(path))
                {
                    var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                    enc.Save(s);
                }
                AutoSave.Prune(AutoSave.DefaultDirectory, keep);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // copie de confort : un échec ne gêne pas la capture
        });
        return path;
    }

    internal void SetAutoSaveCount(int count)
    {
        Settings.AutoSaveCount = count;
        SaveSettings();
        AutoSave.Prune(AutoSave.DefaultDirectory, count);
    }

    void Quit()
    {
        if (_editor != null && !_editor.ConfirmDiscardAll()) return;
        if (_editor != null) _editor.Quitting = true; // déjà confirmé : OnClosing ne redemande pas
        Shutdown();
    }
}
