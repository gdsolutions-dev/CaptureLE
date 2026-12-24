using CaptureLE.Core;

namespace CaptureLE.Tests;

public class ZoomTests
{
    [Fact]
    public void ZoomIn_NextLevel() => Assert.Equal(1.5, Zoom.In(1.0));

    [Fact]
    public void ZoomOut_PreviousLevel() => Assert.Equal(0.75, Zoom.Out(1.0));

    [Fact]
    public void BetweenLevels_SnapsToNeighbour()
    {
        Assert.Equal(1.0, Zoom.In(0.8));
        Assert.Equal(0.75, Zoom.Out(0.8));
    }

    [Fact]
    public void Limits() { Assert.Equal(Zoom.Max, Zoom.In(Zoom.Max)); Assert.Equal(Zoom.Min, Zoom.Out(Zoom.Min)); }

    [Fact]
    public void Fit_LargeImage_Shrinks() => Assert.Equal(0.5, Zoom.Fit(2000, 1000, 1000, 800));

    [Fact]
    public void Fit_SmallImage_StaysAt100() => Assert.Equal(1.0, Zoom.Fit(300, 200, 1000, 800));

    [Fact]
    public void Clamp() { Assert.Equal(Zoom.Min, Zoom.Clamp(0.001)); Assert.Equal(Zoom.Max, Zoom.Clamp(50)); }
}
