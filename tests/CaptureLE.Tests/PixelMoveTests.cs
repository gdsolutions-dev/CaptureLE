using CaptureLE.Core;

namespace CaptureLE.Tests;

public class PixelMoveTests
{
    // 10x10 blanc avec un carré rouge 2x2 en (4,4)
    static PixelBuffer Scene()
    {
        var b = new PixelBuffer(10, 10);
        for (int y = 0; y < 10; y++) for (int x = 0; x < 10; x++) b.SetBgra(x, y, 0xFFFFFFFF);
        for (int y = 4; y < 6; y++) for (int x = 4; x < 6; x++) b.SetBgra(x, y, 0xFFFF0000);
        return b;
    }

    [Fact]
    public void CutToObject_FillsHoleWithSurroundingColor_AndCreatesMovablePiece()
    {
        var doc = new CaptureDocument(Scene());
        var piece = doc.CutToObject(new RectI(4, 4, 2, 2), transparentHole: false);
        Assert.Equal(0xFFFFFFFFu, doc.Base.GetBgra(4, 4));            // trou comblé par le blanc environnant
        Assert.Equal(0xFFFF0000u, piece.Pixels.GetBgra(0, 0));         // le morceau garde les pixels rouges
        Assert.Same(piece, doc.Objects[^1]);
        Assert.Equal(0xFFFF0000u, doc.Compose().GetBgra(5, 5));        // affiché à sa place tant qu'on ne le bouge pas
    }

    [Fact]
    public void CutToObject_TransparentHole()
    {
        var doc = new CaptureDocument(Scene());
        doc.CutToObject(new RectI(4, 4, 2, 2), transparentHole: true);
        Assert.Equal(0u, doc.Base.GetBgra(4, 4) >> 24);
    }

    [Fact]
    public void CutToObject_IsOneUndoStep()
    {
        var doc = new CaptureDocument(Scene());
        doc.CutToObject(new RectI(4, 4, 2, 2), transparentHole: false);
        doc.Undo();
        Assert.Empty(doc.Objects);
        Assert.Equal(0xFFFF0000u, doc.Base.GetBgra(4, 4));
    }

    [Fact]
    public void ImageObject_MovedAndScaled()
    {
        var doc = new CaptureDocument(Scene());
        var piece = doc.CutToObject(new RectI(4, 4, 2, 2), transparentHole: false);
        doc.Replace(piece, ((ImageObject)piece.Offset(3, 3)).WithRect(new RectI(7, 7, 3, 3)));
        var img = doc.Compose();
        Assert.Equal(0xFFFFFFFFu, img.GetBgra(4, 4));
        Assert.Equal(0xFFFF0000u, img.GetBgra(9, 9)); // agrandi à 3x3
    }
}
