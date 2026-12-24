using CaptureLE.Core;

namespace CaptureLE.Tests;

public class StampEffectsTests
{
    static PixelBuffer Solid(int w, int h, uint c)
    {
        var b = new PixelBuffer(w, h);
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) b.SetBgra(x, y, c);
        return b;
    }

    // --- Tampons ---

    [Fact]
    public void Stamp_IsSquareRect_Movable()
    {
        var s = new StampObject(new RectI(10, 10, 64, 64), StampKind.Check);
        Assert.Equal(new RectI(10, 10, 64, 64), s.Bounds);
        Assert.Equal(new RectI(15, 5, 64, 64), ((StampObject)s.Offset(5, -5)).Rect);
    }

    [Fact]
    public void Stamp_WithRect_StaysSquare() =>
        Assert.Equal(new RectI(0, 0, 50, 50), ((StampObject)new StampObject(new RectI(0, 0, 10, 10), StampKind.Star).WithRect(new RectI(0, 0, 50, 30))).Rect);

    // --- Effets d'image ---

    [Fact]
    public void Grayscale()
    {
        var img = Solid(2, 2, 0xFFFF0000);
        ImageEffects.None.With(grayscale: true).Apply(img);
        var p = img.GetBgra(0, 0);
        Assert.Equal(p & 0xFF, (p >> 8) & 0xFF);
        Assert.Equal(76u, p & 0xFF); // luminance du rouge pur ≈ 0.299 * 255
    }

    [Fact]
    public void Border_PaintsEdges()
    {
        var img = Solid(20, 20, 0xFFFFFFFF);
        (ImageEffects.None with { BorderWidth = 3, BorderColor = 0xFF0000FF }).Apply(img);
        Assert.Equal(0xFF0000FFu, img.GetBgra(1, 10));
        Assert.Equal(0xFF0000FFu, img.GetBgra(18, 18));
        Assert.Equal(0xFFFFFFFFu, img.GetBgra(10, 10));
    }

    [Fact]
    public void TornBottom_CutsBottomEdgeOnly()
    {
        var img = Solid(200, 100, 0xFFFFFFFF);
        (ImageEffects.None with { Torn = TornEdges.Bottom }).Apply(img);
        Assert.Contains(Enumerable.Range(0, 200), x => img.GetBgra(x, 99) >> 24 == 0);
        Assert.Equal(0xFFFFFFFFu, img.GetBgra(100, 0));                       // le haut est intact
        Assert.All(Enumerable.Range(0, 200), x => Assert.Equal(0xFFu, img.GetBgra(x, 50) >> 24));
    }

    [Fact]
    public void Export_WithShadow_IsLarger()
    {
        var doc = new CaptureDocument(Solid(100, 80, 0xFFFFFFFF));
        doc.SetEffects(ImageEffects.None with { Shadow = true });
        var e = doc.Export();
        Assert.True(e.Width > 100 && e.Height > 80);
        Assert.Equal((100, 80), (doc.Compose().Width, doc.Compose().Height)); // l'affichage garde la taille
    }

    [Fact]
    public void SetEffects_IsUndoable_AndApplied()
    {
        var doc = new CaptureDocument(Solid(4, 4, 0xFFFF0000));
        doc.SetEffects(ImageEffects.None.With(grayscale: true));
        Assert.Equal(76u, doc.Compose().GetBgra(0, 0) & 0xFF);
        doc.Undo();
        Assert.Equal(ImageEffects.None, doc.Effects);
        Assert.Equal(0xFFFF0000u, doc.Compose().GetBgra(0, 0));
    }

    [Fact]
    public void Watermark_UsesVectorText()
    {
        var previous = VectorRender.Rasterizer;
        var drawn = new List<string>();
        VectorRender.Rasterizer = o => { if (o is TextObject t) drawn.Add(t.Text); return new PixelBuffer(Math.Max(1, o.Bounds.Width), Math.Max(1, o.Bounds.Height)); };
        try
        {
            (ImageEffects.None with { Watermark = "CONFIDENTIEL" }).Apply(Solid(200, 100, 0xFFFFFFFF));
            Assert.Equal(new[] { "CONFIDENTIEL" }, drawn);
        }
        finally { VectorRender.Rasterizer = previous; }
    }
}
