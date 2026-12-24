using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CaptureLE.Core;

namespace CaptureLE;

/// <summary>Bibliothèque : les captures du dossier de stockage, en vignettes, les plus récentes d'abord.</summary>
public partial class LibraryWindow : Window
{
    List<string> _all = [];

    public LibraryWindow()
    {
        InitializeComponent();
        // Fermer = masquer : la fenêtre se réaffiche ensuite depuis le tray.
        Closing += (_, e) => { e.Cancel = true; Hide(); };
        Reload();
    }

    static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
    string _key = "all";  // nœud sélectionné dans l'arborescence
    bool _building;       // vrai pendant la reconstruction de l'arbre (ignore ses événements de sélection)

    /// <summary>Relit le dossier (captures ajoutées ou supprimées ailleurs).</summary>
    public void Reload()
    {
        _all = AutoSave.List(AutoSave.DefaultDirectory).ToList();
        BuildTree();
        Apply();
    }

    void Apply()
    {
        var query = SearchBox.Text.Trim();
        var shown = _all
            .Where(p => Matches(_key, p) && (query.Length == 0 || Path.GetFileName(p).Contains(query, StringComparison.OrdinalIgnoreCase)))
            .Select(p => new LibraryItem(p))
            .ToList();
        List.ItemsSource = shown;
        CountText.Text = $"{shown.Count} capture(s)";
    }

    void Search_Changed(object sender, TextChangedEventArgs e) => Apply();

