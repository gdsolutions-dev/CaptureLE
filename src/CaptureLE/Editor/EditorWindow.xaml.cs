using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CaptureLE.Core;
using CoreZoom = CaptureLE.Core.Zoom;

namespace CaptureLE.Editor;

/// <summary>Une capture du bandeau : un fichier du dossier des copies automatiques et/ou une capture en mémoire.
/// L'image d'un fichier n'est chargée qu'à l'ouverture.</summary>
sealed class CaptureItem : INotifyPropertyChanged
{
    const int ThumbHeight = 150;
    CaptureDocument? _doc;

    public CaptureItem(CaptureDocument doc, string? path)
    {
        FilePath = path;
        Attach(doc);
        Refresh(ImageConvert.ToBitmapSource(doc.Base));
    }

    public CaptureItem(string path)
    {
        FilePath = path;
        Thumb = ImageConvert.LoadThumbnail(path, ThumbHeight);
    }

    public string? FilePath { get; }
    /// <summary>Capture enregistrée automatiquement dans le dossier des Préférences (pastille dans le bandeau).</summary>
    public bool AutoRecorded { get; init; }
    /// <summary>Extension du fichier (« JPG »), vide tant que la capture n'est pas enregistrée
    /// ou si c'est une capture automatique standard (PNG dans le dossier temporaire).</summary>
    public string Ext
    {
        get
        {
            if ((_savedAs ?? FilePath) is not { } p) return "";
            var ext = Path.GetExtension(p);
            bool isAuto = ext.Equals(".png", StringComparison.OrdinalIgnoreCase)
                && string.Equals(Path.GetDirectoryName(Path.GetFullPath(p)), Path.GetFullPath(AutoSave.DefaultDirectory).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            return isAuto ? "" : ext.TrimStart('.').ToUpperInvariant();
        }
    }
    string? _savedAs;

    /// <summary>Capture enregistrée via « Enregistrer sous » : affiche l'extension choisie.</summary>
    public void MarkSaved(string path)
    {
        _savedAs = path;
        PropertyChanged?.Invoke(this, new(nameof(Ext)));
        PropertyChanged?.Invoke(this, new(nameof(Tip)));
    }
    /// <summary>Infobulle du bandeau : le chemin complet du fichier (copie automatique et/ou enregistrement).</summary>
    public string Tip
    {
        get
        {
            var lines = new List<string>();
            if (FilePath != null) lines.Add(FilePath);
            if (_savedAs != null && !string.Equals(_savedAs, FilePath, StringComparison.OrdinalIgnoreCase)) lines.Add("Enregistrée : " + _savedAs);
            return lines.Count > 0 ? string.Join("\n", lines) : "Capture en mémoire, pas encore enregistrée";
        }
    }
    /// <summary>Fichiers de cette capture qui existent encore sur le disque.</summary>
    public IEnumerable<string> Files => new[] { FilePath, _savedAs }.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Where(File.Exists);
    public bool IsLoaded => _doc != null;
    public CaptureDocument Document
    {
        get
        {
            if (_doc == null) Attach(new CaptureDocument(ImageConvert.Load(FilePath!)));
            return _doc!;
        }
    }
    public event Action<CaptureItem>? Changed;
    public BitmapSource? Thumb { get; private set; }
    public bool IsDirty => _doc?.IsDirty == true;
    public string DeleteTip => FilePath != null ? "Supprimer (envoyer à la Corbeille)" : "Fermer cette capture";
    /// <summary>Zoom de cette capture ; 0 = pas encore choisi (ajusté à la fenêtre au premier affichage).</summary>
    public double Zoom { get; set; }
    public event PropertyChangedEventHandler? PropertyChanged;

    void Attach(CaptureDocument doc)
    {
        _doc = doc;
        doc.Changed += () => Changed?.Invoke(this);
    }

    public void Refresh(BitmapSource composed)
    {
        Thumb = ImageConvert.Thumbnail(composed, ThumbHeight);
        PropertyChanged?.Invoke(this, new(nameof(Thumb)));
        PropertyChanged?.Invoke(this, new(nameof(IsDirty)));
    }
}

public partial class EditorWindow : Window
{
    readonly ObservableCollection<CaptureItem> _items = [];
    readonly EditorContext _ctx;
    readonly ITool[] _tools;
    readonly List<(ITool Tool, ToggleButton Button)> _toolButtons = [];
    ToggleButton _moreButton = null!;
    ITool _tool = null!; // assigné dans le constructeur
    bool _mouseDown;

