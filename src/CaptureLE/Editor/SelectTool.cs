using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CaptureLE.Core;

namespace CaptureLE.Editor;

/// <summary>Sélectionner, déplacer, redimensionner (coins des rectangles, bouts des flèches) et supprimer des objets.
/// Le panneau de droite montre les réglages de l'objet sélectionné.</summary>
sealed class SelectTool : ITool
{
    enum Drag { None, Move, Resize, ArrowStart, ArrowEnd, CalloutTail }

    readonly EditorContext _ctx;
    readonly Func<IEditorObject?, FrameworkElement?> _panelFor;
    readonly ContentControl _options = new();
    bool _active;
    Drag _drag;
    PointI _start;
    PointI _anchor; // poignée opposée pendant un redimensionnement
    RectI _rect0;   // rectangle au début du redimensionnement
    int _handle;    // index de la poignée saisie (voir EditorContext.Handles)
    IEditorObject? _candidate;

    public SelectTool(EditorContext ctx, Func<IEditorObject?, FrameworkElement?> panelFor)
    {
        _ctx = ctx;
        _panelFor = panelFor;
        ctx.SelectionChanged += () => { if (_active) _options.Content = _panelFor(_ctx.Selected); };
    }

    public string Name => "Sélection";
    public string IconKey => "IconSelect";
    public Cursor Cursor => Cursors.Arrow;

    public FrameworkElement Options
    {
        get
        {
            _active = true;
            _options.Content = _panelFor(_ctx.Selected);
            return _options;
        }
    }

    /// <summary>Index de la poignée de redimensionnement de l'objet sélectionné sous le point (voir EditorContext.Handles), sinon null.</summary>
    internal int? HandleAt(PointI px)
    {
        RectI? body = _ctx.Selected switch { IRectObject r => r.Rect, StepObject s => s.Bounds, _ => null };
        if (body is not { } rect) return null;
        var handles = EditorContext.Handles(rect);
        for (int i = 0; i < 8; i++) if (Near(px, handles[i])) return i;
        return null;
    }

    /// <summary>Curseur de redimensionnement selon la poignée (voir EditorContext.Handles).</summary>
    internal static Cursor? HandleCursor(int? i) => i switch
    {
        0 or 7 => Cursors.SizeNWSE,
        2 or 5 => Cursors.SizeNESW,
        1 or 6 => Cursors.SizeNS,
        3 or 4 => Cursors.SizeWE,
        _ => null,
    };

    public void OnHover(PointI? px)
    {
        if (px is not { } p || _ctx.Document is not { } doc) { _ctx.SetCursor(null); return; }
        Cursor? c = HandleCursor(HandleAt(p));
        if (c == null && (_ctx.Selected is CalloutObject bubble && Near(p, bubble.Tail) || _ctx.Selected is ArrowObject a && (Near(p, a.Start) || Near(p, a.End))))
            c = Cursors.Cross;
        c ??= HitTest(doc, p) is IMovable ? Cursors.SizeAll : null;
        _ctx.SetCursor(c);
    }

    public void OnMouseDown(PointI px)
    {
        _drag = Drag.None;
        _candidate = null;
        if (_ctx.Document is not { } doc) return;
        _start = px;

        // Poignées de l'objet déjà sélectionné.
        if (_ctx.Selected is CalloutObject bubble && Near(px, bubble.Tail)) { _drag = Drag.CalloutTail; return; }
        RectI? body = _ctx.Selected switch { IRectObject r => r.Rect, StepObject s => s.Bounds, _ => null };
        if (body is { } rect)
        {
            var handles = EditorContext.Handles(rect);
            for (int i = 0; i < 8; i++)
                if (Near(px, handles[i]))
                {
                    _drag = Drag.Resize;
                    _rect0 = rect;
                    _handle = i;
                    _anchor = handles[7 - i];
                    return;
                }
        }
        if (_ctx.Selected is ArrowObject a)
        {
            if (Near(px, a.Start)) { _drag = Drag.ArrowStart; return; }
            if (Near(px, a.End)) { _drag = Drag.ArrowEnd; return; }
        }

        var hit = HitTest(doc, px);
        _ctx.Select(hit);
        if (hit is IMovable) _drag = Drag.Move;
    }

    public void OnMouseMove(PointI px)
    {
        if (_drag == Drag.None || _ctx.Selected is not { } o) return;
        if (_ctx.Document is { Hidden: null } d && px != _start) { d.SetHidden(o); _ctx.SelectionHidden = true; } // l'original disparaît, seul l'aperçu suit la souris
        _candidate = _drag switch
        {
            Drag.Move => ((IMovable)o).Offset(px.X - _start.X, px.Y - _start.Y),
            Drag.Resize => ResizeTo(o, px),
            Drag.ArrowStart => (ArrowObject)o with { Start = px },
            Drag.ArrowEnd => (ArrowObject)o with { End = px },
            Drag.CalloutTail => (CalloutObject)o with { Tail = px },
            _ => null,
        };
        DragCreateTool.ShowGhost(_ctx, _candidate);
    }

