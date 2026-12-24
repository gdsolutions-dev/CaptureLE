using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CaptureLE.Core;

namespace CaptureLE.Video;

/// <summary>Un plan dans la liste : la capture, sa légende, sa durée, son zoom éventuel.</summary>
sealed class SceneRow(int image, BitmapSource thumb, Scene scene) : INotifyPropertyChanged
{
    public int Image { get; } = image;
    public BitmapSource Thumb { get; } = thumb;
    public string Caption { get; set; } = scene.Caption;
    public double Seconds { get; set; } = scene.Seconds;
    public RectD? Focus { get; private set; } = scene.Focus;
    public string Label => $"Capture {Image + 1}" + (Focus != null ? " · zoom" : "");
    public Visibility ZoomVisibility => Focus != null ? Visibility.Visible : Visibility.Collapsed;
    public event PropertyChangedEventHandler? PropertyChanged;

    public string SecondsText
    {
        get => Seconds.ToString("0.#", CultureInfo.CurrentCulture);
        set
        {
            if (double.TryParse(value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var s)) Seconds = Math.Clamp(s, 0.5, 60);
            PropertyChanged?.Invoke(this, new(nameof(SecondsText))); // remet la valeur corrigée (ou l'ancienne si illisible)
        }
    }

    public void ClearFocus()
    {
        Focus = null;
        PropertyChanged?.Invoke(this, new(nameof(Label)));
        PropertyChanged?.Invoke(this, new(nameof(ZoomVisibility)));
    }

    public Scene ToScene() => new() { Image = Image, Seconds = Seconds, Caption = Caption.Trim(), Focus = Focus };
}

