using System.Globalization;
using System.Windows;
using System.Windows.Media;
using CaptureLE.Core;

namespace CaptureLE.Editor;

/// <summary>Dessin vectoriel des tampons, sur une grille 24×24 mise à l'échelle.</summary>
static class StampRenderer
{
    static readonly (StampKind Kind, string Name)[] Names =
    [
        (StampKind.Check, "Validé"), (StampKind.Cross, "Refusé"), (StampKind.Warning, "Attention"), (StampKind.Info, "Information"),
        (StampKind.Question, "Question"), (StampKind.Exclamation, "Important"), (StampKind.Star, "Étoile"), (StampKind.Heart, "Cœur"),
        (StampKind.ArrowRight, "Flèche"), (StampKind.Plus, "Ajouter"),
    ];

    public static string NameOf(StampKind k) => Names.First(n => n.Kind == k).Name;
    public static StampKind[] All => [.. Names.Select(n => n.Kind)];

    static Brush B(uint c) => new SolidColorBrush(StepRenderer.ToColor(c));

    public static void Draw(DrawingContext dc, StampKind kind)
    {
        var white = new Pen(Brushes.White, 2.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        void Disc(uint c) => dc.DrawEllipse(B(c), null, new Point(12, 12), 11, 11);
        void Glyph(string s, Brush brush)
        {
            var ft = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal), 15, brush, 1.0);
            dc.DrawText(ft, new Point(12 - ft.Width / 2, 12.5 - ft.Height / 2));
        }
        switch (kind)
        {
            case StampKind.Check: Disc(0xFF43A047); dc.DrawGeometry(null, white, Geometry.Parse("M6.5,12.5 L10.5,16.5 L17.5,8.5")); break;
            case StampKind.Cross: Disc(0xFFE53935); dc.DrawGeometry(null, white, Geometry.Parse("M8,8 L16,16 M16,8 L8,16")); break;
            case StampKind.Plus: Disc(0xFF43A047); dc.DrawGeometry(null, white, Geometry.Parse("M12,6.5 V17.5 M6.5,12 H17.5")); break;
            case StampKind.Info: Disc(0xFF1E88E5); Glyph("i", Brushes.White); break;
            case StampKind.Question: Disc(0xFF8E24AA); Glyph("?", Brushes.White); break;
            case StampKind.Exclamation: Disc(0xFFFB8C00); Glyph("!", Brushes.White); break;
            case StampKind.Warning:
                dc.DrawGeometry(B(0xFFFDD835), new Pen(B(0xFF5D4037), 1.2) { LineJoin = PenLineJoin.Round }, Geometry.Parse("M12,1.5 L23,21.5 H1 Z"));
                dc.PushTransform(new TranslateTransform(0, 3));
                Glyph("!", B(0xFF3E2723));
                dc.Pop();
                break;
            case StampKind.Star:
                dc.DrawGeometry(B(0xFFFDD835), new Pen(B(0xFFFB8C00), 1.2) { LineJoin = PenLineJoin.Round },
                    Geometry.Parse("M12,1.5 L15,8.6 L22.6,9.2 L16.8,14.2 L18.6,21.6 L12,17.6 L5.4,21.6 L7.2,14.2 L1.4,9.2 L9,8.6 Z"));
                break;
            case StampKind.Heart:
                dc.DrawGeometry(B(0xFFE53935), null, Geometry.Parse("M12,21 C5,16 1.5,12.5 1.5,8 C1.5,4.8 4,2.5 7,2.5 C9.2,2.5 11,3.8 12,5.6 C13,3.8 14.8,2.5 17,2.5 C20,2.5 22.5,4.8 22.5,8 C22.5,12.5 19,16 12,21 Z"));
                break;
            case StampKind.ArrowRight:
                dc.DrawGeometry(B(0xFF1E88E5), null, Geometry.Parse("M2,8.5 H13 V3.5 L22.5,12 L13,20.5 V15.5 H2 Z"));
                break;
        }
    }

    public static PixelBuffer Rasterize(StampObject s)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(s.Rect.Width / 24.0, s.Rect.Height / 24.0));
            Draw(dc, s.Kind);
            dc.Pop();
        }
        return VectorRenderer.ToBuffer(visual, s.Bounds, false, 0);
    }

    public static ImageSource Preview(StampKind k) => ImageConvert.ToBitmapSource(Rasterize(new StampObject(new RectI(0, 0, 32, 32), k)));
}

