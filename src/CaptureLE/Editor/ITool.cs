using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using CaptureLE.Core;

namespace CaptureLE.Editor;

/// <summary>Outil de l'Editor. Ajouter un outil = une classe + une entrée dans EditorWindow.CreateTools.</summary>
interface ITool
{
    string Name { get; }
    /// <summary>Clé d'une Geometry 24×24 de Theme.xaml.</summary>
    string IconKey { get; }
    FrameworkElement? Options { get; }
    Cursor Cursor { get; }
    void OnMouseDown(PointI px);
    void OnMouseMove(PointI px);
    void OnMouseUp(PointI px);
    /// <summary>Souris survolant l'image sans bouton enfoncé ; null = sortie de l'image.</summary>
    void OnHover(PointI? px) { }
    void OnKey(Key key);
    /// <summary>Rangé dans le menu « Plus » plutôt que dans la barre.</summary>
    bool InMoreMenu => false;
    /// <summary>Appelé quand l'outil cesse d'être actif (nettoyer les aperçus en cours).</summary>
    void Deactivate();
}

/// <summary>Ce que les outils partagent : document actif, calque d'aperçu (en pixels image), sélection.</summary>
sealed class EditorContext
{
    readonly Canvas _overlay;
    /// <summary>Calque au-dessus de l'image, en pixels image (aperçus, poignées, zone de saisie du texte).</summary>
    public Canvas Overlay => _overlay;
    readonly Rectangle _preview;
    readonly Rectangle _previewBack = new() { Stroke = Brushes.White, IsHitTestVisible = false }; // sous les pointillés noirs : le cadre se lit sur tout fond
    readonly List<UIElement> _selectionAdorner = [];

    public EditorContext(Canvas overlay, AppSettings settings, Action saveSettings)
    {
        _overlay = overlay;
        Settings = settings;
        SaveSettings = saveSettings;
        _preview = NewDashed();
    }

    /// <summary>Curseur imposé par l'outil (poignée survolée) ; null = curseur normal de l'outil.</summary>
    public Action<Cursor?> SetCursor { get; set; } = _ => { };

    public CaptureDocument? Document { get; set; }
    public AppSettings Settings { get; }
    public Action SaveSettings { get; }
    /// <summary>Objets sélectionnés (plusieurs possibles, ex. « Sélectionner tout (Étape) »).</summary>
    public IReadOnlyList<IEditorObject> Selection { get; private set; } = [];

    /// <summary>Raccourci pour les outils qui ne gèrent qu'un objet : le seul sélectionné, sinon rien.</summary>
    public IEditorObject? Selected
    {
        get => Selection.Count == 1 ? Selection[0] : null;
        set => Selection = value is null ? [] : [value];
    }
    /// <summary>Taille d'un pixel écran en pixels image (pour garder des traits fins à toute échelle).</summary>
    public double PixelSize { get; set; } = 1;
    public event Action? SelectionChanged;

    public void Select(IEditorObject? o) => SelectMany(o is null ? [] : [o]);

    public void SelectMany(IEnumerable<IEditorObject> objects)
    {
        Selection = objects.ToList();
        DrawSelection();
        SelectionChanged?.Invoke();
    }

    /// <summary>Oublie les objets sélectionnés qui n'existent plus (après annuler, suppression, renumérotation, changement de capture).</summary>
    public void ValidateSelection() =>
        SelectMany(Document is null ? [] : Selection.Where(s => Document.Objects.Any(o => ReferenceEquals(o, s))));

    /// <summary>Supprime tous les objets sélectionnés en un seul pas d'annulation.</summary>
    public void DeleteSelection()
    {
        if (Document is null || Selection.Count == 0) return;
        Document.RemoveMany(Selection);
        Select(null);
    }

    public void ShowPreview(RectI? r)
    {
        if (r is not { } rect) { _overlay.Children.Remove(_previewBack); _overlay.Children.Remove(_preview); return; }
        if (!_overlay.Children.Contains(_preview)) { _overlay.Children.Add(_previewBack); _overlay.Children.Add(_preview); }
        _preview.StrokeThickness = _previewBack.StrokeThickness = PixelSize;
        Place(_previewBack, rect);
        Place(_preview, rect);
    }

