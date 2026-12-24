using CaptureLE.Core;
using Xunit;

namespace CaptureLE.Tests;

public class RegionFinderTests
{
    static PixelBuffer GrayWithWhiteBox()
    {
        var img = new PixelBuffer(200, 150);
        for (int y = 0; y < 150; y++)
            for (int x = 0; x < 200; x++)
                img.SetBgra(x, y, 0xFF999999);
        for (int y = 40; y < 110; y++)
            for (int x = 50; x < 150; x++)
                img.SetBgra(x, y, 0xFFFFFFFF);
        for (int x = 70; x < 130; x++) img.SetBgra(x, 60, 0xFF000000); // « texte » : trait noir dans la boîte
        return img;
    }

    [Fact]
    public void FindsWhiteBoxFromItsMargin() =>
        Assert.Equal(new RectI(50, 40, 100, 70), RegionFinder.Find(GrayWithWhiteBox(), new PointI(55, 45)));

    [Fact]
    public void FindsWhiteBoxWhenAimingAtText() =>
        Assert.Equal(new RectI(50, 40, 100, 70), RegionFinder.Find(GrayWithWhiteBox(), new PointI(100, 60)));

    [Fact]
    public void IgnoresBackgroundCoveringWholeImage() =>
        Assert.Null(RegionFinder.Find(GrayWithWhiteBox(), new PointI(5, 5)));
}
