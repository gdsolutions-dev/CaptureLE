using System.Windows;
using System.Windows.Input;
using CaptureLE.Core;

namespace CaptureLE.Editor;

// ---------------- Loupe ----------------

sealed class MagnifyTool(EditorContext ctx, MagnifyOptionsPanel options) : DragCreateTool(ctx)
{
    public override string Name => "Loupe";
    public override string IconKey => "IconMagnify";
    public override FrameworkElement Options => options;
    public override bool InMoreMenu => true;

    protected override IEditorObject? Create(PointI a, PointI b)
    {
        var r = Ctx.Settings.Magnify.Circle ? SelectTool.SquareFrom(a, b) : RectI.FromPoints(a.X, a.Y, b.X, b.Y); // un cercle, pas une ellipse
        return r.Width < 8 ? null : new MagnifyObject(r, Ctx.Settings.Magnify);
    }
}

sealed class MagnifyOptionsPanel : StyleOptionsPanel<MagnifyStyle>
{
    public MagnifyOptionsPanel(EditorContext ctx) : base(ctx)
    {
        SegmentRow("Forme", [("Cercle", true), ("Rectangle", false)], 2, s => s.Circle, (s, v) => s with { Circle = v });
        SliderRow("Grossissement", 125, 800, " %", s => s.Zoom, (s, v) => s with { Zoom = v });
        ColorRow("Contour", Palette.WithNone, s => s.Border, (s, c) => s with { Border = c });
        SliderRow("Largeur du contour", 0, 20, " px", s => s.BorderWidth, (s, v) => s with { BorderWidth = v });
        Sync();
    }

    protected override MagnifyStyle Default { get => Ctx.Settings.Magnify; set => Ctx.Settings.Magnify = value; }
    protected override MagnifyStyle? StyleOf(IEditorObject o) => (o as MagnifyObject)?.Style;
    protected override IEditorObject WithStyle(IEditorObject o, MagnifyStyle s) => ((MagnifyObject)o) with { Style = s };
}

// ---------------- Projecteur ----------------

sealed class SpotlightTool(EditorContext ctx, SpotlightOptionsPanel options) : DragCreateTool(ctx)
{
    public override string Name => "Projecteur";
    public override string IconKey => "IconSpotlight";
    public override FrameworkElement Options => options;
    public override bool InMoreMenu => true;

    protected override IEditorObject? Create(PointI a, PointI b)
    {
        var r = RectI.FromPoints(a.X, a.Y, b.X, b.Y);
        return r.Width < 3 || r.Height < 3 ? null : new SpotlightObject(r, Ctx.Settings.Spotlight);
    }
}

sealed class SpotlightOptionsPanel : StyleOptionsPanel<SpotlightStyle>
{
    public SpotlightOptionsPanel(EditorContext ctx) : base(ctx)
    {
        SegmentRow("Forme", [("Rectangle", false), ("Ellipse", true)], 2, s => s.Ellipse, (s, v) => s with { Ellipse = v });
        SliderRow("Assombrir l'extérieur", 0, 90, " %", s => s.Dim, (s, v) => s with { Dim = v });
        SliderRow("Flouter l'extérieur", 0, 100, "", s => s.Blur, (s, v) => s with { Blur = v });
        Sync();
    }

    protected override SpotlightStyle Default { get => Ctx.Settings.Spotlight; set => Ctx.Settings.Spotlight = value; }
    protected override SpotlightStyle? StyleOf(IEditorObject o) => (o as SpotlightObject)?.Style;
    protected override IEditorObject WithStyle(IEditorObject o, SpotlightStyle s) => ((SpotlightObject)o) with { Style = s };
}

// ---------------- Stylo / Gomme ----------------

/// <summary>Tracé à main levée : Stylo (couleur) ou Gomme (rend transparent).</summary>
sealed class FreehandTool(EditorContext ctx, FrameworkElement options, bool eraser) : ITool
{
    readonly List<PointI> _points = [];
    bool _drawing;

    public string Name => eraser ? "Gomme" : "Stylo";
    public string IconKey => eraser ? "IconEraser" : "IconPen";
    public FrameworkElement Options => options;
    public Cursor Cursor => Cursors.Pen;
    public bool InMoreMenu => true;

    IEditorObject Build() => eraser
        ? new EraserObject([.. _points], ctx.Settings.EraserSize)
        : new PenObject([.. _points], ctx.Settings.Pen);

    public void OnMouseDown(PointI px)
    {
        if (ctx.Document is null) return;
        _points.Clear();
        _points.Add(px);
        _drawing = true;
        DragCreateTool.ShowGhost(ctx, Build());
    }

    public void OnMouseMove(PointI px)
    {
        if (!_drawing) return;
        var last = _points[^1];
        if (Math.Abs(px.X - last.X) + Math.Abs(px.Y - last.Y) < 2) return; // ignore les micro-mouvements
        _points.Add(px);
        if (Environment.TickCount64 - _lastGhost < 33) return; // l'aperçu coûte cher sur un long tracé
        _lastGhost = Environment.TickCount64;
        DragCreateTool.ShowGhost(ctx, Build());
    }

    long _lastGhost;

    public void OnMouseUp(PointI px)
    {
        if (!_drawing) return;
        _drawing = false;
        DragCreateTool.ShowGhost(ctx, null);
        if (ctx.Document is not { } doc) return;
        doc.Add(Build());
        if (!eraser) ctx.Select(doc.Objects[^1]);
    }

    public void OnKey(Key key)
    {
        if (key == Key.Delete) ctx.DeleteSelection();
    }

    public void Deactivate()
    {
        _drawing = false;
        DragCreateTool.ShowGhost(ctx, null);
    }
}

sealed class PenOptionsPanel : StyleOptionsPanel<PenStyle>
{
    public PenOptionsPanel(EditorContext ctx) : base(ctx)
    {
        ColorRow("Couleur", Palette.Strong, s => s.Color, (s, c) => s with { Color = c });
        SliderRow("Épaisseur", 1, 40, " px", s => s.Thickness, (s, v) => s with { Thickness = v });
        SliderRow("Opacité", 10, 100, " %", s => s.Opacity, (s, v) => s with { Opacity = v });
        Sync();
    }

    protected override PenStyle Default { get => Ctx.Settings.Pen; set => Ctx.Settings.Pen = value; }
    protected override PenStyle? StyleOf(IEditorObject o) => (o as PenObject)?.Style;
    protected override IEditorObject WithStyle(IEditorObject o, PenStyle s) => ((PenObject)o) with { Style = s };
}

sealed record EraserStyle(int Size);

sealed class EraserOptionsPanel : StyleOptionsPanel<EraserStyle>
{
    public EraserOptionsPanel(EditorContext ctx) : base(ctx)
    {
        SliderRow("Taille", 4, 100, " px", s => s.Size, (s, v) => s with { Size = v });
        Sync();
    }

    protected override EraserStyle Default { get => new(Ctx.Settings.EraserSize); set => Ctx.Settings.EraserSize = value.Size; }
    protected override EraserStyle? StyleOf(IEditorObject o) => o is EraserObject e ? new(e.Size) : null;
    protected override IEditorObject WithStyle(IEditorObject o, EraserStyle s) => ((EraserObject)o) with { Size = s.Size };
}
