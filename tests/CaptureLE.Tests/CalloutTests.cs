using CaptureLE.Core;

namespace CaptureLE.Tests;

public class CalloutTests
{
    static CalloutObject Bubble() => new(new RectI(100, 100, 200, 80), new PointI(60, 260), "Note", CalloutStyle.Default with { Shadow = false });

    [Fact]
    public void Bounds_IncludeTail()
    {
        var b = Bubble().Bounds;
        Assert.True(b.X <= 60 && b.Bottom >= 260);
        Assert.True(b.Right >= 300 && b.Y <= 100);
    }

    [Fact]
    public void Offset_MovesBodyAndTail()
    {
        var c = (CalloutObject)Bubble().Offset(10, -10);
        Assert.Equal(new RectI(110, 90, 200, 80), c.Rect);
        Assert.Equal(new PointI(70, 250), c.Tail);
    }

    [Fact]
    public void WithRect_KeepsTail()
    {
        var c = (CalloutObject)Bubble().WithRect(new RectI(0, 0, 50, 50));
        Assert.Equal(new RectI(0, 0, 50, 50), c.Rect);
        Assert.Equal(new PointI(60, 260), c.Tail);
    }

    [Fact]
    public void DefaultTail_BelowLeftOfBody() =>
        Assert.Equal(new PointI(150, 228), CalloutObject.DefaultTail(new RectI(100, 100, 200, 80)));

    [Fact]
    public void InnerText_UsesCalloutTextSettings()
    {
        var s = CalloutStyle.Default with { TextColor = 0xFF0000FF, TextSize = 30, Bold = true };
        var t = s.InnerText;
        Assert.Equal((0xFF0000FFu, 30, true, TextAlign.Center), (t.Color, t.Size, t.Bold, t.Align));
    }

    [Fact]
    public void Settings_RoundTrip()
    {
        var path = Path.Combine(Path.GetTempPath(), "capturele-test-" + Guid.NewGuid() + ".json");
        new AppSettings { Callout = CalloutStyle.Default with { Shape = CalloutShape.Ellipse, TextSize = 40 } }.Save(path);
        var s = AppSettings.Load(path);
        Assert.Equal(CalloutShape.Ellipse, s.Callout.Shape);
        Assert.Equal(40, s.Callout.TextSize);
        File.Delete(path);
    }
}
