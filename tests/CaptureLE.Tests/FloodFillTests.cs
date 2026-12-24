using CaptureLE.Core;

namespace CaptureLE.Tests;

public class FloodFillTests
{
    const uint R = 0xFFFF0000, B = 0xFF0000FF;

    static PixelBuffer Row(params uint[] px)
    {
        var b = new PixelBuffer(px.Length, 1);
        for (int i = 0; i < px.Length; i++) b.SetBgra(i, 0, px[i]);
        return b;
    }

    [Fact]
    public void Tolerance0_StopsAtDifferentColor() =>
        Assert.Equal(new[] { true, true, false, false }, FloodFill.ComputeMask(Row(R, R, B, R), 0, 0, 0));

    [Fact]
    public void Tolerance100_FillsAll() => Assert.All(FloodFill.ComputeMask(Row(R, R, B, R), 0, 0, 100), Assert.True);

    [Fact]
    public void NearColorWithinTolerance_Included()
    {
        var img = Row(0xFFFF0000, 0xFFF00000);
        Assert.True(FloodFill.ComputeMask(img, 0, 0, 15)[1]);
        Assert.False(FloodFill.ComputeMask(img, 0, 0, 5)[1]);
    }

    [Fact]
    public void StartOnTransparent_FillsTransparentRegion() =>
        Assert.Equal(new[] { true, true, false }, FloodFill.ComputeMask(Row(0, 0, R), 0, 0, 15));

    [Fact]
    public void OutsideImage_EmptyMask() => Assert.DoesNotContain(true, FloodFill.ComputeMask(Row(R), 5, 5, 15));

    [Fact]
    public void FourConnected_NoDiagonalLeak()
    {
        // 2x2 : R B / B R  -> depuis (0,0) seul (0,0) est rempli
        var img = new PixelBuffer(2, 2);
        img.SetBgra(0, 0, R); img.SetBgra(1, 0, B); img.SetBgra(0, 1, B); img.SetBgra(1, 1, R);
        Assert.Equal(new[] { true, false, false, false }, FloodFill.ComputeMask(img, 0, 0, 0));
    }

    [Fact]
    public void LargeImage_NoStackOverflow() => Assert.All(FloodFill.ComputeMask(new PixelBuffer(4000, 3000), 0, 0, 0), Assert.True);

    [Fact]
    public void Bounds_OfMask() => Assert.Equal(new RectI(0, 0, 2, 1), FloodFill.Bounds(new[] { true, true, false, false }, 4, 1));
}