    void Tree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (_building) return;
        if (e.NewValue is TreeViewItem { Tag: string key })
        {
            _key = key;
            Apply();
        }
    }

    /// <summary>Clés : all, img, vid, steps, apps, web, tags ; y2026 (année) ; y2026-03 (mois).
    /// Vidéos, captures par étapes, applications, sites et étiquettes ne sont pas encore enregistrés : vides.</summary>
    static bool Matches(string key, string path)
    {
        if (key is "all" or "img") return true;
        if (key[0] != 'y') return false;
        if (DateOf(path) is not { } d) return false;
        var parts = key[1..].Split('-');
        return d.Year == int.Parse(parts[0]) && (parts.Length == 1 || d.Month == int.Parse(parts[1]));
    }

    /// <summary>Date lue dans le nom « Capture_yyyy-MM-dd_… » (AutoSave.FileName).</summary>
    static DateTime? DateOf(string path)
    {
        var name = Path.GetFileName(path);
        if (!name.StartsWith("Capture_", StringComparison.Ordinal) || name.Length < 18) return null;
        return DateTime.TryParseExact(name.Substring(8, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    void BuildTree()
    {
        _building = true;
        var counts = new Dictionary<string, int> { ["all"] = _all.Count, ["img"] = _all.Count };
        var months = new Dictionary<int, HashSet<int>>();
        foreach (var p in _all)
            if (DateOf(p) is { } d)
            {
                Bump(counts, $"y{d.Year}");
                Bump(counts, $"y{d.Year}-{d.Month:00}");
                if (!months.TryGetValue(d.Year, out var set)) months[d.Year] = set = [];
                set.Add(d.Month);
            }

        Tree.Items.Clear();
        Tree.Items.Add(Node("all", "", "Tous les fichiers", counts.GetValueOrDefault("all")));
        Tree.Items.Add(Node("img", "", "Images", counts.GetValueOrDefault("img")));
        Tree.Items.Add(Node("vid", "", "Vidéos", 0));
        Tree.Items.Add(Node("steps", "", "Captures par étapes", 0));
        Tree.Items.Add(new Border { Height = 1, Margin = new Thickness(8, 8, 8, 8), Background = (Brush)FindResource("BorderBrush") });
        foreach (var year in months.Keys.OrderByDescending(y => y))
        {
            var kids = months[year].OrderByDescending(m => m)
                .Select(m => Node($"y{year}-{m:00}", null, Capitalize(Fr.DateTimeFormat.GetMonthName(m)), counts.GetValueOrDefault($"y{year}-{m:00}")))
                .ToList();
            Tree.Items.Add(Node($"y{year}", "", year.ToString(), counts.GetValueOrDefault($"y{year}"), kids));
        }
        Tree.Items.Add(Node("apps", "", "Applications", 0));
        Tree.Items.Add(Node("web", "", "Sites Web", 0));
        Tree.Items.Add(Node("tags", "", "Étiquettes", 0));

        if (Find(Tree, _key) is { } current) current.IsSelected = true;
        else _key = "all";
        _building = false;
    }

    static void Bump(Dictionary<string, int> counts, string key) => counts[key] = counts.GetValueOrDefault(key) + 1;

    static string Capitalize(string s) => char.ToUpper(s[0], Fr) + s[1..];

    TreeViewItem Node(string key, string? icon, string label, int count, IEnumerable<TreeViewItem>? children = null)
    {
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var glyph = new TextBlock { Text = icon ?? "", FontFamily = (FontFamily)FindResource("IconFont"), VerticalAlignment = VerticalAlignment.Center, FontSize = 15 };
        var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 8, 4), TextTrimming = TextTrimming.CharacterEllipsis };
        var number = new TextBlock { Text = count.ToString("N0", Fr), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 4, 0) };
        number.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
        Grid.SetColumn(text, 1);
        Grid.SetColumn(number, 2);
        header.Children.Add(glyph);
        header.Children.Add(text);
        header.Children.Add(number);

        var item = new TreeViewItem { Header = header, Tag = key };
        if (children is not null) foreach (var c in children) item.Items.Add(c);
        return item;
    }

    /// <summary>Premier nœud de l'arbre dont la clé est <paramref name="key"/> ; ouvre ses parents pour le rendre visible.</summary>
    static TreeViewItem? Find(ItemsControl root, string key)
    {
        foreach (var item in root.Items.OfType<TreeViewItem>())
        {
            if ((string?)item.Tag == key) return item;
            if (Find(item, key) is { } deep) { item.IsExpanded = true; return deep; }
        }
        return null;
    }

    /// <summary>Clic droit sur une vignette : elle devient la sélection si elle ne l'était pas.</summary>
    void List_RightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(List, (DependencyObject)e.OriginalSource) is ListViewItem item && !item.IsSelected)
        {
            List.SelectedItems.Clear();
            item.IsSelected = true;
        }
    }

    void List_DoubleClick(object sender, MouseButtonEventArgs e) => Open_Click(sender, e);

    void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && List.SelectedItems.Count > 0) Delete_Click(sender, e);
    }

    IEnumerable<LibraryItem> Selected() => List.SelectedItems.Cast<LibraryItem>();

    void Open_Click(object sender, RoutedEventArgs e)
    {
        if (Selected().FirstOrDefault() is { } item)
            Process.Start(new ProcessStartInfo(item.FilePath) { UseShellExecute = true });
    }

    void Copy_Click(object sender, RoutedEventArgs e)
    {
        var files = Selected().Select(i => i.FilePath).ToList();
        if (files.Count > 0) ClipboardService.SetFiles(files);
    }

    void Explorer_Click(object sender, RoutedEventArgs e)
    {
        if (Selected().FirstOrDefault() is { } item)
            Process.Start("explorer.exe", $"/select,\"{item.FilePath}\"");
    }

    void Folder_Click(object sender, RoutedEventArgs e) =>
        Process.Start("explorer.exe", AutoSave.DefaultDirectory);

    void Delete_Click(object sender, RoutedEventArgs e)
    {
        var files = Selected().Select(i => i.FilePath).ToList();
        if (files.Count == 0) return;
        var answer = AppDialog.Show(this, $"Supprimer {files.Count} capture(s) du dossier ? Action définitive.",
            "Supprimer", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;
        foreach (var file in files)
            try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { } // ouvert ailleurs : reste affiché
        Reload();
    }

    public sealed class LibraryItem(string filePath)
    {
        public string FilePath { get; } = filePath;
        public string Name => Path.GetFileName(FilePath);
    }
}

/// <summary>Vignette décodée à la taille affichée, pas à la taille du PNG.
/// ponytail: pas de virtualisation (WrapPanel), lent au-delà de quelques milliers de captures ; passer à un VirtualizingWrapPanel si besoin.</summary>
public sealed class ThumbConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string path) return null;
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(path);
            bitmap.DecodePixelWidth = 400;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return null; // fichier en cours d'écriture ou illisible : case vide
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