sealed class StampTool(EditorContext ctx, StampOptionsPanel options) : DragCreateTool(ctx)
{
    public override string Name => "Tampon";
    public override string IconKey => "IconStamp";
    public override FrameworkElement Options => options;
    public override bool InMoreMenu => true;

    /// <summary>Clic = tampon centré sur le clic, à la taille réglée ; glisser = taille choisie.</summary>
    protected override IEditorObject? Create(PointI a, PointI b)
    {
        var r = RectI.FromPoints(a.X, a.Y, b.X, b.Y);
        int size = Math.Max(r.Width, r.Height);
        var s = Ctx.Settings.Stamp;
        return size < 10
            ? new StampObject(new RectI(a.X - s.Size / 2, a.Y - s.Size / 2, s.Size, s.Size), s.Kind)
            : new StampObject(new RectI(r.X, r.Y, size, size), s.Kind);
    }
}

sealed class StampOptionsPanel : StyleOptionsPanel<StampStyle>
{
    public StampOptionsPanel(EditorContext ctx) : base(ctx)
    {
        ChoiceGridRow("Tampons", [.. StampRenderer.All.Select(k => (k, StampRenderer.Preview(k), StampRenderer.NameOf(k)))], 4,
            s => s.Kind, (s, v) => s with { Kind = v });
        SliderRow("Taille", 16, 256, " px", s => s.Size, (s, v) => s with { Size = v });
        Sync();
    }

    protected override StampStyle Default { get => Ctx.Settings.Stamp; set => Ctx.Settings.Stamp = value; }
    protected override StampStyle? StyleOf(IEditorObject o) => o is StampObject s ? new(s.Kind, s.Rect.Width) : null;
    protected override IEditorObject WithStyle(IEditorObject o, StampStyle s) =>
        o is StampObject st ? st with { Kind = s.Kind, Rect = st.Rect with { Width = s.Size, Height = s.Size } } : o;
}

/// <summary>Effets de toute l'image : bordure, bords déchirés, noir et blanc, filigrane, ombre portée (à l'export).</summary>
sealed class EffectsTool(EditorContext ctx) : PanelTool(ctx)
{
    readonly EffectsOptionsPanel _panel = new(ctx);
    public override string Name => "Effets";
    public override string IconKey => "IconEffects";
    public override FrameworkElement Options { get { _panel.Refresh(); return _panel; } }
}

sealed class EffectsOptionsPanel : StyleOptionsPanel<ImageEffects>
{
    public EffectsOptionsPanel(EditorContext ctx) : base(ctx)
    {
        SliderRow("Bordure", 0, 40, " px", s => s.BorderWidth, (s, v) => s with { BorderWidth = v });
        ColorRow("Couleur de la bordure", Palette.Strong, s => s.BorderColor, (s, c) => s with { BorderColor = c });
        SegmentRow("Bords déchirés", [("Aucun", TornEdges.None), ("Bas", TornEdges.Bottom), ("Droite", TornEdges.Right),
            ("Bas + droite", TornEdges.BottomRight), ("Tous", TornEdges.All)], 3, s => s.Torn, (s, v) => s with { Torn = v });
        SwitchRow("Noir et blanc", s => s.Grayscale, (s, v) => s with { Grayscale = v });
        TextRow("Filigrane", s => s.Watermark, (s, v) => s with { Watermark = v });
        SwitchRow("Ombre portée (export)", s => s.Shadow, (s, v) => s with { Shadow = v });
        Sync();
    }

    public void Refresh() => Sync();

    // Les effets appartiennent à la capture ouverte (annulables), pas aux réglages de l'app.
    protected override ImageEffects Default
    {
        get => Ctx.Document?.Effects ?? ImageEffects.None;
        set => Ctx.Document?.SetEffects(value);
    }
    protected override ImageEffects? StyleOf(IEditorObject o) => null;
    protected override IEditorObject WithStyle(IEditorObject o, ImageEffects s) => o;
}
