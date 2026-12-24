using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using CaptureLE.Core;

namespace CaptureLE.Editor;

sealed class BlurTool(EditorContext ctx, BlurOptionsPanel options) : ITool
{
    PointI? _start;

    public string Name => "Flou";
    public string IconKey => "IconBlur";
    public FrameworkElement Options => options;
    public Cursor Cursor => Cursors.Cross;

    public void OnMouseDown(PointI px) => _start = px;

    public void OnMouseMove(PointI px)
    {
        if (_start is { } s) ctx.ShowPreview(RectI.FromPoints(s.X, s.Y, px.X, px.Y));
    }

    public void OnMouseUp(PointI px)
    {
        if (_start is not { } s || ctx.Document is not { } doc) return;
        _start = null;
        ctx.ShowPreview(null);
        var blur = doc.CreateBlur(RectI.FromPoints(s.X, s.Y, px.X, px.Y), ctx.Settings.BlurMode, ctx.Settings.BlurIntensity);
        if (blur is null) return;
        doc.Add(blur);
        ctx.Select(blur);
    }

    // Le flou qu'on vient de tracer est sélectionné : Suppr doit l'enlever, comme dans l'outil Sélection.
    public void OnKey(Key key)
    {
        if (key == Key.Delete) ctx.DeleteSelection();
    }

    public void Deactivate()
    {
        _start = null;
        ctx.ShowPreview(null);
    }
}

/// <summary>Options du flou, partagées par l'outil Flou et l'outil Sélection : elles règlent le prochain flou
/// et modifient le flou sélectionné.</summary>
sealed class BlurOptionsPanel : StackPanel
{
    readonly EditorContext _ctx;
    readonly RadioButton _smooth = new() { Content = "Lisse", Style = Ui.Style("Segment") };
    readonly RadioButton _pixelate = new() { Content = "Pixelisé", Style = Ui.Style("Segment") };
    readonly Slider _intensity = new() { Minimum = 1, Maximum = 100, IsSnapToTickEnabled = true, TickFrequency = 1, Margin = new Thickness(0, 2, 0, 0) };
    readonly TextBlock _value = new();
    bool _dragging, _syncing;

    public BlurOptionsPanel(EditorContext ctx)
    {
        _ctx = ctx;
        Children.Add(Ui.Header("Type"));
        var segments = new UniformGrid { Columns = 2 };
        segments.Children.Add(_smooth);
        segments.Children.Add(_pixelate);
        Children.Add(Ui.Dyn(new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(3), Child = segments }, Border.BackgroundProperty, "SubtleBrush"));
        Children.Add(Ui.Header("Intensité", _value));
        Children.Add(_intensity);

        _smooth.Checked += (_, _) => Commit();
        _pixelate.Checked += (_, _) => Commit();
        _intensity.ValueChanged += (_, _) => { _value.Text = ((int)_intensity.Value).ToString(); if (!_dragging) Commit(); };
        _intensity.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => _dragging = true));
        _intensity.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => { _dragging = false; Commit(); }));
        ctx.SelectionChanged += Sync;
        Sync();
    }

    /// <summary>Affiche les réglages du flou sélectionné, sinon ceux par défaut.</summary>
    void Sync()
    {
        _syncing = true;
        var (mode, intensity) = _ctx.Selected is BlurObject b ? (b.Mode, b.Intensity) : (_ctx.Settings.BlurMode, _ctx.Settings.BlurIntensity);
        (mode == BlurMode.Smooth ? _smooth : _pixelate).IsChecked = true;
        _intensity.Value = intensity;
        _value.Text = intensity.ToString();
        _syncing = false;
    }

    // Un seul pas d'annulation par réglage (au relâchement du curseur, pas à chaque cran).
    void Commit()
    {
        if (_syncing) return;
        var mode = _smooth.IsChecked == true ? BlurMode.Smooth : BlurMode.Pixelate;
        int intensity = (int)_intensity.Value;
        _ctx.Settings.BlurMode = mode;
        _ctx.Settings.BlurIntensity = intensity;
        _ctx.SaveSettings();
        if (_ctx.Selected is BlurObject b && _ctx.Document is { } doc && (b.Mode != mode || b.Intensity != intensity))
        {
            var updated = b with { Mode = mode, Intensity = intensity };
            doc.Replace(b, updated);
            _ctx.Select(updated);
        }
    }
}
