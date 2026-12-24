using CaptureLE.Core;

namespace CaptureLE.Tests;

public class WindowHitTests
{
    // Ordre : de la fenêtre du dessus vers celle du dessous (ordre d'EnumWindows).
    static readonly RectI[] Windows = [new(100, 100, 200, 100), new(0, 0, 1000, 800)];

    [Fact]
    public void TopmostContainingWindowWins() => Assert.Equal(Windows[0], WindowHit.At(Windows, new PointI(150, 150)));

    [Fact]
    public void FallsThroughToWindowBelow() => Assert.Equal(Windows[1], WindowHit.At(Windows, new PointI(500, 500)));

    [Fact]
    public void NoWindow_Null() => Assert.Null(WindowHit.At(Windows, new PointI(2000, 10)));

    [Fact]
    public void ClickTarget_ClippedToScreen() =>
        Assert.Equal(new RectI(0, 0, 50, 40), WindowHit.ClipToScreen(new RectI(-20, -10, 70, 50), new RectI(0, 0, 1920, 1080)));

    // Styles étendus relevés sur une vraie machine.
    [Theory]
    [InlineData(0x0A0800A8, false)] // TabTip « Shell Handwriting Canvas » : plein écran, transparent aux clics
    [InlineData(0x08080080, false)] // NVIDIA GeForce Overlay : ne s'active jamais
    [InlineData(0x00000501, true)]  // boîte de dialogue Options Access
    [InlineData(0x00000100, true)]  // fenêtre d'application normale
    [InlineData(0x00000088, true)]  // barre des tâches
    public void IsCapturable(int exStyle, bool expected) => Assert.Equal(expected, WindowHit.IsCapturable(exStyle));
}
