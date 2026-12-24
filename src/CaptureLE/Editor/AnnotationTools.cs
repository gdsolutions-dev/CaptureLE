using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CaptureLE.Core;

namespace CaptureLE.Editor;

/// <summary>Outil qui crée un objet en glissant d'un point à un autre, avec aperçu fidèle pendant le tracé.</summary>
abstract class DragCreateTool(EditorContext ctx) : ITool
{
    protected readonly EditorContext Ctx = ctx;
    PointI? _start;

    public abstract string Name { get; }
    public abstract string IconKey { get; }
    public abstract FrameworkElement Options { get; }
    public Cursor Cursor => Cursors.Cross;
    public virtual bool InMoreMenu => false;

    /// <summary>Objet tracé de a à b, ou null si le geste est trop petit (ou si l'outil agit autrement, voir OnDragged).</summary>
    protected abstract IEditorObject? Create(PointI a, PointI b);

    /// <summary>Cadre en pointillés à montrer pendant le geste, pour les outils qui ne créent pas d'objet.</summary>
    protected virtual RectI? PreviewRect(PointI a, PointI b) => null;

    /// <summary>Appelé au relâchement quand Create ne renvoie pas d'objet (recadrer, découper…).</summary>
    protected virtual void OnDragged(PointI a, PointI b) { }

    public void OnMouseDown(PointI px)
    {
        if (Ctx.Document is { } doc && doc.Base.Bounds.Contains(px)) _start = px;
    }

    public void OnMouseMove(PointI px)
    {
        if (_start is not { } s) return;
        if (PreviewRect(s, px) is { } r) Ctx.ShowPreview(r);
        else Ghost(Create(s, px));
    }

    public void OnMouseUp(PointI px)
    {
        Ghost(null);
        if (_start is not { } s || Ctx.Document is not { } doc) return;
        _start = null;
        if (Create(s, px) is not { } o) { OnDragged(s, px); return; }
        doc.Add(o);
        Ctx.Select(doc.Objects[^1]);
    }

    public void OnKey(Key key)
    {
        if (key == Key.Delete) Ctx.DeleteSelection();
    }

    public void Deactivate()
    {
        _start = null;
        Ghost(null);
    }

    void Ghost(IEditorObject? o) => ShowGhost(Ctx, o);

    /// <summary>Aperçu d'un objet en cours de tracé ou de déplacement (partagé avec l'outil Sélection).</summary>
    public static void ShowGhost(EditorContext ctx, IEditorObject? o)
    {
        switch (o)
        {
            case null:
                ctx.ShowGhost(null, default);
                ctx.ShowPreview(null);
                break;
            case HighlightObject h: // teinte : un aplat de la couleur, semi-transparent
                ctx.ShowGhost(Solid(h.Color), h.Rect, 0.45);
                break;
            case ImageObject img: // le morceau d'image lui-même, à sa nouvelle place
                ctx.ShowGhost(ImageConvert.ToBitmapSource(img.Pixels), img.Rect, 0.85);
                break;
            case EraserObject e: // la gomme se montre comme un trait gris translucide
                ctx.ShowGhost(VectorRenderer.Preview(new PenObject(e.Points, new PenStyle(0xFF808080, e.Size, 100))), e.Bounds, 0.5);
                break;
            case ShapeObject or ArrowObject or StepObject or PenObject or TextObject or CalloutObject or StampObject:
                ctx.ShowGhost(VectorRenderer.Preview(o), o.Bounds, Opacity(o) / 100.0);
                break;
            default:
                ctx.ShowPreview(o.Bounds);
                break;
        }
    }

    static int Opacity(IEditorObject o) => o switch
    {
        ShapeObject s => s.Style.Opacity,
        ArrowObject a => a.Style.Opacity,
        StepObject s => s.Style.Opacity,
        PenObject p => p.Style.Opacity,
        TextObject t => t.Style.Opacity,
        CalloutObject c => c.Style.Opacity,
        _ => 100,
    };

