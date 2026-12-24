using System.Windows;
using System.Windows.Input;
using CaptureLE.Core;

namespace CaptureLE.Editor;

/// <summary>Texte saisi directement dans l'image. Clic = zone qui s'élargit avec le texte ; glisser = largeur fixe avec retour à la ligne.
/// Clic ailleurs, Échap ou changement d'outil = validé. Clic sur un texte existant = le modifier.</summary>
sealed class TextTool : ITool
{
    readonly EditorContext _ctx;
    readonly TextOptionsPanel _options;
    readonly InlineTextEditor _editor;
    PointI? _start;
    TextObject? _editing;   // zone en cours de saisie (position, largeur)
    TextObject? _original;  // texte existant qu'on modifie, null pour un nouveau

    public TextTool(EditorContext ctx, TextOptionsPanel options)
    {
        _ctx = ctx;
        _options = options;
        _editor = new InlineTextEditor(ctx);
        options.Applied += () => { if (_editing != null) _editor.Restyle(_editing.Rect, _editing.AutoWidth, _ctx.Settings.Text); };
    }

    public string Name => "Texte";
    public string IconKey => "IconText";
    public FrameworkElement Options => _options;
    public Cursor Cursor => Cursors.IBeam;

    public void OnMouseDown(PointI px)
    {
        if (_editor.IsOpen) { Commit(); return; } // clic hors de la zone : on valide
        if (_ctx.Document is not { } doc || !doc.Base.Bounds.Contains(px)) return;
        var hit = doc.Objects.OfType<TextObject>().LastOrDefault(t => t.Rect.Contains(px));
        if (hit != null) { Edit(hit); return; }
        _start = px;
    }

    public void OnMouseMove(PointI px)
    {
        if (_start is { } s) _ctx.ShowPreview(RectI.FromPoints(s.X, s.Y, px.X, px.Y));
    }

    public void OnMouseUp(PointI px)
    {
        _ctx.ShowPreview(null);
        if (_start is not { } s) return;
        _start = null;
        var r = RectI.FromPoints(s.X, s.Y, px.X, px.Y);
        bool click = r.Width < 12;
        Begin(new TextObject(click ? new RectI(s.X, s.Y, 0, 0) : r, "", _ctx.Settings.Text, AutoWidth: click), null);
    }

    public void OnKey(Key key)
    {
        if (key == Key.Delete && !_editor.IsOpen) _ctx.DeleteSelection();
    }

    public void Deactivate()
    {
        _start = null;
        _ctx.ShowPreview(null);
        Commit();
    }

    /// <summary>Rouvre un texte existant pour le modifier (clic avec cet outil, ou double-clic avec Sélection).</summary>
    public void Edit(TextObject t)
    {
        _ctx.Settings.Text = t.Style; // le panneau montre et modifie le style de ce texte
        _ctx.SaveSettings();
        Begin(t, t);
    }

    void Begin(TextObject t, TextObject? original)
    {
        _editor.Commit();
        if (_ctx.Document is not { } doc) return;
        _editing = t;
        _original = original;
        _ctx.Select(null);
        if (original != null) doc.SetHidden(original); // on n'affiche que la zone de saisie
        _editor.Open(t.Rect, t.AutoWidth, t.Text, _ctx.Settings.Text, Finish);
    }

    public void Commit() => _editor.Commit();

    /// <summary>Ajoute, modifie ou supprime le texte (un texte vidé est supprimé).</summary>
    void Finish(string text)
    {
        var original = _original;
        var editing = _editing;
        _editing = _original = null;
        if (editing == null || _ctx.Document is not { } doc) return;
        if (original != null) doc.SetHidden(null);
        if (original != null && !doc.Objects.Any(o => ReferenceEquals(o, original))) original = null; // supprimé entre-temps : on recrée

        var result = TextObject.Fit(editing with { Text = text, Style = _ctx.Settings.Text });
        if (result.IsBlank)
        {
            if (original != null) doc.Remove(original);
            return;
        }
        _ctx.Select(original == null ? doc.Add(result) : result.Equals(original) ? original : doc.Replace(original, result));
    }
}

sealed class TextOptionsPanel : StyleOptionsPanel<TextStyle>
{
    static readonly string[] Fonts = ["Segoe UI", "Arial", "Calibri", "Verdana", "Georgia", "Times New Roman", "Consolas", "Comic Sans MS"];

    public TextOptionsPanel(EditorContext ctx) : base(ctx)
    {
        var d = TextStyle.Default;
        QuickStylesRow([d, d with { Color = 0xFF000000, Bold = false }, d with { Color = 0xFF1E88E5 }, d with { Color = 0xFFFFFFFF, Outline = true },
                        d with { Color = 0xFF000000, Background = 0xFFFDD835 }, d with { Color = 0xFFFFFFFF, Background = 0xFFE53935 },
                        d with { Color = 0xFFFFFFFF, Background = 0xFF000000 }, d with { Color = 0xFFE53935, Outline = true }],
            s => TextObject.Fit(new TextObject(new RectI(0, 0, 0, 0), "Abc", s with { Size = 18, Shadow = false }, AutoWidth: true)));
        ComboRow("Police", Fonts, s => s.Font, (s, v) => s with { Font = v });
        SliderRow("Taille", 8, 150, " px", s => s.Size, (s, v) => s with { Size = v });
        SwitchRow("Gras", s => s.Bold, (s, v) => s with { Bold = v });
        SwitchRow("Italique", s => s.Italic, (s, v) => s with { Italic = v });
        SegmentRow("Alignement", [("Gauche", TextAlign.Left), ("Centre", TextAlign.Center), ("Droite", TextAlign.Right)], 3,
            s => s.Align, (s, v) => s with { Align = v });
        ColorRow("Couleur", Palette.Strong, s => s.Color, (s, c) => s with { Color = c });
        ColorRow("Fond", Palette.WithNone, s => s.Background, (s, c) => s with { Background = c });
        SwitchRow("Contour des lettres", s => s.Outline, (s, v) => s with { Outline = v });
        SwitchRow("Ombre", s => s.Shadow, (s, v) => s with { Shadow = v });
        SliderRow("Opacité", 10, 100, " %", s => s.Opacity, (s, v) => s with { Opacity = v });
        Sync();
    }

    protected override TextStyle Default { get => Ctx.Settings.Text; set => Ctx.Settings.Text = value; }
    protected override TextStyle? StyleOf(IEditorObject o) => (o as TextObject)?.Style;
    // Changer la taille ou la police change la hauteur : on recalcule la zone.
    protected override IEditorObject WithStyle(IEditorObject o, TextStyle s) => TextObject.Fit(((TextObject)o) with { Style = s });
}
