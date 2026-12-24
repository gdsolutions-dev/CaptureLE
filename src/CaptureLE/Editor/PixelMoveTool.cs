using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using CaptureLE.Core;

namespace CaptureLE.Editor;

/// <summary>Déplacement : glisser pour découper une zone de la capture, puis glisser le morceau pour le déplacer.
/// Le trou laissé prend la couleur environnante (ou devient transparent).</summary>
sealed class PixelMoveTool : ITool
{
    readonly EditorContext _ctx;
    readonly StackPanel _panel = new();
    bool _transparentHole;
    PointI? _start;
    ImageObject? _moving;

    public PixelMoveTool(EditorContext ctx)
    {
        _ctx = ctx;
        _panel.Children.Add(Ui.Header("Trou laissé"));
        var grid = new UniformGrid { Columns = 2 };
        var auto = new RadioButton { Content = "Couleur du fond", Style = Ui.Style("Segment"), IsChecked = true };
        var transparent = new RadioButton { Content = "Transparent", Style = Ui.Style("Segment") };
        auto.Checked += (_, _) => _transparentHole = false;
        transparent.Checked += (_, _) => _transparentHole = true;
        grid.Children.Add(auto);
        grid.Children.Add(transparent);
        _panel.Children.Add(Ui.Dyn(new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(3), Child = grid }, Border.BackgroundProperty, "SubtleBrush"));
        _panel.Children.Add(new TextBlock
        {
            Text = "1. Glissez sur la zone à déplacer.\n2. Glissez le morceau à sa nouvelle place (ou tirez ses coins avec l'outil Sélection).",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0),
        });
    }

    public string Name => "Déplacement";
    public string IconKey => "IconMove";
    public FrameworkElement Options => _panel;
    public Cursor Cursor => Cursors.SizeAll;
    public bool InMoreMenu => true;

    public void OnMouseDown(PointI px)
    {
        if (_ctx.Document is not { } doc || !doc.Base.Bounds.Contains(px)) return;
        _start = px;
        _moving = doc.Objects.OfType<ImageObject>().LastOrDefault(o => o.Rect.Contains(px));
        if (_moving != null) _ctx.Select(_moving);
    }

    public void OnMouseMove(PointI px)
    {
        if (_start is not { } s) return;
        if (_moving != null) DragCreateTool.ShowGhost(_ctx, _moving.Offset(px.X - s.X, px.Y - s.Y));
        else _ctx.ShowPreview(RectI.FromPoints(s.X, s.Y, px.X, px.Y));
    }

    public void OnMouseUp(PointI px)
    {
        DragCreateTool.ShowGhost(_ctx, null);
        if (_start is not { } s || _ctx.Document is not { } doc) return;
        _start = null;
        if (_moving is { } m)
        {
            _moving = null;
            if (px == s) return;
            var moved = m.Offset(px.X - s.X, px.Y - s.Y);
            _ctx.Select(doc.Replace(m, moved));
            return;
        }
        var area = RectI.FromPoints(s.X, s.Y, px.X, px.Y).Intersect(doc.Base.Bounds);
        if (area.Width < 3 || area.Height < 3) return;
        _ctx.Select(doc.CutToObject(area, _transparentHole));
    }

    public void OnKey(Key key)
    {
        if (key == Key.Delete) _ctx.DeleteSelection();
    }

    public void Deactivate()
    {
        _start = null;
        _moving = null;
        DragCreateTool.ShowGhost(_ctx, null);
    }
}
