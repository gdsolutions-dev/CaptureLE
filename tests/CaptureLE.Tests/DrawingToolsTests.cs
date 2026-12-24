using CaptureLE.Core;

namespace CaptureLE.Tests;

public class DrawingToolsTests
{
    static PixelBuffer Solid(int w, int h, uint c)
    {
        var b = new PixelBuffer(w, h);
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) b.SetBgra(x, y, c);
        return b;
    }

    // --- Loupe ---

    [Fact]
    public void Magnify_EnlargesCenter()
    {
        // image 40x40 : pixel central rouge (20,20), le reste blanc. Loupe x4 sur (10,10,20,20) sans bord.
        var img = Solid(40, 40, 0xFFFFFFFF);
        img.SetBgra(20, 20, 0xFFFF0000);
        new MagnifyObject(new RectI(10, 10, 20, 20), MagnifyStyle.Default with { Zoom = 400, BorderWidth = 0, Circle = false }).Render(img);
        // le pixel rouge grossi x4 occupe ~4x4 pixels autour du centre de la loupe
        int red = 0;
        for (int y = 10; y < 30; y++) for (int x = 10; x < 30; x++) if (img.GetBgra(x, y) == 0xFFFF0000) red++;
        Assert.InRange(red, 12, 20);
    }

    [Fact]
    public void Magnify_Circle_LeavesCornersUntouched()
    {
        var img = Solid(40, 40, 0xFF00FF00);
        img.SetBgra(20, 20, 0xFFFF0000);
        new MagnifyObject(new RectI(0, 0, 40, 40), MagnifyStyle.Default with { Zoom = 800, BorderWidth = 0 }).Render(img);
        Assert.Equal(0xFF00FF00u, img.GetBgra(1, 1)); // coin hors du cercle
    }

    [Fact]
    public void Magnify_Border_DrawnOnEdge()
    {
        var img = Solid(40, 40, 0xFFFFFFFF);
        new MagnifyObject(new RectI(0, 0, 40, 40), MagnifyStyle.Default with { Circle = false, BorderWidth = 4, Border = 0xFF0000FF }).Render(img);
        Assert.Equal(0xFF0000FFu, img.GetBgra(1, 20));
        Assert.Equal(0xFFFFFFFFu, img.GetBgra(20, 20));
    }

    // --- Projecteur ---

    [Fact]
    public void Spotlight_DimsOutside_KeepsInside()
    {
        var img = Solid(20, 20, 0xFFC8C8C8);
        new SpotlightObject(new RectI(5, 5, 10, 10), SpotlightStyle.Default with { Dim = 50, Blur = 0, Ellipse = false }).Render(img);
        Assert.Equal(0xFFC8C8C8u, img.GetBgra(10, 10));
        Assert.Equal(0xFF646464u, img.GetBgra(1, 1)); // 200 * 50 % = 100
    }

    // --- Stylo / Gomme ---

    [Fact]
    public void Pen_Bounds_CoverPointsAndThickness()
    {
        var p = new PenObject([new PointI(10, 10), new PointI(30, 20)], PenStyle.Default with { Thickness = 6 });
        Assert.Equal(new RectI(6, 6, 28, 18), p.Bounds);
    }

    [Fact]
    public void Pen_IsNear_FollowsPath()
    {
        var p = new PenObject([new PointI(0, 0), new PointI(100, 0), new PointI(100, 100)], PenStyle.Default with { Thickness = 4 });
        Assert.True(p.IsNear(new PointI(100, 50)));
        Assert.False(p.IsNear(new PointI(50, 50)));
    }

    [Fact]
    public void Pen_Offset() =>
        Assert.Equal(new PointI(15, 25), ((PenObject)new PenObject([new PointI(10, 20)], PenStyle.Default).Offset(5, 5)).Points[0]);

    [Fact]
    public void Eraser_MakesStrokeTransparent()
    {
        var previous = VectorRender.Rasterizer;
        VectorRender.Rasterizer = o => { var b = o.Bounds; var s = new PixelBuffer(b.Width, b.Height); Array.Fill(s.Pixels, (byte)255); return s; };
        try
        {
            var img = Solid(30, 30, 0xFF123456);
            var e = new EraserObject([new PointI(10, 10), new PointI(20, 10)], 4);
            e.Render(img);
            Assert.Equal(0u, img.GetBgra(15, 10) >> 24);           // effacé (transparent)
            Assert.Equal(0xFF123456u, img.GetBgra(2, 28));         // hors du trait : intact
        }
        finally { VectorRender.Rasterizer = previous; }
    }

    [Fact]
    public void Settings_RoundTrip_DrawingStyles()
    {
        var path = Path.Combine(Path.GetTempPath(), "capturele-test-" + Guid.NewGuid() + ".json");
        new AppSettings
        {
            Magnify = MagnifyStyle.Default with { Zoom = 300 },
            Spotlight = SpotlightStyle.Default with { Dim = 70 },
            Pen = PenStyle.Default with { Thickness = 9 },
            EraserSize = 33,
        }.Save(path);
        var s = AppSettings.Load(path);
        Assert.Equal(300, s.Magnify.Zoom);
        Assert.Equal(70, s.Spotlight.Dim);
        Assert.Equal(9, s.Pen.Thickness);
        Assert.Equal(33, s.EraserSize);
        File.Delete(path);
    }
}