    public void OnMouseUp(PointI px)
    {
        DragCreateTool.ShowGhost(_ctx, null);
        { _ctx.Document?.SetHidden(null); _ctx.SelectionHidden = false; }
        var drag = _drag;
        _drag = Drag.None;
        if (drag == Drag.None || _candidate is not { } next || _ctx.Selected is not { } current || _ctx.Document is not { } doc || px == _start) return;
        next = Clamp(next, doc.Base.Bounds);
        if (next is null) return;
        _ctx.Select(doc.Replace(current, next));
    }

    public void OnKey(Key key)
    {
        if (key == Key.Delete) _ctx.DeleteSelection();
    }

    public void Deactivate()
    {
        _active = false;
        _options.Content = null; // libère les panneaux partagés pour l'outil suivant
        _drag = Drag.None;
        DragCreateTool.ShowGhost(_ctx, null);
        _ctx.SetCursor(null);
        { _ctx.Document?.SetHidden(null); _ctx.SelectionHidden = false; }
    }

    /// <summary>Objet redimensionné par la poignée _handle : un coin bouge les deux axes, une arête un seul ; les formes carrées restent carrées.</summary>
    IEditorObject ResizeTo(IEditorObject o, PointI px)
    {
        bool square = o is StampObject or MagnifyObject { Style.Circle: true };
        bool vertical = _handle is 1 or 6, horizontal = _handle is 3 or 4; // arête haut/bas, arête gauche/droite
        RectI r;
        if (square && (vertical || horizontal))
        {
            int size = vertical ? Math.Abs(px.Y - _anchor.Y) : Math.Abs(px.X - _anchor.X);
            int cx = _rect0.X + _rect0.Width / 2, cy = _rect0.Y + _rect0.Height / 2;
            r = vertical ? new RectI(cx - size / 2, Math.Min(px.Y, _anchor.Y), size, size)
                         : new RectI(Math.Min(px.X, _anchor.X), cy - size / 2, size, size);
        }
        else if (square) r = SquareFrom(_anchor, px);
        else r = RectI.FromPoints(_anchor.X, _anchor.Y, px.X, px.Y);
        if (vertical && !square) r = r with { X = _rect0.X, Width = _rect0.Width };
        if (horizontal && !square) r = r with { Y = _rect0.Y, Height = _rect0.Height };
        if (o is StepObject s) // mise à l'échelle autour de la poignée opposée
        {
            double k = vertical ? (double)r.Height / _rect0.Height : horizontal ? (double)r.Width / _rect0.Width
                : Math.Max((double)r.Width / _rect0.Width, (double)r.Height / _rect0.Height);
            k = Math.Max(k, 12.0 / s.Style.Size);
            return s with
            {
                Center = new PointI((int)Math.Round(_anchor.X + (s.Center.X - _anchor.X) * k), (int)Math.Round(_anchor.Y + (s.Center.Y - _anchor.Y) * k)),
                Style = s.Style with { Size = (int)Math.Round(s.Style.Size * k) },
            };
        }
        return ((IRectObject)o).WithRect(r);
    }

    /// <summary>Carré tiré depuis le coin fixe vers la souris (tampons, loupes rondes).</summary>
    internal static RectI SquareFrom(PointI anchor, PointI p)
    {
        int size = Math.Max(Math.Abs(p.X - anchor.X), Math.Abs(p.Y - anchor.Y));
        return new RectI(p.X < anchor.X ? anchor.X - size : anchor.X, p.Y < anchor.Y ? anchor.Y - size : anchor.Y, size, size);
    }

    bool Near(PointI p, PointI handle) => Math.Abs(p.X - handle.X) <= _ctx.Handle && Math.Abs(p.Y - handle.Y) <= _ctx.Handle;

    /// <summary>Garde les objets exploitables : flous et surligneurs dans l'image, rectangles d'au moins 3 px, pastilles au centre dans l'image.</summary>
    static IEditorObject? Clamp(IEditorObject o, RectI image) => o switch
    {
        BlurObject or HighlightObject => ((IRectObject)o).Rect.Intersect(image) is { Width: >= 3, Height: >= 3 } r ? ((IRectObject)o).WithRect(r) : null,
        CalloutObject c => VectorRenderer.FitCallout(c), // rétrécie : la bulle s'agrandit pour garder tout le texte
        IRectObject r => r.Rect is { Width: >= 3, Height: >= 3 } ? o : null,
        _ => o,
    };

    /// <summary>Objet le plus haut sous le point : flèche sur son trait, remplissage sur ses pixels, le reste dans son cadre.</summary>
    static IEditorObject? HitTest(CaptureDocument doc, PointI p)
    {
        for (int i = doc.Objects.Count - 1; i >= 0; i--)
        {
            var o = doc.Objects[i];
            if (!o.Bounds.Contains(p)) continue;
            if (o is ArrowObject a && !a.IsNear(p)) continue;
            if (o is PenObject pen && !pen.IsNear(p)) continue;
            if (o is EraserObject er && !er.IsNear(p)) continue;
            if (o is FillObject f && !f.Mask[p.Y * doc.Base.Width + p.X]) continue;
            return o;
        }
        return null;
    }
}