    static BitmapSource Solid(uint bgra)
    {
        var bmp = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, BitConverter.GetBytes(bgra | 0xFF000000), 4);
        bmp.Freeze();
        return bmp;
    }
}

static class Palette
{
    public static readonly (string, uint)[] Strong =
    [
        ("Rouge", 0xFFE53935), ("Orange", 0xFFFB8C00), ("Jaune", 0xFFFDD835), ("Vert", 0xFF43A047),
        ("Bleu", 0xFF1E88E5), ("Violet", 0xFF8E24AA), ("Noir", 0xFF000000), ("Blanc", 0xFFFFFFFF),
    ];
    public static readonly (string, uint)[] WithNone = [("Aucun", 0x00000000), .. Strong];
    public static readonly (string, uint)[] Highlighter =
    [
        ("Jaune", 0xFFFFEB3B), ("Vert", 0xFFB2FF59), ("Rose", 0xFFFF80AB), ("Bleu", 0xFF80D8FF), ("Orange", 0xFFFFCC80),
    ];
}

// ---------------- Flèche ----------------

sealed class ArrowTool(EditorContext ctx, ArrowOptionsPanel options) : DragCreateTool(ctx)
{
    public override string Name => "Flèche";
    public override string IconKey => "IconArrow";
    public override FrameworkElement Options => options;

    protected override IEditorObject? Create(PointI a, PointI b)
    {
        int dx = b.X - a.X, dy = b.Y - a.Y;
        return dx * dx + dy * dy < 25 ? null : new ArrowObject(a, b, Ctx.Settings.Arrow);
    }
}

sealed class ArrowOptionsPanel : StyleOptionsPanel<ArrowStyle>
{
    public ArrowOptionsPanel(EditorContext ctx) : base(ctx)
    {
        var d = ArrowStyle.Default;
        QuickStylesRow([d, d with { Color = 0xFF1E88E5 }, d with { Color = 0xFF43A047 }, d with { Color = 0xFF000000 },
                        d with { Thickness = 9 }, d with { Dashed = true }, d with { Ends = ArrowEnds.Both, Color = 0xFF1E88E5 }, d with { Ends = ArrowEnds.None, Color = 0xFFFB8C00 }],
            s => new ArrowObject(new PointI(4, 34), new PointI(34, 4), s with { Thickness = Math.Min(s.Thickness, 6), Shadow = false }));
        ColorRow("Couleur", Palette.Strong, s => s.Color, (s, c) => s with { Color = c });
        SliderRow("Épaisseur", 1, 30, " px", s => s.Thickness, (s, v) => s with { Thickness = v });
        SegmentRow("Bouts", [("Ligne", ArrowEnds.None), ("→", ArrowEnds.End), ("↔", ArrowEnds.Both)], 3, s => s.Ends, (s, v) => s with { Ends = v });
        SwitchRow("Pointillés", s => s.Dashed, (s, v) => s with { Dashed = v });
        SliderRow("Opacité", 10, 100, " %", s => s.Opacity, (s, v) => s with { Opacity = v });
        SwitchRow("Ombre", s => s.Shadow, (s, v) => s with { Shadow = v });
        Sync();
    }

    protected override ArrowStyle Default { get => Ctx.Settings.Arrow; set => Ctx.Settings.Arrow = value; }
    protected override ArrowStyle? StyleOf(IEditorObject o) => (o as ArrowObject)?.Style;
    protected override IEditorObject WithStyle(IEditorObject o, ArrowStyle s) => ((ArrowObject)o) with { Style = s };
}

// ---------------- Forme ----------------

sealed class ShapeTool(EditorContext ctx, ShapeOptionsPanel options) : DragCreateTool(ctx)
{
    public override string Name => "Forme";
    public override string IconKey => "IconShape";
    public override FrameworkElement Options => options;

