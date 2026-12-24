using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using CaptureLE.Core;
using Forms = System.Windows.Forms;

namespace CaptureLE.Editor;

/// <summary>Pastilles numérotées : clic = nouvelle pastille (glisser pour orienter la pointe), clic sur une pastille = la déplacer.</summary>
sealed class StepTool : ITool
{
    readonly EditorContext _ctx;
    readonly StepOptionsPanel _options;
    PointI? _place;           // pastille en cours de pose
    StepObject? _moving;      // pastille en cours de déplacement
    PointI _start;
    bool _hidden;
    readonly SelectTool _resizer; // poignées de la pastille sélectionnée : même redimensionnement que l'outil Sélection
    bool _resizing;
    (StepStyle, int, ImageSource)? _hoverImage; // pastille de survol déjà dessinée (style, numéro)

    public StepTool(EditorContext ctx)
    {
        _ctx = ctx;
        _options = new StepOptionsPanel(ctx);
        _resizer = new SelectTool(ctx, _ => null);
    }

    public string Name => "Étape";
    public string IconKey => "IconStep";
    public FrameworkElement Options => _options;
    public Cursor Cursor => Cursors.Cross;

    public void OnMouseDown(PointI px)
    {
        if (_ctx.Document is not { } doc) return;
        if (_ctx.Selected is StepObject && _resizer.HandleAt(px) != null) { _resizing = true; _resizer.OnMouseDown(px); return; }
        if (!doc.Base.Bounds.Contains(px)) return;
        var hit = doc.Objects.OfType<StepObject>().LastOrDefault(s => s.Bounds.Contains(px));
        if (hit != null)
        {
            _ctx.Select(hit);
            _moving = hit;
            _start = px;
            _hidden = false;
            return;
        }
        _place = px;
        Ghost(NewStep(doc, px, px));
    }

    void Ghost(StepObject? s) =>
        _ctx.ShowGhost(s is null ? null : ImageConvert.ToBitmapSource(StepRenderer.Rasterize(s)), s?.Bounds ?? default, (s?.Style.Opacity ?? 100) / 100.0);

    public void OnMouseMove(PointI px)
    {
        if (_resizing) { _resizer.OnMouseMove(px); return; }
        if (_ctx.Document is not { } doc) return;
        if (_moving != null)
        {
            if (!_hidden && px != _start) { doc.SetHidden(_moving); _ctx.SelectionHidden = _hidden = true; } // l'original disparaît, seul l'aperçu suit la souris
            Ghost((StepObject)_moving.Offset(px.X - _start.X, px.Y - _start.Y));
        }
        else if (_place is { } p)
            Ghost(NewStep(doc, p, px));
    }

    /// <summary>Au survol, la prochaine pastille suit la souris (sauf sur une pastille existante : clic = la déplacer).</summary>
    public void OnHover(PointI? px)
    {
        _ctx.SetCursor(px is { } q && _ctx.Selected is StepObject ? SelectTool.HandleCursor(_resizer.HandleAt(q))
            ?? (_ctx.Selected.Bounds.Contains(q) ? Cursors.SizeAll : null) : null);
        if (px is { } hp && _ctx.Selected is StepObject && _resizer.HandleAt(hp) != null) { Ghost(null); return; }
        if (px is not { } p || _ctx.Document is not { } doc || !doc.Base.Bounds.Contains(p)
            || doc.Objects.OfType<StepObject>().Any(s => s.Bounds.Contains(p))) { Ghost(null); return; }
        var s = NewStep(doc, p, p);
        if (_hoverImage is not { } h || h.Item1 != s.Style || h.Item2 != s.Index)
            _hoverImage = h = (s.Style, s.Index, ImageConvert.ToBitmapSource(StepRenderer.Rasterize(s)));
        _ctx.ShowGhost(h.Item3, s.Bounds, s.Style.Opacity / 100.0);
    }

    public void OnMouseUp(PointI px)
    {
        if (_resizing) { _resizing = false; _resizer.OnMouseUp(px); return; }
        Ghost(null);
        { _ctx.Document?.SetHidden(null); _ctx.SelectionHidden = false; }
        if (_ctx.Document is not { } doc) { Reset(); return; }
        if (_moving is { } m && px != _start)
        {
            _ctx.Select(doc.Replace(m, m.Offset(px.X - _start.X, px.Y - _start.Y)));
        }
        else if (_place is { } p)
        {
            doc.Add(NewStep(doc, p, px));
            _ctx.Select(doc.Objects[^1]);
        }
        Reset();
    }

    public void OnKey(Key key)
    {
        if (key == Key.Delete) _ctx.DeleteSelection();
    }

    public void Deactivate()
    {
        _resizing = false;
        _resizer.Deactivate();
        _ctx.SetCursor(null);
        Reset();
        Ghost(null);
        { _ctx.Document?.SetHidden(null); _ctx.SelectionHidden = false; }
    }

