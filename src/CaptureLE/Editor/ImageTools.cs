using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using CaptureLE.Core;

namespace CaptureLE.Editor;

/// <summary>Outil sans geste sur l'image : seulement un panneau d'actions (Image, Effets…).</summary>
abstract class PanelTool(EditorContext ctx) : ITool
{
    protected readonly EditorContext Ctx = ctx;
    public abstract string Name { get; }
    public abstract string IconKey { get; }
    public abstract FrameworkElement Options { get; }
    public bool InMoreMenu => true;
    public Cursor Cursor => Cursors.Arrow;
    public void OnMouseDown(PointI px) { }
    public void OnMouseMove(PointI px) { }
    public void OnMouseUp(PointI px) { }
    public void OnKey(Key key) { }
    public virtual void Deactivate() { }

    protected static Button Action(string text, string glyph, Action onClick)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = glyph, FontFamily = (System.Windows.Media.FontFamily)Application.Current.FindResource("IconFont"), Margin = new Thickness(0, 1, 8, 0) });
        row.Children.Add(new TextBlock { Text = text });
        var b = new Button { Content = row, Style = Ui.Style("SecondaryButton"), HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) };
        System.Windows.Automation.AutomationProperties.SetName(b, text); // lecteurs d'écran
        b.Click += (_, _) => onClick();
        return b;
    }
}