    protected override IEditorObject? Create(PointI a, PointI b)
    {
        var r = RectI.FromPoints(a.X, a.Y, b.X, b.Y);
        return r.Width < 3 || r.Height < 3 ? null : new ShapeObject(r, Ctx.Settings.Shape);
    }
}

sealed class ShapeOptionsPanel : StyleOptionsPanel<ShapeStyle>
{
    public ShapeOptionsPanel(EditorContext ctx) : base(ctx)
    {
        var d = ShapeStyle.Default;
        QuickStylesRow([d, d with { Stroke = 0xFF1E88E5 }, d with { Stroke = 0xFF43A047 }, d with { Stroke = 0xFF000000 },
                        d with { Kind = ShapeKind.Ellipse }, d with { Kind = ShapeKind.RoundedRectangle, Stroke = 0xFF1E88E5 },
                        d with { Stroke = 0, Fill = 0x66FFEB3B }, d with { Stroke = 0xFF000000, Fill = 0xFFFFFFFF, Thickness = 2 }],
            s => new ShapeObject(new RectI(4, 8, 30, 22), s with { Thickness = Math.Min(s.Thickness, 4), Shadow = false }));
        SegmentRow("Forme", [("Rectangle", ShapeKind.Rectangle), ("Arrondi", ShapeKind.RoundedRectangle), ("Ellipse", ShapeKind.Ellipse)], 3,
            s => s.Kind, (s, v) => s with { Kind = v });
        ColorRow("Contour", Palette.WithNone, s => s.Stroke, (s, c) => s with { Stroke = c });
        ColorRow("Remplissage", Palette.WithNone, s => s.Fill, (s, c) => s with { Fill = c });
        SliderRow("Épaisseur", 1, 30, " px", s => s.Thickness, (s, v) => s with { Thickness = v });
        SliderRow("Opacité", 10, 100, " %", s => s.Opacity, (s, v) => s with { Opacity = v });
        SwitchRow("Ombre", s => s.Shadow, (s, v) => s with { Shadow = v });
        Sync();
    }

    protected override ShapeStyle Default { get => Ctx.Settings.Shape; set => Ctx.Settings.Shape = value; }
    protected override ShapeStyle? StyleOf(IEditorObject o) => (o as ShapeObject)?.Style;
    protected override IEditorObject WithStyle(IEditorObject o, ShapeStyle s) => ((ShapeObject)o) with { Style = s };
}

// ---------------- Surligneur ----------------

sealed class HighlightTool(EditorContext ctx, HighlightOptionsPanel options) : DragCreateTool(ctx)
{
    public override string Name => "Surligneur";
    public override string IconKey => "IconHighlight";
    public override FrameworkElement Options => options;

    protected override IEditorObject? Create(PointI a, PointI b)
    {
        var r = RectI.FromPoints(a.X, a.Y, b.X, b.Y).Intersect(Ctx.Document!.Base.Bounds);
        return r.Width < 3 || r.Height < 3 ? null : new HighlightObject(r, Ctx.Settings.HighlightColor);
    }
}

/// <summary>Le style du surligneur est sa seule couleur ; on l'enveloppe pour réutiliser le panneau commun.</summary>
sealed record HighlightStyle(uint Color);

sealed class HighlightOptionsPanel : StyleOptionsPanel<HighlightStyle>
{
    public HighlightOptionsPanel(EditorContext ctx) : base(ctx)
    {
        ColorRow("Couleur", Palette.Highlighter, s => s.Color, (s, c) => s with { Color = c });
        Sync();
    }

    protected override HighlightStyle Default { get => new(Ctx.Settings.HighlightColor); set => Ctx.Settings.HighlightColor = value.Color; }
    protected override HighlightStyle? StyleOf(IEditorObject o) => o is HighlightObject h ? new(h.Color) : null;
    protected override IEditorObject WithStyle(IEditorObject o, HighlightStyle s) => ((HighlightObject)o) with { Color = s.Color };
}