    void Reset()
    {
        _place = null;
        _moving = null;
    }

    /// <summary>Pastille posée en <paramref name="at"/> ; si on a glissé, la pointe suit la souris.</summary>
    StepObject NewStep(CaptureDocument doc, PointI at, PointI drag)
    {
        var style = _ctx.Settings.Step;
        if (style.Size == 0) style = style with { Size = StepStyle.AutoSize(doc.Base.Width, doc.Base.Height) };
        int dx = drag.X - at.X, dy = drag.Y - at.Y;
        double angle = dx * dx + dy * dy > 64 ? Math.Atan2(dy, dx) * 180 / Math.PI : 0;
        int next = doc.Objects.OfType<StepObject>().Count() + 1;
        return new StepObject(at, next, style, angle);
    }
}

/// <summary>Réglages des pastilles. Ils s'appliquent aux prochaines pastilles et à celles qui sont sélectionnées.</summary>
sealed class StepOptionsPanel : StackPanel
{
    static readonly uint[] QuickColors = [0xFFE53935, 0xFF43A047, 0xFF1E88E5, 0xFFFDD835];
    static readonly (string Name, uint Bgra)[] TextColors = [("Blanc", 0xFFFFFFFF), ("Noir", 0xFF000000)];

    readonly EditorContext _ctx;
    readonly List<ToggleButton> _fillSwatches = [], _textSwatches = [];
    readonly RadioButton[] _shapes, _sequences;
    readonly Slider _size = new() { Minimum = 16, Maximum = 160, IsSnapToTickEnabled = true, TickFrequency = 1 };
    readonly TextBlock _sizeValue = new();
    readonly Slider _opacity = new() { Minimum = 10, Maximum = 100, IsSnapToTickEnabled = true, TickFrequency = 5 };
    readonly TextBlock _opacityValue = new();
    readonly CheckBox _shadow = new() { Content = "Ombre", Margin = new Thickness(0, 14, 0, 0) };
    bool _syncing, _dragging;

    public StepOptionsPanel(EditorContext ctx)
    {
        _ctx = ctx;
        _shadow.Style = Ui.Style("ToggleSwitch");

        // Styles rapides : 4 couleurs × (rond, rond à pointe, lettres)
        Children.Add(Ui.Header("Styles rapides"));
        var quick = new UniformGrid { Columns = 4 };
        foreach (var variant in new[] { StepStyle.Default, StepStyle.Default with { Pointed = true }, StepStyle.Default with { Sequence = StepSequence.Upper } })
            foreach (var color in QuickColors)
            {
                var style = variant with { Fill = color, TextColor = color == 0xFFFDD835 ? 0xFF000000 : 0xFFFFFFFF };
                var b = new Button { Style = Ui.Style("SecondaryButton"), Background = Brushes.Transparent, Padding = new Thickness(2), Margin = new Thickness(0, 0, 4, 4),
                    Content = new Image { Source = StepRenderer.Preview(style), Stretch = Stretch.None } };
                b.Click += (_, _) => Apply(s => style with { Size = s.Size, Opacity = s.Opacity, Shadow = s.Shadow });
                quick.Children.Add(b);
            }
        Children.Add(quick);

        Children.Add(Ui.Header("Remplir"));
        var fills = new WrapPanel();
        foreach (var (name, bgra) in FillTool.Swatches.Where(s => s.Bgra != 0))
            fills.Children.Add(Swatch(name, bgra, _fillSwatches, c => Apply(s => s with { Fill = c })));
        var other = new Button { Content = "Autre…", Style = Ui.Style("SecondaryButton"), Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 6, 6) };
        other.Click += (_, _) => { if (PickColor(_ctx.Settings.Step.Fill) is { } c) Apply(s => s with { Fill = c }); };
        fills.Children.Add(other);
        Children.Add(fills);

        Children.Add(Ui.Header("Texte"));
        var texts = new WrapPanel();
        foreach (var (name, bgra) in TextColors)
            texts.Children.Add(Swatch(name, bgra, _textSwatches, c => Apply(s => s with { TextColor = c })));
        Children.Add(texts);

        Children.Add(Ui.Header("Forme"));
        _shapes = [Segment("Rond"), Segment("Carré"), Segment("Rond ▸"), Segment("Carré ▸")];
        for (int i = 0; i < 4; i++)
        {
            int k = i;
            _shapes[i].Checked += (_, _) => Apply(s => s with { Shape = k % 2 == 0 ? StepShape.Circle : StepShape.Square, Pointed = k >= 2 });
        }
        Children.Add(SegmentGroup(_shapes, 2));

        Children.Add(Ui.Header("Type"));
        _sequences = [Segment("1 2 3"), Segment("A B C"), Segment("a b c")];
        for (int i = 0; i < 3; i++)
        {
            var seq = (StepSequence)i;
            _sequences[i].Checked += (_, _) => Apply(s => s with { Sequence = seq });
        }
        Children.Add(SegmentGroup(_sequences, 3));

