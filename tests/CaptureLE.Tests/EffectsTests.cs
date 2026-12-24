using CaptureLE.Core;

namespace CaptureLE.Tests;

public class EffectsTests
{
    static PixelBuffer Checker(int w, int h)
    {
        var b = new PixelBuffer(w, h);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                b.SetBgra(x, y, (x + y) % 2 == 0 ? 0xFF000000 : 0xFFFFFFFF);
        return b;
    }

    [Fact]
    public void Pixelate_OnlyChangesArea()
    {
        var img = Checker(20, 20);
        var orig = img.Clone();
        Effects.Pixelate(img, new RectI(0, 0, 10, 20), 60);
        for (int y = 0; y < 20; y++)
            for (int x = 10; x < 20; x++)
                Assert.Equal(orig.GetBgra(x, y), img.GetBgra(x, y));
    }

    [Fact]
    public void Pixelate_BlockIsUniform()
    {
        var img = Checker(40, 40);
        Effects.Pixelate(img, img.Bounds, 60);
        uint first = img.GetBgra(0, 0);
        for (int y = 0; y < 18; y++)
            for (int x = 0; x < 18; x++)
                Assert.Equal(first, img.GetBgra(x, y));
    }

    [Fact]
    public void Pixelate_BlockLargerThanRect_Uniform()
    {
        var img = Checker(10, 10);
        Effects.Pixelate(img, new RectI(2, 2, 5, 5), 100);
        uint first = img.GetBgra(2, 2);
        for (int y = 2; y < 7; y++)
            for (int x = 2; x < 7; x++)
                Assert.Equal(first, img.GetBgra(x, y));
    }

    [Fact]
    public void Blur_DestroysCheckerboard()
    {
        var img = Checker(40, 40);
        Effects.Blur(img, img.Bounds, 60);
        for (int x = 10; x < 30; x++)
        {
            int a = (int)(img.GetBgra(x, 20) & 0xFF), b = (int)(img.GetBgra(x + 1, 20) & 0xFF);
            Assert.True(Math.Abs(a - b) < 10, $"x={x}: {a} vs {b}");
        }
    }

    [Fact]
    public void Blur_OnlyChangesArea()
    {
        var img = Checker(20, 20);
        var orig = img.Clone();
        Effects.Blur(img, new RectI(0, 0, 10, 20), 60);
        Assert.Equal(orig.GetBgra(10, 5), img.GetBgra(10, 5));
        Assert.NotEqual(orig.GetBgra(5, 5), img.GetBgra(5, 5));
    }

    [Fact]
    public void AreaOutsideImage_Clamped()
    {
        var img = Checker(10, 10);
        Effects.Blur(img, new RectI(-10, -10, 15, 15), 60);
        Effects.Pixelate(img, new RectI(-10, -10, 15, 15), 60);
        Effects.Blur(img, new RectI(50, 50, 5, 5), 60);
    }

    [Fact]
    public void Mapping()
    {
        Assert.Equal(18, Effects.BlockSize(60));
        Assert.Equal(15, Effects.Radius(60));
        Assert.Equal(2, Effects.BlockSize(1));
        Assert.Equal(30, Effects.BlockSize(500));
    }
}