    readonly System.Windows.Controls.Image _ghost = new() { IsHitTestVisible = false, Stretch = Stretch.Fill };

    /// <summary>Aperçu réel d'un objet pendant qu'on le pose ou le déplace (ex. pastille dont la pointe tourne).</summary>
    public void ShowGhost(ImageSource? image, RectI bounds, double opacity = 1)
    {
        if (image is null) { _overlay.Children.Remove(_ghost); return; }
        if (!_overlay.Children.Contains(_ghost)) _overlay.Children.Add(_ghost);
        _ghost.Source = image;
        _ghost.Opacity = opacity;
        Canvas.SetLeft(_ghost, bounds.X);
        Canvas.SetTop(_ghost, bounds.Y);
        _ghost.Width = bounds.Width;
        _ghost.Height = bounds.Height;
    }

    bool _selectionHidden;

    /// <summary>Cache cadre et poignées pendant qu'on déplace l'objet (l'aperçu les remplace).</summary>
    public bool SelectionHidden
    {
        get => _selectionHidden;
        set { if (_selectionHidden == value) return; _selectionHidden = value; DrawSelection(); }
    }

    public void DrawSelection()
    {
        foreach (var e in _selectionAdorner) _overlay.Children.Remove(e);
        _selectionAdorner.Clear();
        if (_selectionHidden) return;
        foreach (var o in Selection)
        {
            if (o is ArrowObject) continue; // une flèche se montre par ses deux poignées, pas par un cadre
            var frame = NewDashed();
            frame.StrokeThickness = PixelSize;
            frame.Stroke = Brushes.DeepSkyBlue;
            Place(frame, o.Bounds);
            _selectionAdorner.Add(frame);
        }
        var handles = Selected switch
        {
            CalloutObject c => [.. Handles(c.Rect), c.Tail],
            IRectObject r => Handles(r.Rect),
            StepObject s => Handles(s.Bounds),
            ArrowObject a => [a.Start, a.End],
            _ => [],
        };
        foreach (var c in handles)
            {
                double s = Handle;
                var h = new Ellipse { Width = s, Height = s, Fill = Brushes.White, Stroke = Brushes.DimGray, StrokeThickness = 1.5 * PixelSize, IsHitTestVisible = false, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 3, ShadowDepth = 0, Opacity = 0.5 } };
                Canvas.SetLeft(h, c.X - s / 2);
                Canvas.SetTop(h, c.Y - s / 2);
                _selectionAdorner.Add(h);
            }
        foreach (var e in _selectionAdorner) _overlay.Children.Add(e);
    }

    public double Handle => 11 * PixelSize;

    /// <summary>Les 8 poignées : haut-gauche, haut, haut-droite, gauche, droite, bas-gauche, bas, bas-droite. L'opposée de i est 7 - i.</summary>
    public static PointI[] Handles(RectI r)
    {
        int mx = r.X + r.Width / 2, my = r.Y + r.Height / 2;
        return [new(r.X, r.Y), new(mx, r.Y), new(r.Right, r.Y), new(r.X, my), new(r.Right, my), new(r.X, r.Bottom), new(mx, r.Bottom), new(r.Right, r.Bottom)];
    }

    /// <summary>Carré du corps de la pastille (sans pointe ni ombre) : c'est lui qu'on redimensionne.</summary>
    public static RectI StepBody(StepObject s) => new(s.Center.X - s.Style.Size / 2, s.Center.Y - s.Style.Size / 2, s.Style.Size, s.Style.Size);

    static Rectangle NewDashed() => new() { Stroke = Brushes.Black, StrokeDashArray = [4, 3], Fill = new SolidColorBrush(Color.FromArgb(30, 0, 120, 255)), IsHitTestVisible = false };

    static void Place(Rectangle shape, RectI r)
    {
        Canvas.SetLeft(shape, r.X);
        Canvas.SetTop(shape, r.Y);
        shape.Width = r.Width;
        shape.Height = r.Height;
    }
}
