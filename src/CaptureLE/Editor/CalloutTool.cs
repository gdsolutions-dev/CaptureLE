using System.Windows;
using System.Windows.Input;
using CaptureLE.Core;

namespace CaptureLE.Editor;

/// <summary>Légende : glisser = taille de la bulle (clic = taille par défaut), puis saisie du texte dedans.
/// La pointe se règle avec l'outil Sélection (poignée au bout). Clic sur une bulle existante = modifier son texte.</summary>
sealed class CalloutTool : ITool
{
    readonly EditorContext _ctx;
    readonly CalloutOptionsPanel _options;
    readonly InlineTextEditor _editor;
    PointI? _start;
    CalloutObject? _editing, _original;

    public CalloutTool(EditorContext ctx, CalloutOptionsPanel options)
    {
        _ctx = ctx;
        _options = options;
        _editor = new InlineTextEditor(ctx);
        options.Applied += () =>
        {
            if (_editing == null) return;
            _editing = _editing with { Style = _ctx.Settings.Callout };
            ShowBubble();
        };
    }

    public string Name => "Légende";
    public string IconKey => "IconCallout";
    public FrameworkElement Options => _options;
    public Cursor Cursor => Cursors.Cross;

    public void OnMouseDown(PointI px)
    {
        if (_editor.IsOpen) { Commit(); return; }
        if (_ctx.Document is not { } doc || !doc.Base.Bounds.Contains(px)) return;
        var hit = doc.Objects.OfType<CalloutObject>().LastOrDefault(c => c.Rect.Contains(px));
        if (hit != null) { Edit(hit); return; }
        _start = px;
    }

    public void OnMouseMove(PointI px)
    {
        if (_start is { } s) DragCreateTool.ShowGhost(_ctx, NewBubble(s, px));
    }

    public void OnMouseUp(PointI px)
    {
        DragCreateTool.ShowGhost(_ctx, null);
        if (_start is not { } s) return;
        _start = null;
        Begin(NewBubble(s, px), null);
    }

    CalloutObject NewBubble(PointI a, PointI b)
    {
        var r = RectI.FromPoints(a.X, a.Y, b.X, b.Y);
        if (r.Width < 20 || r.Height < 20) r = new RectI(a.X, a.Y, 240, 90); // simple clic : taille par défaut
        return new CalloutObject(r, CalloutObject.DefaultTail(r), "", _ctx.Settings.Callout);
    }

    public void OnKey(Key key)
    {
        if (key == Key.Delete && !_editor.IsOpen) _ctx.DeleteSelection();
    }

    public void Deactivate()
    {
        _start = null;
        Commit();
        DragCreateTool.ShowGhost(_ctx, null);
    }

    public void Edit(CalloutObject c)
    {
        _ctx.Settings.Callout = c.Style;
        _ctx.SaveSettings();
        Begin(c, c);
    }

    void Begin(CalloutObject c, CalloutObject? original)
    {
        _editor.Commit();
        if (_ctx.Document is not { } doc) return;
        _editing = c;
        _original = original;
        _ctx.Select(null);
        if (original != null) doc.SetHidden(original);
        ShowBubble();
        _editor.Open(c.Rect, false, c.Text, c.Style.InnerText, Finish);
        _editor.Restyle(c.Rect, false, c.Style.InnerText, transparent: true);
    }

    /// <summary>Pendant la saisie, la bulle (sans texte) est affichée sous la zone de saisie.</summary>
    void ShowBubble()
    {
        if (_editing == null) return;
        DragCreateTool.ShowGhost(_ctx, _editing with { Text = "" });
        _editor.Restyle(_editing.Rect, false, _editing.Style.InnerText, transparent: true);
    }

    public void Commit() => _editor.Commit();

    void Finish(string text)
    {
        var original = _original;
        var editing = _editing;
        _editing = _original = null;
        DragCreateTool.ShowGhost(_ctx, null);
        if (editing == null || _ctx.Document is not { } doc) return;
        if (original != null) doc.SetHidden(null);
        if (original != null && !doc.Objects.Any(o => ReferenceEquals(o, original))) original = null; // supprimé entre-temps : on recrée
        var result = VectorRenderer.FitCallout(editing with { Text = text, Style = _ctx.Settings.Callout });
        _ctx.Select(original == null ? doc.Add(result) : result.Equals(original) ? original : doc.Replace(original, result));
    }
}

sealed class CalloutOptionsPanel : StyleOptionsPanel<CalloutStyle>
{
    public CalloutOptionsPanel(EditorContext ctx) : base(ctx)
    {
        var d = CalloutStyle.Default;
        QuickStylesRow([d, d with { Stroke = 0xFF1E88E5 }, d with { Fill = 0xFFFDD835, Stroke = 0xFF000000 }, d with { Fill = 0xFF1E88E5, Stroke = 0, TextColor = 0xFFFFFFFF },
                        d with { Fill = 0xFFE53935, Stroke = 0, TextColor = 0xFFFFFFFF }, d with { Shape = CalloutShape.Ellipse },
                        d with { Shape = CalloutShape.Rectangle, Stroke = 0xFF000000 }, d with { Fill = 0xFF43A047, Stroke = 0, TextColor = 0xFFFFFFFF }],
            s => new CalloutObject(new RectI(2, 2, 34, 22), new PointI(8, 36), "", s with { Thickness = Math.Min(s.Thickness, 2), Shadow = false }));
        SegmentRow("Forme", [("Arrondie", CalloutShape.Rounded), ("Rectangle", CalloutShape.Rectangle), ("Ellipse", CalloutShape.Ellipse)], 3,
            s => s.Shape, (s, v) => s with { Shape = v });
        ColorRow("Remplissage", Palette.WithNone, s => s.Fill, (s, c) => s with { Fill = c });
        ColorRow("Contour", Palette.WithNone, s => s.Stroke, (s, c) => s with { Stroke = c });
        SliderRow("Épaisseur", 0, 20, " px", s => s.Thickness, (s, v) => s with { Thickness = v });
        ColorRow("Texte", Palette.Strong, s => s.TextColor, (s, c) => s with { TextColor = c });
        SliderRow("Taille du texte", 8, 120, " px", s => s.TextSize, (s, v) => s with { TextSize = v });
        SwitchRow("Gras", s => s.Bold, (s, v) => s with { Bold = v });
        SwitchRow("Ombre", s => s.Shadow, (s, v) => s with { Shadow = v });
        SliderRow("Opacité", 10, 100, " %", s => s.Opacity, (s, v) => s with { Opacity = v });
        Sync();
    }

    protected override CalloutStyle Default { get => Ctx.Settings.Callout; set => Ctx.Settings.Callout = value; }
    protected override CalloutStyle? StyleOf(IEditorObject o) => (o as CalloutObject)?.Style;
    protected override IEditorObject WithStyle(IEditorObject o, CalloutStyle s) => VectorRenderer.FitCallout(((CalloutObject)o) with { Style = s });
}
