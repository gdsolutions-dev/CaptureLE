using CaptureLE.Core;

namespace CaptureLE.Tests;

public class AnnotationTests
{
    static PixelBuffer Solid(int w, int h, uint c)
    {
        var b = new PixelBuffer(w, h);
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) b.SetBgra(x, y, c);
        return b;
    }

    // --- Surligneur : teinte (multiplication), ne masque pas le texte ---

    [Fact]
    public void Highlight_TintsWhite_KeepsBlack()
    {
        var img = Solid(2, 1, 0xFFFFFFFF);
        img.SetBgra(1, 0, 0xFF000000);
        new HighlightObject(new RectI(0, 0, 2, 1), 0xFFFFEB3B).Render(img);
        Assert.Equal(0xFFFFEB3Bu, img.GetBgra(0, 0)); // blanc -> jaune
        Assert.Equal(0xFF000000u, img.GetBgra(1, 0)); // texte noir intact
    }

    [Fact]
    public void Highlight_OnlyInsideRect_AndClipped()
    {
        var img = Solid(4, 1, 0xFFFFFFFF);
        new HighlightObject(new RectI(-5, 0, 7, 1), 0xFF00FF00).Render(img);
        Assert.Equal(0xFF00FF00u, img.GetBgra(1, 0));
        Assert.Equal(0xFFFFFFFFu, img.GetBgra(2, 0));
    }

    // --- Formes ---

    [Fact]
    public void Shape_Bounds_IncludeStroke()
    {
        var s = new ShapeObject(new RectI(10, 10, 40, 20), ShapeStyle.Default with { Thickness = 6, Shadow = false });
        Assert.Equal(new RectI(7, 7, 46, 26), s.Bounds);
    }

    [Fact]
    public void RectObjects_WithRect()
    {
        var r = new RectI(1, 2, 30, 40);
        Assert.Equal(r, ((IRectObject)new ShapeObject(new RectI(0, 0, 5, 5), ShapeStyle.Default).WithRect(r)).Rect);
        Assert.Equal(r, ((IRectObject)new HighlightObject(new RectI(0, 0, 5, 5), 0xFFFFEB3B).WithRect(r)).Rect);
        Assert.Equal(r, ((IRectObject)new BlurObject(new RectI(0, 0, 5, 5), BlurMode.Smooth, 50).WithRect(r)).Rect);
    }

    // --- Flèches ---

    [Fact]
    public void Arrow_Bounds_CoverBothEndsAndHead()
    {
        var a = new ArrowObject(new PointI(10, 50), new PointI(110, 50), ArrowStyle.Default with { Thickness = 4, Shadow = false });
        var b = a.Bounds;
        Assert.True(b.X <= 10 - 2 && b.Right >= 110 + 2);
        Assert.True(b.Y < 50 - a.HeadLength / 2.0 + 1 && b.Bottom > 50 + a.HeadLength / 2.0 - 1); // la pointe déborde de la ligne
    }

    [Fact]
    public void Arrow_HitTest_NearLineOnly()
    {
        var a = new ArrowObject(new PointI(0, 0), new PointI(100, 100), ArrowStyle.Default with { Thickness = 4 });
        Assert.True(a.IsNear(new PointI(50, 52)));
        Assert.False(a.IsNear(new PointI(90, 10))); // dans le rectangle englobant mais loin du trait
    }

    [Fact]
    public void Movables_Offset()
    {
        Assert.Equal(new PointI(15, 25), ((ArrowObject)new ArrowObject(new PointI(10, 20), new PointI(30, 40), ArrowStyle.Default).Offset(5, 5)).Start);
        Assert.Equal(new RectI(5, 5, 10, 10), ((ShapeObject)new ShapeObject(new RectI(0, 0, 10, 10), ShapeStyle.Default).Offset(5, 5)).Rect);
        Assert.Equal(new PointI(5, 5), ((StepObject)new StepObject(new PointI(0, 0), 1, StepStyle.Default with { Size = 20 }).Offset(5, 5)).Center);
    }

    // --- Rendu vectoriel commun (fourni par l'app) ---

    [Fact]
    public void VectorObjects_UseSharedRasterizer()
    {
        var called = new List<Type>();
        var previous = VectorRender.Rasterizer;
        VectorRender.Rasterizer = o => { called.Add(o.GetType()); return new PixelBuffer(o.Bounds.Width, o.Bounds.Height); };
        try
        {
            var img = Solid(200, 200, 0xFFFFFFFF);
            new ShapeObject(new RectI(10, 10, 50, 50), ShapeStyle.Default).Render(img);
            new ArrowObject(new PointI(10, 10), new PointI(90, 90), ArrowStyle.Default).Render(img);
            new StepObject(new PointI(50, 50), 1, StepStyle.Default with { Size = 20 }).Render(img);
            Assert.Equal(new[] { typeof(ShapeObject), typeof(ArrowObject), typeof(StepObject) }, called);
        }
        finally { VectorRender.Rasterizer = previous; }
    }

    [Fact]
    public void Settings_RoundTrip_AnnotationStyles()
    {
        var path = Path.Combine(Path.GetTempPath(), "capturele-test-" + Guid.NewGuid() + ".json");
        new AppSettings
        {
            Shape = ShapeStyle.Default with { Kind = ShapeKind.Ellipse, Fill = 0x80FF0000 },
            Arrow = ArrowStyle.Default with { Ends = ArrowEnds.Both, Dashed = true },
            HighlightColor = 0xFF8BC34A,
        }.Save(path);
        var s = AppSettings.Load(path);
        Assert.Equal(ShapeKind.Ellipse, s.Shape.Kind);
        Assert.Equal(ArrowEnds.Both, s.Arrow.Ends);
        Assert.True(s.Arrow.Dashed);
        Assert.Equal(0xFF8BC34Au, s.HighlightColor);
        File.Delete(path);
    }
}