/// <summary>Pivoter, retourner, redimensionner l'image entière (les annotations y sont intégrées ; Ctrl+Z pour revenir),
/// et redimensionner le canevas (les annotations restent modifiables).</summary>
sealed class ImageTool : PanelTool
{
    readonly StackPanel _panel = new();
    readonly TextBox _w = new() { Width = 70, Padding = new Thickness(4, 3, 4, 3) }, _h = new() { Width = 70, Padding = new Thickness(4, 3, 4, 3) };
    readonly TextBlock _status = Ui.Dyn(new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) }, TextBlock.ForegroundProperty, "MutedTextBrush");
    readonly CheckBox _ratio = new() { Content = "Garder les proportions", IsChecked = true, Margin = new Thickness(0, 10, 0, 0) };
    readonly TextBox _cw = new() { Width = 70, Padding = new Thickness(4, 3, 4, 3) }, _ch = new() { Width = 70, Padding = new Thickness(4, 3, 4, 3) };
    readonly RadioButton[] _anchors = new RadioButton[9]; // où reste l'image dans le nouveau canevas (3 × 3)
    bool _syncing;

    public ImageTool(EditorContext ctx) : base(ctx)
    {
        _ratio.Style = Ui.Style("ToggleSwitch");
        _panel.Children.Add(Ui.Header("Faire pivoter"));
        _panel.Children.Add(Action("90° à gauche", "", () => Apply(ImageOps.RotateLeft)));
        _panel.Children.Add(Action("90° à droite", "", () => Apply(ImageOps.RotateRight)));
        _panel.Children.Add(Ui.Header("Retourner"));
        _panel.Children.Add(Action("Miroir horizontal", "", () => Apply(ImageOps.FlipHorizontal)));
        _panel.Children.Add(Action("Miroir vertical", "", () => Apply(ImageOps.FlipVertical)));

        _panel.Children.Add(Ui.Header("Redimensionner l'image"));
        var size = new StackPanel { Orientation = Orientation.Horizontal };
        size.Children.Add(_w);
        size.Children.Add(new TextBlock { Text = " × ", VerticalAlignment = VerticalAlignment.Center });
        size.Children.Add(_h);
        size.Children.Add(new TextBlock { Text = " px", VerticalAlignment = VerticalAlignment.Center });
        _panel.Children.Add(size);
        _panel.Children.Add(_ratio);
        var percents = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        foreach (int p in new[] { 25, 50, 75, 150, 200 })
        {
            var b = new Button { Content = $"{p} %", Style = Ui.Style("SecondaryButton"), Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 6, 6) };
            b.Click += (_, _) => { if (Ctx.Document is { } d) Resize((int)Math.Round(d.Base.Width * p / 100.0), (int)Math.Round(d.Base.Height * p / 100.0)); };
            percents.Children.Add(b);
        }
        _panel.Children.Add(percents);
        var apply = new Button { Content = "Appliquer la taille", Style = Ui.Style("PrimaryButton"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
        apply.Click += (_, _) => { if (int.TryParse(_w.Text, out var w) && int.TryParse(_h.Text, out var h)) Resize(w, h); };
        _panel.Children.Add(apply);

        _panel.Children.Add(Ui.Header("Redimensionner le canevas"));
        var canvasSize = new StackPanel { Orientation = Orientation.Horizontal };
        canvasSize.Children.Add(_cw);
        canvasSize.Children.Add(new TextBlock { Text = " × ", VerticalAlignment = VerticalAlignment.Center });
        canvasSize.Children.Add(_ch);
        canvasSize.Children.Add(new TextBlock { Text = " px", VerticalAlignment = VerticalAlignment.Center });
        _panel.Children.Add(canvasSize);
        _panel.Children.Add(Ui.Dyn(new TextBlock { Text = "Position de l'image", Margin = new Thickness(0, 10, 0, 4) }, TextBlock.ForegroundProperty, "MutedTextBrush"));
        var anchors = new UniformGrid { Columns = 3, Width = 66, HorizontalAlignment = HorizontalAlignment.Left };
        for (int i = 0; i < 9; i++) anchors.Children.Add(_anchors[i] = new RadioButton { GroupName = "CanvasAnchor", Margin = new Thickness(2), IsChecked = i == 4 });
        _panel.Children.Add(anchors);
        var applyCanvas = new Button { Content = "Appliquer au canevas", Style = Ui.Style("PrimaryButton"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0),
            ToolTip = "Le canevas ajouté est transparent ; les poignées autour de l'image font de même à la souris" };
        applyCanvas.Click += (_, _) => { if (int.TryParse(_cw.Text, out var w) && int.TryParse(_ch.Text, out var h)) ResizeCanvas(w, h); };
        _panel.Children.Add(applyCanvas);

        foreach (var box in new[] { _w, _h, _cw, _ch }) box.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(char.IsDigit);
        _w.TextChanged += (_, _) => KeepRatio(fromWidth: true);
        _h.TextChanged += (_, _) => KeepRatio(fromWidth: false);
        _panel.IsVisibleChanged += (_, _) => { if (_panel.IsVisible) ShowSize(); };
        ctx.SelectionChanged += () => { if (_panel.IsVisible) ShowSize(); }; // après Annuler ou changement de capture
        _panel.Children.Add(_status);
    }

    public override string Name => "Image";
    public override string IconKey => "IconImage";
    public override FrameworkElement Options => _panel;

    void Apply(Func<PixelBuffer, PixelBuffer> op)
    {
        if (Ctx.Document is not { } doc) return;
        doc.ApplyToImage(op);
        ShowSize();
    }

    void Resize(int w, int h)
    {
        if (Ctx.Document is not { } doc || w < 1 || h < 1) return;
        if ((long)w * h > 100_000_000) { _status.Text = "Image trop grande (100 millions de pixels au plus)."; return; }
        _status.Text = "";
        if (w == doc.Base.Width && h == doc.Base.Height) return;
        Apply(b => ImageOps.Resize(b, w, h));
    }

    /// <summary>Nouveau canevas, l'image placée selon le point d'ancrage choisi (centre par défaut).</summary>
    void ResizeCanvas(int w, int h)
    {
        if (Ctx.Document is not { } doc || w < 1 || h < 1) return;
        if ((long)w * h > 100_000_000) { _status.Text = "Canevas trop grand (100 millions de pixels au plus)."; return; }
        _status.Text = "";
        int i = Array.FindIndex(_anchors, a => a.IsChecked == true);
        int dx = (w - doc.Base.Width) * (i % 3) / 2, dy = (h - doc.Base.Height) * (i / 3) / 2; // décalage de l'image
        doc.SetCanvas(new RectI(-dx, -dy, w, h));
        ShowSize();
    }

    void ShowSize()
    {
        if (Ctx.Document is not { } doc) return;
        _syncing = true;
        _w.Text = _cw.Text = doc.Base.Width.ToString();
        _h.Text = _ch.Text = doc.Base.Height.ToString();
        _syncing = false;
    }

    void KeepRatio(bool fromWidth)
    {
        if (_syncing || _ratio.IsChecked != true || Ctx.Document is not { } doc) return;
        _syncing = true;
        if (fromWidth && int.TryParse(_w.Text, out var w)) _h.Text = Math.Max(1, (int)Math.Round(w * (double)doc.Base.Height / doc.Base.Width)).ToString();
        if (!fromWidth && int.TryParse(_h.Text, out var h)) _w.Text = Math.Max(1, (int)Math.Round(h * (double)doc.Base.Width / doc.Base.Height)).ToString();
        _syncing = false;
    }
}

