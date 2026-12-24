using CaptureLE.Core;

namespace CaptureLE.Tests;

public class ScreenMathTests
{
    [Fact]
    public void Normalize_TooSmall_ReturnsNull() => Assert.Null(ScreenMath.SelectionToPhysical(10, 10, 11, 12, 1.0, 0, 0));

    [Fact]
    public void Normalize_Reversed() => Assert.Equal(new RectI(5, 5, 10, 10), ScreenMath.SelectionToPhysical(15, 15, 5, 5, 1.0, 0, 0));

    [Fact]
    public void ToPhysical_NegativeOrigin_150Percent() =>
        Assert.Equal(new RectI(-2860, 15, 300, 150), ScreenMath.SelectionToPhysical(100, 10, 300, 110, 1.5, -3010, 0));

    // Les bords sont arrondis en pixels physiques, pas en DIP : px 101..201 à 150 % reste 101..201.
    [Fact]
    public void FractionalDip_150Percent_EdgeExact() =>
        Assert.Equal(new RectI(101, 101, 100, 100), ScreenMath.SelectionToPhysical(67.333, 67.333, 134, 134, 1.5, 0, 0));
}
