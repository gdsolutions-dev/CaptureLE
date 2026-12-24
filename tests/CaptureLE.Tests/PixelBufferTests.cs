using CaptureLE.Core;

namespace CaptureLE.Tests;

public class PixelBufferTests
{
    [Fact]
    public void SetGet_RoundTrip()
    {
        var b = new PixelBuffer(2, 2);
        b.SetBgra(1, 1, 0x80FF0000);
        Assert.Equal(0x80FF0000u, b.GetBgra(1, 1));
    }

    [Fact]
    public void Clone_IsIndependent()
    {
        var a = new PixelBuffer(1, 1);
        var c = a.Clone();
        c.SetBgra(0, 0, 0xFFFFFFFF);
        Assert.Equal(0u, a.GetBgra(0, 0));
    }

    [Fact]
    public void FromPoints_Normalizes() => Assert.Equal(new RectI(2, 3, 5, 4), RectI.FromPoints(7, 7, 2, 3));

    [Fact]
    public void Intersect_Outside_IsEmpty() => Assert.True(new RectI(0, 0, 5, 5).Intersect(new RectI(10, 10, 2, 2)).IsEmpty);

    [Fact]
    public void Intersect_Overlap() => Assert.Equal(new RectI(3, 3, 2, 2), new RectI(0, 0, 5, 5).Intersect(new RectI(3, 3, 10, 10)));
}