/// <summary>Recadrer : on glisse la zone à garder.</summary>
sealed class CropTool(EditorContext ctx) : DragCreateTool(ctx)
{
    readonly TextBlock _help = new() { Text = "Glissez sur l'image la zone à garder. Le reste est retiré (Ctrl+Z pour annuler).", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) };
    public override string Name => "Recadrer";
    public override string IconKey => "IconCrop";
    public override FrameworkElement Options => _help;
    public override bool InMoreMenu => true;

    protected override IEditorObject? Create(PointI a, PointI b) => null; // pas d'objet : l'image elle-même change

    protected override void OnDragged(PointI a, PointI b)
    {
        var r = RectI.FromPoints(a.X, a.Y, b.X, b.Y);
        if (Ctx.Document is { } doc && r.Intersect(doc.Base.Bounds) is { Width: >= 3, Height: >= 3 } keep && keep != doc.Base.Bounds)
            doc.ApplyToImage(img => ImageOps.Crop(img, keep));
    }

    protected override RectI? PreviewRect(PointI a, PointI b) => RectI.FromPoints(a.X, a.Y, b.X, b.Y);
}

/// <summary>Découper : on glisse la bande à retirer (verticale ou horizontale) ; les deux côtés sont recollés.</summary>
sealed class CutOutTool : DragCreateTool
{
    readonly StackPanel _panel = new();
    bool _vertical = true;

    public CutOutTool(EditorContext ctx) : base(ctx)
    {
        _panel.Children.Add(Ui.Header("Bande à retirer"));
        var grid = new UniformGrid { Columns = 2 };
        var v = new RadioButton { Content = "Verticale", Style = Ui.Style("Segment"), IsChecked = true };
        var h = new RadioButton { Content = "Horizontale", Style = Ui.Style("Segment") };
        v.Checked += (_, _) => _vertical = true;
        h.Checked += (_, _) => _vertical = false;
        grid.Children.Add(v);
        grid.Children.Add(h);
        _panel.Children.Add(Ui.Dyn(new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(3), Child = grid }, Border.BackgroundProperty, "SubtleBrush"));
        _panel.Children.Add(new TextBlock { Text = "Glissez sur l'image pour choisir la bande à retirer.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) });
    }

    public override string Name => "Découper";
    public override string IconKey => "IconCut";
    public override FrameworkElement Options => _panel;
    public override bool InMoreMenu => true;

    protected override IEditorObject? Create(PointI a, PointI b) => null;

    protected override RectI? PreviewRect(PointI a, PointI b)
    {
        if (Ctx.Document is not { } doc) return null;
        return _vertical
            ? new RectI(Math.Min(a.X, b.X), 0, Math.Abs(b.X - a.X), doc.Base.Height)
            : new RectI(0, Math.Min(a.Y, b.Y), doc.Base.Width, Math.Abs(b.Y - a.Y));
    }

    protected override void OnDragged(PointI a, PointI b)
    {
        if (Ctx.Document is not { } doc) return;
        int start = _vertical ? Math.Min(a.X, b.X) : Math.Min(a.Y, b.Y), end = _vertical ? Math.Max(a.X, b.X) : Math.Max(a.Y, b.Y);
        if (end - start < 2) return;
        bool vertical = _vertical;
        if (ImageOps.CutOut(doc.Base, vertical, start, end) is null) return; // tout retirer : refusé
        doc.ApplyToImage(img => ImageOps.CutOut(img, vertical, start, end)!);
    }
}