    readonly Action _showCapture; // ouvre la fenêtre CaptureLE (la capture se lance de là)
    readonly Action _showPreferences;
    readonly Action _showLibrary; // ouvre la bibliothèque des captures

    internal EditorWindow(AppSettings settings, Action saveSettings, Action showCapture, Action showPreferences, Action showLibrary)
    {
        _showCapture = showCapture;
        _showPreferences = showPreferences;
        _showLibrary = showLibrary;
        InitializeComponent();
        Surface.Background = Checkerboard(8);
        Strip.ItemsSource = _items;
        _ctx = new EditorContext(Overlay, settings, saveSettings);
        _ctx.SetCursor = c => Surface.Cursor = c ?? ToolCursor.For(_tool, VisualTreeHelper.GetDpi(this).DpiScaleX);
        _tools = CreateTools(_ctx);
        _tool = _tools[0];
        // Outils principaux dans la barre, les autres dans le menu « Plus ».
        var more = new ContextMenu();
        foreach (var t in _tools)
        {
            if (t.InMoreMenu)
            {
                var icon = new System.Windows.Shapes.Path { Data = (Geometry)FindResource(t.IconKey), Stroke = Brushes.Black, StrokeThickness = 1.5, Width = 18, Height = 18, Stretch = Stretch.Uniform };
                var item = new MenuItem { Header = t.Name, Icon = icon, Padding = new Thickness(4, 6, 4, 6) };
                item.Click += (_, _) => SetTool(t);
                more.Items.Add(item);
                continue;
            }
            var b = ToolButton(new System.Windows.Shapes.Path { Data = (Geometry)FindResource(t.IconKey) }, t.Name);
            b.Click += (_, _) => SetTool(t);
            _toolButtons.Add((t, b));
            ToolButtons.Children.Add(b);
        }
        _moreButton = ToolButton(new System.Windows.Shapes.Path { Data = Geometry.Parse("M5,9 A1.6,1.6 0 1 1 4.99,9 M12,9 A1.6,1.6 0 1 1 11.99,9 M19,9 A1.6,1.6 0 1 1 18.99,9") }, "Plus");
        _moreButton.ContextMenu = more;
        more.PlacementTarget = _moreButton;
        more.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        _moreButton.Click += (_, _) => { _moreButton.IsChecked = _tool.InMoreMenu; more.IsOpen = true; };
        ToolButtons.Children.Add(_moreButton);
        SetTool(_tools.OfType<BlurTool>().First()); // Flou : l'outil le plus utilisé
        // Le changement d'échelle (fenêtre à cheval sur deux écrans) arrive pendant la mise en page : redessiner
        // les poignées à ce moment modifierait le calque pendant que WPF le parcourt. On attend la fin de la mise en page.
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(ApplyScale, System.Windows.Threading.DispatcherPriority.Loaded);
        // Editor qui reçoit le focus : le bandeau se remet à jour sur le dossier des copies (captures faites entre-temps).
        Activated += (_, _) => SyncWithFolder();
        UpdateCommands();
    }

