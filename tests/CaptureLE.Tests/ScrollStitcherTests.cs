using CaptureLE.Core;

namespace CaptureLE.Tests;

public class ScrollStitcherTests
{
    // Page haute de 400 lignes de bruit, vue par une fenêtre de 100 lignes avec en-tête fixe (20) et pied fixe (10).
    const int W = 60, View = 100, Header = 20, Footer = 10;
    static readonly PixelBuffer Page = Noise(W, 400, 1);
    static readonly PixelBuffer Chrome = Noise(W, View, 2);

    static PixelBuffer Noise(int w, int h, int seed)
    {
        var r = new Random(seed);
        var b = new PixelBuffer(w, h);
        r.NextBytes(b.Pixels);
        for (int i = 3; i < b.Pixels.Length; i += 4) b.Pixels[i] = 255;
        return b;
    }

    static PixelBuffer Frame(int scroll)
    {
        var f = Chrome.Clone();
        int body = View - Header - Footer;
        Array.Copy(Page.Pixels, scroll * W * 4, f.Pixels, Header * W * 4, body * W * 4);
        return f;
    }

    [Fact]
    public void StitchesScrolledFrames_KeepsFixedBarsOnce()
    {
        var s = new ScrollStitcher(Frame(0));
        foreach (var pos in new[] { 37, 74, 111 }) Assert.True(s.Add(Frame(pos)));
        Assert.Equal(37, s.LastShift);
        var r = s.Result();
        int body = View - Header - Footer;
        Assert.Equal(View + 3 * 37, r.Height);
        for (int y = 0; y < Header; y++) Assert.Equal(Chrome.GetBgra(30, y), r.GetBgra(30, y));                       // en-tête
        for (int y = 0; y < body + 111; y++) Assert.Equal(Page.GetBgra(30, y), r.GetBgra(30, Header + y));            // page continue
        for (int y = 0; y < Footer; y++) Assert.Equal(Chrome.GetBgra(30, View - Footer + y), r.GetBgra(30, r.Height - Footer + y)); // pied
    }

    [Fact]
    public void NoScroll_StopsAtEndOfPage()
    {
        var s = new ScrollStitcher(Frame(50));
        Assert.False(s.Add(Frame(50)));
        Assert.Equal(View, s.Result().Height);
    }

    [Fact]
    public void Horizontal_ByRotation()
    {
        // Défilement horizontal simulé : les images verticales tournées d'un quart de tour à gauche.
        PixelBuffer Horizontal(int pos) => ImageOps.RotateLeft(Frame(pos));
        var s = new ScrollStitcher(ImageOps.RotateRight(Horizontal(0)));
        Assert.True(s.Add(ImageOps.RotateRight(Horizontal(40))));
        var r = ImageOps.RotateLeft(s.Result());
        Assert.Equal(View + 40, r.Width);
        Assert.Equal(W, r.Height);
    }
}
