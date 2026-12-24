using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CaptureLE.Core;

namespace CaptureLE.Editor;

/// <summary>Sélection de zone : on glisse un rectangle sur l'image, il reste affiché ; le panneau propose de le copier
/// ou de recadrer dessus.</summary>
sealed class ZoneTool : ITool
{
    readonly EditorContext _ctx;
    readonly StackPanel _panel = new();
    readonly List<Button> _actions = [];
    PointI? _start;
    RectI? _zone;

    public ZoneTool(EditorContext ctx)
    {
        _ctx = ctx;
        _panel.Children.Add(new TextBlock { Text = "Cliquez sur une boîte (détectée au survol) ou glissez pour tracer une zone (Échap pour l'abandonner).", TextWrapping = TextWrapping.Wrap });
        Add("Copier la zone", Copy);
        Add("Recadrer sur la zone", Crop);
        SetZone(null);
    }

    public string Name => "Zone";
    public string IconKey => "IconZone";
    public FrameworkElement Options => _panel;
    public Cursor Cursor => Cursors.Cross;

    void Add(string text, Action run)
    {
        var b = new Button { Content = text, Style = Ui.Style("SecondaryButton"), Margin = new Thickness(0, 10, 0, 0) };
        b.Click += (_, _) =>
        {
            if (_zone is not { } z || _ctx.Document is not { } doc) return;
            _doc = doc;
            _area = z;
            run();
        };
        _actions.Add(b);
        _panel.Children.Add(b);
    }

    CaptureDocument? _doc;
    RectI _area;

    void Copy() => ClipboardService.SetImage(ImageOps.Crop(_doc!.Compose(), _area));

    void Crop()
    {
        if (_area != _doc!.Base.Bounds) _doc.ApplyToImage(img => ImageOps.Crop(img, _area));
        SetZone(null);
    }

    void SetZone(RectI? z)
    {
        _zone = z;
        _ctx.ShowPreview(z);
        foreach (var b in _actions) b.IsEnabled = z != null;
    }

    /// <summary>Au survol (sans zone choisie), la boîte uniforme sous la souris est cadrée ; un simple clic la prend, un glissé trace une zone libre.</summary>
    public void OnHover(PointI? px)
    {
        if (_zone != null || _ctx.Document is not { } doc) return;
        if (px is not { } p) { _auto = null; _ctx.ShowPreview(null); return; }
        if (Environment.TickCount64 - _lastScan < 60) return; // l'analyse parcourt la région : on espace les calculs
        _lastScan = Environment.TickCount64;
        _auto = RegionFinder.Find(doc.Base, p);
        _ctx.ShowPreview(_auto);
    }

    long _lastScan;
    RectI? _auto; // boîte détectée sous la souris

    public void OnMouseDown(PointI px)
    {
        if (_ctx.Document is { } doc && doc.Base.Bounds.Contains(px)) { _start = px; SetZone(null); }
    }

    public void OnMouseMove(PointI px)
    {
        if (_start is { } s) _ctx.ShowPreview(RectI.FromPoints(s.X, s.Y, px.X, px.Y));
    }

    public void OnMouseUp(PointI px)
    {
        if (_start is not { } s || _ctx.Document is not { } doc) return;
        _start = null;
        bool click = Math.Abs(px.X - s.X) < 4 && Math.Abs(px.Y - s.Y) < 4;
        var area = click ? RegionFinder.Find(doc.Base, px) : RectI.FromPoints(s.X, s.Y, px.X, px.Y).Intersect(doc.Base.Bounds);
        SetZone(area is { Width: >= 3, Height: >= 3 } ? area : null);
    }

    public void OnKey(Key key)
    {
        if (key == Key.Escape) SetZone(null);
    }

    public void Deactivate()
    {
        _start = null;
        SetZone(null);
    }
}