    /// <summary>Icône au-dessus du nom ; les tracés prennent la couleur du bouton (bleu quand actif).</summary>
    static ToggleButton ToolButton(FrameworkElement icon, string name)
    {
        var b = new ToggleButton { Style = Ui.Style("ToolButton") };
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        if (icon is System.Windows.Shapes.Path path)
        {
            path.Width = path.Height = 22;
            path.Stretch = Stretch.Uniform;
            path.StrokeThickness = 1.6;
            path.StrokeLineJoin = PenLineJoin.Round;
        }
        foreach (var shape in icon is Panel p ? p.Children.OfType<System.Windows.Shapes.Shape>() : [(System.Windows.Shapes.Shape)icon])
            shape.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding(nameof(Foreground)) { Source = b });
        if (icon is Panel panel)
            foreach (var t in panel.Children.OfType<TextBlock>())
                t.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(Foreground)) { Source = b });
        var content = new StackPanel();
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        content.Children.Add(icon);
        content.Children.Add(new TextBlock { Text = name, FontSize = 11.5, Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Center });
        b.Content = content;
        return b;
    }

    static ITool[] CreateTools(EditorContext ctx)
    {
        var blur = new BlurOptionsPanel(ctx);
        var arrow = new ArrowOptionsPanel(ctx);
        var shape = new ShapeOptionsPanel(ctx);
        var highlight = new HighlightOptionsPanel(ctx);
        var text = new TextOptionsPanel(ctx);
        var magnify = new MagnifyOptionsPanel(ctx);
        var spotlight = new SpotlightOptionsPanel(ctx);
        var pen = new PenOptionsPanel(ctx);
        var eraser = new EraserOptionsPanel(ctx);
        var callout = new CalloutOptionsPanel(ctx);
        var stamp = new StampOptionsPanel(ctx);
        var step = new StepTool(ctx);
        // L'outil Sélection affiche les réglages de l'objet sélectionné (mêmes panneaux que les outils).
        FrameworkElement? PanelFor(IEditorObject? o) => o switch
        {
            BlurObject => blur,
            ArrowObject => arrow,
            ShapeObject => shape,
            HighlightObject => highlight,
            TextObject => text,
            MagnifyObject => magnify,
            SpotlightObject => spotlight,
            PenObject => pen,
            EraserObject => eraser,
            CalloutObject => callout,
            StampObject => stamp,
            StepObject => step.Options,
            _ => null,
        };
        return [new SelectTool(ctx, PanelFor), new ZoneTool(ctx), new ArrowTool(ctx, arrow), new TextTool(ctx, text), new CalloutTool(ctx, callout), new ShapeTool(ctx, shape), new HighlightTool(ctx, highlight),
                new BlurTool(ctx, blur), new FillTool(ctx), step,
                new MagnifyTool(ctx, magnify), new SpotlightTool(ctx, spotlight), new FreehandTool(ctx, pen, eraser: false), new FreehandTool(ctx, eraser, eraser: true),
                new StampTool(ctx, stamp), new PixelMoveTool(ctx),
                new CropTool(ctx), new CutOutTool(ctx), new ImageTool(ctx), new EffectsTool(ctx),
                new GrabTextTool(ctx), new RedactTool(ctx), new SimplifyTool(ctx)];
    }

    CaptureItem? Current => Strip.SelectedItem as CaptureItem;

    /// <param name="path">Copie automatique de cette capture dans le dossier temporaire, si activée.</param>
    internal void AddCapture(PixelBuffer image, string? path, bool autoRecorded = false) => AddDocument(new CaptureDocument(image), path, autoRecorded);

    internal void AddDocument(CaptureDocument doc, string? path, bool autoRecorded = false)
    {
        // Écrasement automatique : le même fichier revient, l'ancienne vignette est remplacée.
        if (path != null) foreach (var old in _items.Where(i => string.Equals(i.FilePath, path, StringComparison.OrdinalIgnoreCase)).ToList()) _items.Remove(old);
        var item = new CaptureItem(doc, path) { AutoRecorded = autoRecorded };
        item.Changed += OnDocumentChanged;
        _items.Insert(0, item);
        Strip.SelectedItem = item;
        Strip.ScrollIntoView(item);
        ShowAndActivate();
    }

    bool _syncing;

    /// <summary>Aligne le bandeau sur le dossier des copies, la plus récente à gauche. Les captures ouvertes restent
    /// même si leur fichier a disparu (retouches en cours) ; les captures sans fichier restent en tête.</summary>
    void SyncWithFolder()
    {
        if (_ctx.Settings.AutoSaveCount <= 0) return;
        var byPath = _items.Where(i => i.FilePath != null).ToDictionary(i => i.FilePath!, StringComparer.OrdinalIgnoreCase);
        var wanted = new List<CaptureItem>(_items.Where(i => i.FilePath == null));
        var files = AutoSave.List(AutoSave.DefaultDirectory);
        foreach (var path in files)
        {
            if (!byPath.TryGetValue(path, out var item))
            {
                try { item = new CaptureItem(path); }
                catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException) { continue; } // illisible ou en cours d'écriture
                item.Changed += OnDocumentChanged;
            }
            wanted.Add(item);
        }
        // Ouvertes mais absentes du dossier (copie pas encore écrite, ou retirée par la limite) : gardées à leur place.
        foreach (var kept in _items.Where(i => i.FilePath != null && i.IsLoaded && !files.Contains(i.FilePath, StringComparer.OrdinalIgnoreCase)))
            wanted.Insert(Math.Min(_items.IndexOf(kept), wanted.Count), kept);
        if (wanted.SequenceEqual(_items)) return;
        var selected = Current;
        _syncing = true;
        _items.Clear();
        foreach (var i in wanted) _items.Add(i);
        _syncing = false;
        Strip.SelectedItem = selected != null && wanted.Contains(selected) ? selected : null;
        if (Strip.SelectedItem != selected) OnStripSelection();
    }

    internal void ShowAndActivate()
    {
        SyncWithFolder();
        if (Current is null && _items.Count > 0) Strip.SelectedIndex = 0; // à l'ouverture : la dernière capture
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>Demande confirmation si des captures modifiées seraient perdues. true = on peut tout fermer.</summary>
    internal bool ConfirmDiscardAll()
    {
        int dirty = _items.Count(i => i.IsDirty);
        if (dirty == 0) return true;
        var text = dirty == 1
            ? "Une capture a été modifiée et n'a pas été copiée ni enregistrée. Fermer quand même ?"
            : $"{dirty} captures ont été modifiées et n'ont pas été copiées ni enregistrées. Fermer quand même ?";
        return AppDialog.Show(this, text, "CaptureLE", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
    }

    internal bool Quitting { get; set; }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (Quitting) return;
        e.Cancel = true; // l'Editor se masque seulement : captures et retouches restent jusqu'à la sortie de l'app
        Hide();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox) return; // saisie d'un texte : les touches (Suppr, Ctrl+C, Ctrl+Z…) vont au texte
        bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        if (e.Key == Key.Delete && Keyboard.FocusedElement is ListBoxItem && Strip.SelectedItems.Count > 1) DeleteItems(SelectedItems());
        else if (ctrl && e.Key == Key.C && Strip.SelectedItems.Count > 1) CopyFiles();
        else if (ctrl && e.Key == Key.C) Copy();
        else if (ctrl && e.Key == Key.S) Save();
        else if (ctrl && e.Key == Key.O) OpenProject();
        else if (ctrl && e.Key is Key.Add or Key.OemPlus) SetZoom(CoreZoom.In(CurrentZoom));
        else if (ctrl && e.Key is Key.Subtract or Key.OemMinus) SetZoom(CoreZoom.Out(CurrentZoom));
        else if (ctrl && e.Key is Key.D0 or Key.NumPad0) SetZoom(1);
        else if (ctrl && e.Key == Key.Z) Current?.Document.Undo();
        else if (ctrl && e.Key == Key.Y) Current?.Document.Redo();
        else if (e.Key == Key.Delete) _tool.OnKey(Key.Delete);
        else if (e.Key == Key.Escape) _tool.OnKey(Key.Escape);
        else return;
        e.Handled = true;
    }

    void SetTool(ITool t)
    {
        _tool.Deactivate();
        _tool = t;
        foreach (var (tool, button) in _toolButtons) button.IsChecked = tool == t;
        _moreButton.IsChecked = t.InMoreMenu;
        _moreButton.ToolTip = t.InMoreMenu ? $"Plus d'outils (actif : {t.Name})" : "Plus d'outils";
        OptionsHost.Content = t.Options;
        ToolTitle.Text = t.Name;
        Surface.Cursor = ToolCursor.For(t, VisualTreeHelper.GetDpi(this).DpiScaleX);
    }

    void Strip_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncing) OnStripSelection();
    }

    void OnStripSelection()
    {
        _tool.Deactivate();
        if (Current is { IsLoaded: false } toLoad)
        {
            try { _ = toLoad.Document; }
            catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException)
            {
                AppDialog.Show(this, "Impossible d'ouvrir cette image : " + ex.Message, "CaptureLE", MessageBoxButton.OK, MessageBoxImage.Warning);
                _items.Remove(toLoad);
                return;
            }
        }
        _ctx.Document = Current?.Document;
        _ctx.Selected = null;
        Render();
    }

    void OnDocumentChanged(CaptureItem item)
    {
        if (item == Current) Render();
        else item.Refresh(ImageConvert.ToBitmapSource(item.Document.Compose()));
    }

    void Render()
    {
        if (Current is not { } item)
        {
            View.Source = null;
            _ctx.ValidateSelection();
            UpdateCommands();
            return;
        }
        var composed = ImageConvert.ToBitmapSource(item.Document.Compose());
        View.Source = composed;
        Overlay.Width = composed.PixelWidth;
        Overlay.Height = composed.PixelHeight;
        item.Refresh(composed);
        EnsureZoom(item);
        ApplyScale();
        _ctx.ValidateSelection();
        UpdateCommands();
    }

    double CurrentZoom => Current is { Zoom: > 0 } c ? c.Zoom : 1;

    // À 100 %, 1 pixel de capture = 1 pixel écran, quelle que soit la mise à l'échelle Windows.
    void ApplyScale()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        Surface.Cursor = ToolCursor.For(_tool, dpi.DpiScaleX); // taille du curseur suit l'échelle de l'écran
        double z = CurrentZoom;
        SurfaceScale.ScaleX = z / dpi.DpiScaleX;
        SurfaceScale.ScaleY = z / dpi.DpiScaleY;
        // Pixels nets en zoom avant, lissés en zoom arrière.
        RenderOptions.SetBitmapScalingMode(View, z >= 1 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        _ctx.PixelSize = 1 / z; // contours et poignées gardent la même taille à l'écran
        _ctx.DrawSelection();
        DrawCanvasHandles();
        ZoomLabel.Content = $"{Math.Round(z * 100)} %";
    }

    /// <summary>Change le zoom en gardant fixe le point de l'image sous <paramref name="anchor"/> (coordonnées de la zone visible ; centre par défaut).</summary>
    void SetZoom(double zoom, Point? anchor = null)
    {
        if (Current is not { } item) return;
        var a = anchor ?? new Point(Scroller.ViewportWidth / 2, Scroller.ViewportHeight / 2);
        var imagePoint = Scroller.TranslatePoint(a, Surface);
        item.Zoom = CoreZoom.Clamp(zoom);
        ApplyScale();
        Scroller.UpdateLayout();
        var moved = Surface.TranslatePoint(imagePoint, Scroller);
        Scroller.ScrollToHorizontalOffset(Scroller.HorizontalOffset + moved.X - a.X);
        Scroller.ScrollToVerticalOffset(Scroller.VerticalOffset + moved.Y - a.Y);
    }

    double FitZoom()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var b = Current!.Document.Base;
        const double margin = 48; // marge autour de l'image (Surface.Margin × 2)
        return CoreZoom.Fit(b.Width, b.Height, (Scroller.ActualWidth - margin) * dpi.DpiScaleX, (Scroller.ActualHeight - margin) * dpi.DpiScaleY);
    }

    /// <summary>Première fois qu'une capture s'affiche : ajustée à la fenêtre si elle est plus grande, sinon 100 %.</summary>
    void EnsureZoom(CaptureItem item)
    {
        if (item.Zoom > 0) return;
        if (Scroller.ActualWidth > 0) { item.Zoom = FitZoom(); return; }
        // Fenêtre pas encore affichée : on ajuste dès que la mise en page est connue.
        Dispatcher.InvokeAsync(() => { if (item == Current && item.Zoom == 0 && Scroller.ActualWidth > 0) { item.Zoom = FitZoom(); ApplyScale(); } },
            System.Windows.Threading.DispatcherPriority.Loaded);
    }

    // Molette sur le bandeau : défilement horizontal (la barre verticale est désactivée).
    void Strip_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var sv = FindScrollViewer(Strip);
        if (sv == null) return;
        sv.ScrollToHorizontalOffset(Math.Max(0, sv.HorizontalOffset - e.Delta / 120.0 * 48));
        e.Handled = true;
    }

    static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is ScrollViewer sv) return sv;
            var found = FindScrollViewer(child);
            if (found != null) return found;
        }
        return null;
    }

    void Scroller_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        SetZoom(e.Delta > 0 ? CoreZoom.In(CurrentZoom) : CoreZoom.Out(CurrentZoom), e.GetPosition(Scroller));
        e.Handled = true;
    }

    void ZoomIn_Click(object sender, RoutedEventArgs e) => SetZoom(CoreZoom.In(CurrentZoom));
    void ZoomOut_Click(object sender, RoutedEventArgs e) => SetZoom(CoreZoom.Out(CurrentZoom));
    void Zoom100_Click(object sender, RoutedEventArgs e) => SetZoom(1);
    void ZoomFit_Click(object sender, RoutedEventArgs e) { if (Current != null) SetZoom(FitZoom()); }

    void UpdateCommands()
    {
        var doc = Current?.Document;
        UndoButton.IsEnabled = doc?.CanUndo == true;
        RedoButton.IsEnabled = doc?.CanRedo == true;
        CopyButton.IsEnabled = doc != null;
        VideoButton.IsEnabled = doc != null;
        SaveButton.IsEnabled = doc != null;
    }

    void Save()
    {
        CommitText();
        if (Current is not { } item) return;
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "PNG (*.png)|*.png|JPEG (*.jpg)|*.jpg|Projet CaptureLE, objets modifiables (*.capturele)|*.capturele",
            FilterIndex = _ctx.Settings.LastSaveFormat,
            FileName = $"Capture_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}" + (_ctx.Settings.LastSaveFormat switch { 2 => ".jpg", 3 => ProjectFile.Extension, _ => ".png" }),
            InitialDirectory = System.IO.Directory.Exists(_ctx.Settings.LastSaveFolder)
                ? _ctx.Settings.LastSaveFolder
                : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        if (dlg.ShowDialog(this) != true) return;
        _ctx.Settings.LastSaveFolder = System.IO.Path.GetDirectoryName(dlg.FileName);
        _ctx.Settings.LastSaveFormat = dlg.FilterIndex;
        _ctx.SaveSettings();
        try
        {
            using (var s = System.IO.File.Create(dlg.FileName))
            {
                var ext = System.IO.Path.GetExtension(dlg.FileName).ToLowerInvariant();
                if (ext == ProjectFile.Extension) ProjectFile.Save(item.Document, s);
                else if (ext is ".jpg" or ".jpeg") ImageConvert.SaveJpg(item.Document.Export(), s);
                else ImageConvert.SavePng(item.Document.Export(), s);
            }
            item.Document.MarkClean();
            item.MarkSaved(dlg.FileName);
            item.Refresh((BitmapSource)View.Source);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            AppDialog.Show(this, "Enregistrement impossible : " + ex.Message, "CaptureLE", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    void Save_Click(object sender, RoutedEventArgs e) => Save();
    void Open_Click(object sender, RoutedEventArgs e) => OpenProject();

    void OpenProject()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Projet CaptureLE (*.capturele)|*.capturele",
            InitialDirectory = System.IO.Directory.Exists(_ctx.Settings.LastSaveFolder) ? _ctx.Settings.LastSaveFolder : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        if (dlg.ShowDialog(this) == true) OpenFile(dlg.FileName);
    }

    /// <summary>Projet .capturele ou image (double-clic, « Ouvrir avec ») : ajoutée au bandeau, sans fichier d'origine (Enregistrer demande où écrire).</summary>
    internal void OpenFile(string path)
    {
        try
        {
            if (path.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase))
            {
                using var s = System.IO.File.OpenRead(path);
                AddDocument(ProjectFile.Load(s), null);
            }
            else AddDocument(new CaptureDocument(ImageConvert.Load(path)), null);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or FileFormatException)
        {
            AppDialog.Show(this, "Ouverture impossible : " + ex.Message, "CaptureLE", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Un texte en cours de saisie fait partie de ce qu'on copie ou enregistre.</summary>
    void CommitText()
    {
        _tools.OfType<TextTool>().First().Commit();
        _tools.OfType<CalloutTool>().First().Commit();
    }

    void Copy()
    {
        CommitText();
        if (Current is not { } item) return;
        try { ClipboardService.SetImage(item.Document.Export()); }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            AppDialog.Show(this, "Le presse-papiers est occupé par une autre application, réessayez.\n" + ex.Message, "CaptureLE", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        item.Document.MarkClean();
        item.Refresh((BitmapSource)View.Source);
    }

    void Copy_Click(object sender, RoutedEventArgs e) => Copy();
    void Capture_Click(object sender, RoutedEventArgs e) => _showCapture();

    void Library_Click(object sender, RoutedEventArgs e) => _showLibrary();

    /// <summary>Une vidéo avec les images d'un dossier (enregistrement automatique par défaut), de la plus ancienne à la plus récente.</summary>
    void Video_Click(object sender, RoutedEventArgs e)
    {
        new Video.VideoWindow(_ctx.Settings, _ctx.SaveSettings, _showPreferences) { Owner = this }.Show(); // non modale : les Préférences (clé API) restent accessibles
    }
    void Undo_Click(object sender, RoutedEventArgs e) { CommitText(); Current?.Document.Undo(); }
    void Redo_Click(object sender, RoutedEventArgs e) { CommitText(); Current?.Document.Redo(); }

    List<CaptureItem> SelectedItems() => [.. Strip.SelectedItems.OfType<CaptureItem>()];

    /// <summary>Clic droit sur une vignette hors sélection : elle devient la sélection, comme dans l'Explorateur.</summary>
    void Strip_RightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(Strip, d) is ListBoxItem { IsSelected: false } li)
            Strip.SelectedItem = li.DataContext;
    }

    void StripCopyFiles_Click(object sender, RoutedEventArgs e) => CopyFiles();

    void StripCopyPaths_Click(object sender, RoutedEventArgs e)
    {
        var paths = SelectedItems().SelectMany(i => i.Files.Take(1)).ToList();
        if (paths.Count > 0) ClipboardService.SetText(string.Join(Environment.NewLine, paths));
    }

    void StripDelete_Click(object sender, RoutedEventArgs e) => DeleteItems(SelectedItems());

    void StripOpenInExplorer_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedItems().SelectMany(i => i.Files.Take(1)).FirstOrDefault() is { } path)
            System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\"");
        else
            AppDialog.Show(this, "Cette capture n'a pas encore de fichier : enregistrez-la d'abord (Ctrl+S).", "CaptureLE", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // Glisser depuis le bandeau vers l'Explorateur, un mail, un bureau… : les fichiers enregistrés des captures sélectionnées.
    Point _dragStart;
    bool _dragArmed;

    void Strip_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(Strip);
        _dragArmed = e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(Strip, d) is ListBoxItem;
    }

    void Strip_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragArmed || e.LeftButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(Strip);
        if (Math.Abs(p.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(p.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _dragArmed = false;
        var files = SelectedItems().SelectMany(i => i.Files.Take(1)).ToArray();
        if (files.Length == 0) return; // rien à glisser : capture pas encore enregistrée
        DragDrop.DoDragDrop(Strip, new DataObject(DataFormats.FileDrop, files), DragDropEffects.Copy);
    }

    /// <summary>Copie les fichiers des captures sélectionnées (collables dans l'Explorateur, un mail…). Celles sans fichier sont ignorées.</summary>
    void CopyFiles()
    {
        var items = SelectedItems();
        var files = items.SelectMany(i => i.Files.Take(1)).ToList();
        if (files.Count == 0)
        {
            AppDialog.Show(this, "Aucune capture sélectionnée n'a de fichier : enregistrez-la d'abord (Ctrl+S).", "CaptureLE", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        try { ClipboardService.SetFiles(files); }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            AppDialog.Show(this, "Le presse-papiers est occupé par une autre application, réessayez.\n" + ex.Message, "CaptureLE", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (files.Count < items.Count) AppDialog.Show(this, $"{files.Count} fichier(s) copié(s) ; {items.Count - files.Count} capture(s) sans fichier ignorée(s).", "CaptureLE", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    /// <summary>✕ d'une vignette : le fichier part à la Corbeille (récupérable) ; une capture sans fichier est simplement fermée.</summary>
    void CloseItem_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is CaptureItem item) DeleteItems([item]);
    }

    void DeleteItems(List<CaptureItem> items)
    {
        if (items.Count == 0) return;
        int dirty = items.Count(i => i.IsDirty);
        string? ask = items.Count > 1
            ? $"Supprimer ces {items.Count} captures (fichiers envoyés à la Corbeille)" + (dirty > 0 ? $", dont {dirty} modifiée(s) et pas encore copiée(s) ni enregistrée(s) ?" : " ?")
            : dirty > 0 ? "Cette capture a été modifiée et n'a pas été copiée ni enregistrée. La supprimer quand même ?" : null;
        if (ask != null && AppDialog.Show(this, ask, "CaptureLE", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        int index = items.Min(i => _items.IndexOf(i));
        bool wasCurrent = items.Contains(Current!);
        foreach (var item in items)
        {
            if (item.FilePath != null && File.Exists(item.FilePath))
            {
                try
                {
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(item.FilePath,
                        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
                {
                    AppDialog.Show(this, "Suppression impossible : " + ex.Message, "CaptureLE", MessageBoxButton.OK, MessageBoxImage.Warning);
                    continue; // celle-là reste dans le bandeau, on poursuit avec les autres
                }
            }
            _items.Remove(item);
        }
        if (wasCurrent && _items.Count > 0) Strip.SelectedIndex = Math.Min(index, _items.Count - 1);
    }

    PointI ToPixel(MouseEventArgs e)
    {
        var p = e.GetPosition(Surface);
        return new PointI((int)Math.Floor(p.X), (int)Math.Floor(p.Y));
    }

    void Surface_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (Current is null) return;
        if (Keyboard.FocusedElement is ListBoxItem) Surface.Focus(); // Suppr agit alors sur l'objet sélectionné, pas sur les captures du bandeau
        // Double-clic sur un texte avec l'outil Sélection : on le modifie.
        if (e.ClickCount == 2 && _tool is SelectTool && _ctx.Selected is TextObject t)
        {
            var textTool = _tools.OfType<TextTool>().First();
            SetTool(textTool);
            textTool.Edit(t);
            return;
        }
        if (e.ClickCount == 2 && _tool is SelectTool && _ctx.Selected is CalloutObject c)
        {
            var calloutTool = _tools.OfType<CalloutTool>().First();
            SetTool(calloutTool);
            calloutTool.Edit(c);
            return;
        }
        _mouseDown = true;
        Surface.CaptureMouse();
        if (e.OriginalSource is System.Windows.Shapes.Rectangle { Tag: ValueTuple<int, int> side }) { _canvasDrag = side; return; }
        _tool.OnMouseDown(ToPixel(e));
    }

    void Surface_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_mouseDown) { if (Current != null) _tool.OnHover(ToPixel(e)); return; }
        if (_canvasDrag is { } side) _ctx.ShowPreview(CanvasRect(side, ToPixel(e)));
        else _tool.OnMouseMove(ToPixel(e));
    }

    void Surface_MouseLeave(object sender, MouseEventArgs e)
    {
        if (!_mouseDown) _tool.OnHover(null);
    }

    void Surface_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_mouseDown) return;
        _mouseDown = false;
        Surface.ReleaseMouseCapture();
        if (_canvasDrag is { } side)
        {
            _canvasDrag = null;
            _ctx.ShowPreview(null);
            Current?.Document.SetCanvas(CanvasRect(side, ToPixel(e)));
            return;
        }
        _tool.OnMouseUp(ToPixel(e));
    }

    // Poignées autour du canevas, comme dans Snagit : tirées vers l'intérieur elles recadrent, vers l'extérieur elles
    // agrandissent le canevas (transparent). Les objets restent modifiables.
    readonly List<System.Windows.Shapes.Rectangle> _canvasHandles = [];
    (int X, int Y)? _canvasDrag; // côtés tirés : -1 gauche / haut, 1 droite / bas, 0 aucun

    void DrawCanvasHandles()
    {
        foreach (var h in _canvasHandles) Overlay.Children.Remove(h);
        _canvasHandles.Clear();
        if (Current is not { } item) return;
        var b = item.Document.Base;
        double s = 8 * _ctx.PixelSize, gap = 3 * _ctx.PixelSize;
        double Pos(int side, int length) => side < 0 ? -s - gap : side > 0 ? length + gap : (length - s) / 2;
        foreach (var (x, y) in new[] { (-1, -1), (0, -1), (1, -1), (-1, 0), (1, 0), (-1, 1), (0, 1), (1, 1) })
        {
            var h = new System.Windows.Shapes.Rectangle
            {
                Width = s, Height = s, Fill = Brushes.White, Stroke = Brushes.DimGray, StrokeThickness = _ctx.PixelSize, Tag = (x, y),
                Cursor = x * y > 0 ? Cursors.SizeNWSE : x * y < 0 ? Cursors.SizeNESW : x == 0 ? Cursors.SizeNS : Cursors.SizeWE,
                ToolTip = "Glisser pour recadrer ou agrandir le canevas",
            };
            Canvas.SetLeft(h, Pos(x, b.Width));
            Canvas.SetTop(h, Pos(y, b.Height));
            _canvasHandles.Add(h);
            Overlay.Children.Add(h);
        }
    }

    /// <summary>Canevas demandé en tirant la poignée <paramref name="side"/> jusqu'à <paramref name="p"/> (au moins 1 px).</summary>
    RectI CanvasRect((int X, int Y) side, PointI p)
    {
        var b = Current!.Document.Base.Bounds;
        int l = side.X < 0 ? Math.Min(p.X, b.Right - 1) : b.X, r = side.X > 0 ? Math.Max(p.X, b.X + 1) : b.Right;
        int t = side.Y < 0 ? Math.Min(p.Y, b.Bottom - 1) : b.Y, d = side.Y > 0 ? Math.Max(p.Y, b.Y + 1) : b.Bottom;
        return new RectI(l, t, r - l, d - t);
    }

    internal static Brush Checkerboard(double cell)
    {
        var dark = new GeometryDrawing(new SolidColorBrush(Color.FromRgb(204, 204, 204)), null,
            new GeometryGroup { Children = { new RectangleGeometry(new Rect(0, 0, cell, cell)), new RectangleGeometry(new Rect(cell, cell, cell, cell)) } });
        var light = new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0, 0, cell * 2, cell * 2)));
        var brush = new DrawingBrush(new DrawingGroup { Children = { light, dark } })
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, cell * 2, cell * 2),
            ViewportUnits = BrushMappingMode.Absolute,
        };
        brush.Freeze();
        return brush;
    }
}