/// <summary>Crée une vidéo (MP4 ou GIF) à partir des captures de l'Editor : un plan par capture, légendes, zoom, fondus.
/// Le plan peut être écrit à la main ou proposé par l'IA du client (clé API des Préférences).</summary>
public partial class VideoWindow : Window
{
    const int MaxAiImages = 12, AiImageEdge = 1280;
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(120) };

    readonly AppSettings _settings;
    readonly Action _saveSettings, _showPreferences;
    const int MaxImages = 100;
    List<BitmapSource> _images = [];
    readonly System.Collections.ObjectModel.ObservableCollection<SceneRow> _rows = [];
    CancellationTokenSource? _cts;

    /// <summary>Les images viennent du dossier des Préférences (enregistrement automatique par défaut), de la plus ancienne à la plus récente.</summary>
    internal VideoWindow(AppSettings settings, Action saveSettings, Action showPreferences)
    {
        _settings = settings;
        _saveSettings = saveSettings;
        _showPreferences = showPreferences;
        InitializeComponent();
        SceneList.ItemsSource = _rows;
        LoadFolder(settings.EffectiveVideoFolder);
        (settings.VideoFormat == 1 ? GifRadio : Mp4Radio).IsChecked = true;
        (settings.VideoHeight == 720 ? Hd720Radio : Hd1080Radio).IsChecked = true;
        (settings.VideoEngine switch { 1 => FfmpegRadio, 2 => WindowsRadio, _ => AutoRadio }).IsChecked = true;
        RefreshAiStatus();
        Activated += (_, _) => RefreshAiStatus(); // retour des Préférences : clé ou fournisseur changé
        Closing += (_, e) =>
        {
            if (_cts != null) { e.Cancel = true; return; } // export en cours : Annuler d'abord
            _settings.VideoFormat = GifRadio.IsChecked == true ? 1 : 0;
            _settings.VideoHeight = Hd720Radio.IsChecked == true ? 720 : 1080;
            _settings.VideoEngine = FfmpegRadio.IsChecked == true ? 1 : WindowsRadio.IsChecked == true ? 2 : 0;
            _saveSettings();
        };
    }

    void LoadFolder(string folder)
    {
        FolderText.Text = folder;
        var files = Directory.Exists(folder)
            ? Directory.GetFiles(folder, "*.png").OrderByDescending(File.GetLastWriteTimeUtc).Take(MaxImages).Reverse().ToList()
            : [];
        _images = [];
        _rows.Clear();
        foreach (var f in files)
        {
            try
            {
                var img = BitmapFrame.Create(new Uri(f), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                img.Freeze();
                _rows.Add(new SceneRow(_images.Count, ImageConvert.Thumbnail(img, 144), new Scene()));
                _images.Add(img);
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or FileFormatException or UnauthorizedAccessException) { } // illisible : ignorée
        }
        ExportStatus.Text = _images.Count == 0 ? "Aucune image .png dans ce dossier."
            : files.Count == MaxImages ? $"Les {MaxImages} images les plus récentes du dossier." : "";
    }

    void Folder_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = FolderText.Text };
        if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        _settings.VideoFolder = dlg.SelectedPath;
        _saveSettings();
        LoadFolder(dlg.SelectedPath);
    }

    void RefreshAiStatus()
    {
        var p = _settings.AiProvider;
        AiStatus.Text = _settings.AiKey(p).Length == 0
            ? $"Pas de clé API {AiClient.ProviderName(p)} : renseignez-la dans Préférences › IA et vidéo, ou composez le plan à la main ci-dessous."
            : $"IA : {AiClient.ProviderName(p)}, modèle {_settings.AiModel(p)}. Les captures sont envoyées au fournisseur pour écrire le plan.";
    }

    SceneRow RowOf(object sender) => (SceneRow)((FrameworkElement)sender).DataContext;

    /// <summary>Image en grand dans une fenêtre ; un clic, Échap ou la perte du focus la ferme.</summary>
    void Thumb_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var img = new Image { Source = _images[RowOf(sender).Image], Stretch = Stretch.Uniform, Margin = new Thickness(8) };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        var w = new Window
        {
            Owner = this, Content = img, Background = (Brush)FindResource("AppBackgroundBrush"), WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = Math.Max(480, ActualWidth * 0.9), Height = Math.Max(360, ActualHeight * 0.9), ShowInTaskbar = false, Title = "Aperçu",
        };
        w.MouseLeftButtonUp += (_, _) => w.Close();
        w.KeyDown += (_, k) => { if (k.Key == System.Windows.Input.Key.Escape) w.Close(); };
        w.Deactivated += (_, _) => w.Close();
        w.Show();
        e.Handled = true;
    }

    void Up_Click(object sender, RoutedEventArgs e)
    {
        int i = _rows.IndexOf(RowOf(sender));
        if (i > 0) _rows.Move(i, i - 1);
    }

    void Down_Click(object sender, RoutedEventArgs e)
    {
        int i = _rows.IndexOf(RowOf(sender));
        if (i < _rows.Count - 1) _rows.Move(i, i + 1);
    }

    void Remove_Click(object sender, RoutedEventArgs e) => _rows.Remove(RowOf(sender));
    void ClearZoom_Click(object sender, RoutedEventArgs e) => RowOf(sender).ClearFocus();

    // --- IA ---

    async void Ai_Click(object sender, RoutedEventArgs e)
    {
        var provider = _settings.AiProvider;
        var key = _settings.AiKey(provider);
        if (key.Length == 0) { _showPreferences(); return; }
        if (_images.Count == 0) return;
        AiButton.IsEnabled = false;
        AiStatus.Text = "L'IA écrit le plan…";
        try
        {
            int count = Math.Min(_images.Count, MaxAiImages);
            var jpegs = _images.Take(count).Select(i => ToJpeg(i, AiImageEdge)).ToList();
            var client = new AiClient(Http, provider, key, _settings.AiModel(provider));
            var text = await client.CompleteJsonAsync(StoryboardPrompt.Build(GoalBox.Text, count), jpegs);
            var scenes = StoryboardJson.Parse(text, count);
            _rows.Clear();
            foreach (var s in scenes) _rows.Add(new SceneRow(s.Image, ImageConvert.Thumbnail(_images[s.Image], 144), s));
            AiStatus.Text = $"Plan de {scenes.Count} plan(s) proposé par l'IA : ajustez les légendes, durées et zooms avant de créer la vidéo.";
        }
        catch (Exception ex) when (ex is AiException or FormatException or TaskCanceledException)
        {
            AiStatus.Text = ex is TaskCanceledException ? "L'IA n'a pas répondu à temps." : ex.Message;
        }
        finally { AiButton.IsEnabled = true; }
    }

    /// <summary>JPEG réduit : assez net pour lire une interface, léger à envoyer.</summary>
    static byte[] ToJpeg(BitmapSource img, int maxEdge)
    {
        double k = Math.Min(1, maxEdge / (double)Math.Max(img.PixelWidth, img.PixelHeight));
        BitmapSource src = k < 1 ? new TransformedBitmap(img, new ScaleTransform(k, k)) : img;
        var enc = new JpegBitmapEncoder { QualityLevel = 80 };
        enc.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(src, PixelFormats.Bgr32, null, 0)));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    // --- Export ---

    void Cancel_Click(object sender, RoutedEventArgs e) => _cts?.Cancel();

    async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (_rows.Count == 0) { ExportStatus.Text = "Aucun plan : gardez au moins une capture."; return; }
        bool gif = GifRadio.IsChecked == true;
        var ffmpeg = FfmpegExporter.Find(_settings.FfmpegPath);
        bool useFfmpeg = FfmpegRadio.IsChecked == true || (AutoRadio.IsChecked == true && ffmpeg != null) || gif;
        if (useFfmpeg && ffmpeg == null)
        {
            ExportStatus.Text = gif
                ? "Le GIF demande ffmpeg : installez-le (winget install ffmpeg) ou indiquez son chemin dans Préférences › IA et vidéo."
                : "ffmpeg est introuvable : choisissez le moteur Windows, ou indiquez son chemin dans Préférences › IA et vidéo.";
            return;
        }
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = gif ? "GIF animé (*.gif)|*.gif" : "Vidéo MP4 (*.mp4)|*.mp4",
            FileName = $"Video_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}" + (gif ? ".gif" : ".mp4"),
            InitialDirectory = Directory.Exists(_settings.LastSaveFolder) ? _settings.LastSaveFolder : Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
        };
        if (dlg.ShowDialog(this) != true) return;
        _settings.LastSaveFolder = Path.GetDirectoryName(dlg.FileName);

        var sb = new Storyboard { Height = Hd720Radio.IsChecked == true ? 720 : 1080, Scenes = [.. _rows.Select(r => r.ToScene())] };
        var renderer = new StoryboardRenderer(sb, _images);
        PixelBuffer? reused = useFfmpeg ? new PixelBuffer(sb.Width, sb.Height) : null; // ffmpeg lit chaque image avant la suivante
        Func<FrameSpec, PixelBuffer> render = spec => Dispatcher.Invoke(() => renderer.Render(spec, reused));
        var progress = new Progress<double>(p => { Progress.Value = p; ExportStatus.Text = $"Création de la vidéo… {p:P0}"; });

        _cts = new CancellationTokenSource();
        SetBusy(true);
        try
        {
            var ct = _cts.Token;
            await Task.Run(() => useFfmpeg
                ? FfmpegExporter.ExportAsync(ffmpeg!, sb, render, dlg.FileName, gif, progress, ct)
                : NativeMp4Exporter.ExportAsync(sb, render, dlg.FileName, progress, ct), ct);
            ExportStatus.Text = "Enregistré : " + dlg.FileName;
            if (AppDialog.Show(this, "Vidéo créée.\nL'ouvrir maintenant ?", "CaptureLE", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
        }
        catch (OperationCanceledException) { ExportStatus.Text = "Création annulée."; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            ExportStatus.Text = "Échec : " + ex.Message;
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            SetBusy(false);
        }
    }

    void SetBusy(bool busy)
    {
        ExportButton.IsEnabled = AiButton.IsEnabled = SceneList.IsEnabled = !busy;
        CancelButton.Visibility = Progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        Progress.Value = 0;
    }
}