        Children.Add(Ui.Header("Taille", _sizeValue));
        Children.Add(_size);
        Children.Add(Ui.Header("Opacité", _opacityValue));
        Children.Add(_opacity);
        Children.Add(_shadow);

        var all = new Button { Content = "Sélectionner tout (Étape)", Style = Ui.Style("SecondaryButton"), Margin = new Thickness(0, 18, 0, 0) };
        all.Click += (_, _) => { if (_ctx.Document is { } d) _ctx.SelectMany(d.Objects.OfType<StepObject>()); };
        Children.Add(all);

        // Curseurs : un seul pas d'annulation par réglage (au relâchement).
        foreach (var slider in new[] { _size, _opacity })
        {
            slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => _dragging = true));
            slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => { _dragging = false; CommitSliders(); }));
        }
        _size.ValueChanged += (_, _) => { _sizeValue.Text = $"{(int)_size.Value} px"; if (!_dragging) CommitSliders(); };
        _opacity.ValueChanged += (_, _) => { _opacityValue.Text = $"{(int)_opacity.Value} %"; if (!_dragging) CommitSliders(); };
        _shadow.Click += (_, _) => Apply(s => s with { Shadow = _shadow.IsChecked == true });

        ctx.SelectionChanged += Sync;
        Sync();
    }

    IEnumerable<StepObject> SelectedSteps => _ctx.Selection.OfType<StepObject>();

    /// <summary>Change le réglage par défaut et, d'un coup (un seul Annuler), les pastilles sélectionnées.</summary>
    void Apply(Func<StepStyle, StepStyle> change)
    {
        if (_syncing) return;
        _ctx.Settings.Step = change(_ctx.Settings.Step);
        _ctx.SaveSettings();
        var steps = SelectedSteps.ToList();
        if (steps.Count > 0 && _ctx.Document is { } doc)
        {
            var changes = steps.Select(s => (Old: (IEditorObject)s, New: (IEditorObject)(s with { Style = change(s.Style) }))).Where(c => !c.Old.Equals(c.New)).ToList();
            if (changes.Count > 0)
            {
                doc.ReplaceMany(changes);
                _ctx.SelectMany(changes.Select(c => c.New).Concat(_ctx.Selection.Except(changes.Select(c => c.Old))));
                return;
            }
        }
        Sync();
    }

    void CommitSliders()
    {
        int size = (int)_size.Value, opacity = (int)_opacity.Value;
        Apply(s => s with { Size = size, Opacity = opacity });
    }

    /// <summary>Affiche le style de la première pastille sélectionnée, sinon celui par défaut.</summary>
    void Sync()
    {
        _syncing = true;
        var s = SelectedSteps.FirstOrDefault()?.Style ?? _ctx.Settings.Step;
        foreach (var b in _fillSwatches) b.IsChecked = (uint)b.Tag == s.Fill;
        foreach (var b in _textSwatches) b.IsChecked = (uint)b.Tag == s.TextColor;
        _shapes[(s.Shape == StepShape.Square ? 1 : 0) + (s.Pointed ? 2 : 0)].IsChecked = true;
        _sequences[(int)s.Sequence].IsChecked = true;
        int size = s.Size != 0 ? s.Size : _ctx.Document is { } d ? StepStyle.AutoSize(d.Base.Width, d.Base.Height) : 40;
        _size.Value = size;
        _sizeValue.Text = s.Size == 0 ? $"auto ({size} px)" : $"{size} px";
        _opacity.Value = s.Opacity;
        _opacityValue.Text = $"{s.Opacity} %";
        _shadow.IsChecked = s.Shadow;
        _syncing = false;
    }

    static ToggleButton Swatch(string name, uint bgra, List<ToggleButton> group, Action<uint> pick)
    {
        var b = new ToggleButton { Style = Ui.Style("Swatch"), ToolTip = name, Background = new SolidColorBrush(StepRenderer.ToColor(bgra)), Tag = bgra };
        b.Click += (_, _) => pick(bgra);
        group.Add(b);
        return b;
    }

    static RadioButton Segment(string text) => new() { Content = text, Style = Ui.Style("Segment") };

    static Border SegmentGroup(RadioButton[] items, int columns)
    {
        var grid = new UniformGrid { Columns = columns };
        foreach (var i in items) grid.Children.Add(i);
        return Ui.Dyn(new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(3), Child = grid }, Border.BackgroundProperty, "SubtleBrush");
    }

    static uint? PickColor(uint current)
    {
        using var dlg = new Forms.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb((int)(current | 0xFF000000)) };
        return dlg.ShowDialog() == Forms.DialogResult.OK ? 0xFF000000 | (uint)(dlg.Color.ToArgb() & 0xFFFFFF) : null;
    }
}
