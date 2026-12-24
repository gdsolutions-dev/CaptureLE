using CaptureLE.Core;

namespace CaptureLE.Tests;

public class ImageOpsTests
{
    // 3x2 : valeurs 1..6 en ligne (alpha 0xFF)
    static PixelBuffer Grid()
    {
        var b = new PixelBuffer(3, 2);
        uint v = 1;
        for (int y = 0; y < 2; y++) for (int x = 0; x < 3; x++) b.SetBgra(x, y, 0xFF000000 | v++);
        return b;
    }

    static uint[] Row(PixelBuffer b, int y) => Enumerable.Range(0, b.Width).Select(x => b.GetBgra(x, y) & 0xFF).ToArray();

    [Fact]
    public void RotateRight()
    {
        var r = ImageOps.RotateRight(Grid()); // 1 2 3 / 4 5 6  ->  4 1 / 5 2 / 6 3
        Assert.Equal((2, 3), (r.Width, r.Height));
        Assert.Equal(new uint[] { 4, 1 }, Row(r, 0));
        Assert.Equal(new uint[] { 6, 3 }, Row(r, 2));
    }

    [Fact]
    public void RotateLeft()
    {
        var r = ImageOps.RotateLeft(Grid()); // -> 3 6 / 2 5 / 1 4
        Assert.Equal(new uint[] { 3, 6 }, Row(r, 0));
        Assert.Equal(new uint[] { 1, 4 }, Row(r, 2));
    }

    [Fact]
    public void Flips()
    {
        Assert.Equal(new uint[] { 3, 2, 1 }, Row(ImageOps.FlipHorizontal(Grid()), 0));
        Assert.Equal(new uint[] { 4, 5, 6 }, Row(ImageOps.FlipVertical(Grid()), 0));
    }

    [Fact]
    public void Crop_ClampsToImage()
    {
        var c = ImageOps.Crop(Grid(), new RectI(1, -5, 10, 6));
        Assert.Equal((2, 1), (c.Width, c.Height));
        Assert.Equal(new uint[] { 2, 3 }, Row(c, 0));
    }

    [Fact]
    public void Resize_Dimensions_AndUniformColorKept()
    {
        var b = new PixelBuffer(10, 10);
        for (int i = 0; i < 100; i++) b.SetBgra(i % 10, i / 10, 0xFF336699);
        var r = ImageOps.Resize(b, 4, 25);
        Assert.Equal((4, 25), (r.Width, r.Height));
        Assert.Equal(0xFF336699u, r.GetBgra(2, 12));
    }

    [Fact]
    public void CutOut_Vertical_RemovesColumns()
    {
        var c = ImageOps.CutOut(Grid(), vertical: true, 1, 2)!; // retire la colonne 1
        Assert.Equal(new uint[] { 1, 3 }, Row(c, 0));
    }

    [Fact]
    public void CutOut_Horizontal_RemovesRows()
    {
        var c = ImageOps.CutOut(Grid(), vertical: false, 0, 1)!;
        Assert.Equal((3, 1), (c.Width, c.Height));
        Assert.Equal(new uint[] { 4, 5, 6 }, Row(c, 0));
    }

    [Fact]
    public void CutOut_WholeImage_Refused() => Assert.Null(ImageOps.CutOut(Grid(), vertical: true, 0, 3));

    [Fact]
    public void Document_ApplyToImage_FlattensAndIsUndoable()
    {
        var img = new PixelBuffer(4, 4);
        Array.Fill(img.Pixels, (byte)255);
        var doc = new CaptureDocument(img);
        doc.Add(new HighlightObject(new RectI(0, 0, 4, 4), 0xFF000000));
        doc.ApplyToImage(ImageOps.RotateRight);
        Assert.Empty(doc.Objects);                                // annotations intégrées
        Assert.Equal(0xFF000000u, doc.Base.GetBgra(1, 1));       // ... dans l'image
        doc.Undo();
        Assert.Single(doc.Objects);                               // retour aux objets modifiables
        Assert.Equal(0xFFFFFFFFu, doc.Base.GetBgra(1, 1));
        doc.Redo();
        Assert.Empty(doc.Objects);
    }
}
