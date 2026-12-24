using CaptureLE.Core;

namespace CaptureLE.Tests;

public class DocumentTests
{
    const uint White = 0xFFFFFFFF, Red = 0xFFFF0000;

    static PixelBuffer Solid(int w, int h, uint c)
    {
        var b = new PixelBuffer(w, h);
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) b.SetBgra(x, y, c);
        return b;
    }

    [Fact]
    public void Compose_AppliesInOrder_BaseUntouched()
    {
        var doc = new CaptureDocument(Solid(10, 10, White));
        doc.Add(doc.CreateFill(0, 0, 0, 0));
        doc.Add(doc.CreateBlur(new RectI(0, 0, 10, 10), BlurMode.Smooth, 60)!);
        var img = doc.Compose();
        Assert.Equal(0u, img.GetBgra(5, 5));
        Assert.Equal(White, doc.Base.GetBgra(5, 5));
    }

    [Fact]
    public void Fill_UsesComposedImage()
    {
        var b = Solid(4, 1, White);
        b.SetBgra(3, 0, Red);
        var doc = new CaptureDocument(b);
        doc.Add(doc.CreateFill(0, 0, 0, Red));        // blanc -> rouge sur x 0..2
        var f = doc.CreateFill(0, 0, 0, 0);           // calculé sur l'image composée : tout est rouge
        Assert.All(f.Mask, Assert.True);
        Assert.Equal(new RectI(0, 0, 4, 1), f.Bounds);
    }

    [Fact]
    public void ObjectMovedOutside_GrowsCanvas_InOneUndoStep()
    {
        var doc = new CaptureDocument(Solid(10, 10, White));
        var shape = doc.Add(new ShapeObject(new RectI(2, 2, 4, 4), ShapeStyle.Default));
        var moved = doc.Replace(shape, new ShapeObject(new RectI(-5, 3, 4, 20), ShapeStyle.Default));
        Assert.Equal(new RectI(0, 0, 15, 23), doc.Base.Bounds);
        Assert.Equal(new RectI(0, 3, 4, 20), ((ShapeObject)moved).Rect);
        Assert.Equal(0u, doc.Base.GetBgra(0, 0));      // bande ajoutée : transparente
        Assert.Equal(White, doc.Base.GetBgra(5, 0));   // l'image, décalée de 5
        doc.Undo();
        Assert.Equal(new RectI(0, 0, 10, 10), doc.Base.Bounds);
        Assert.Equal(new RectI(2, 2, 4, 4), ((ShapeObject)doc.Objects[0]).Rect);
    }

    [Fact]
    public void SetCanvas_CropsOrExtends_ObjectsFollow()
    {
        var doc = new CaptureDocument(Solid(4, 4, White));
        doc.Add(doc.CreateFill(0, 0, 0, Red));
        doc.Add(new ShapeObject(new RectI(1, 1, 2, 2), ShapeStyle.Default));
        doc.SetCanvas(new RectI(-2, 1, 8, 2), fill: 0xFF0000FF);
        Assert.Equal(new RectI(0, 0, 8, 2), doc.Base.Bounds);
        Assert.Equal(0xFF0000FFu, doc.Base.GetBgra(0, 0));
        Assert.Equal(new RectI(3, 0, 2, 2), ((ShapeObject)doc.Objects[1]).Rect);
        var img = doc.Compose();
        Assert.Equal(Red, img.GetBgra(2, 1));           // remplissage décalé avec le canevas
        Assert.Equal(0xFF0000FFu, img.GetBgra(7, 1));   // hors de l'ancienne image : pas rempli
    }

    [Fact]
    public void ComposeBelow_ExcludesFromIndex()
    {
        var doc = new CaptureDocument(Solid(2, 1, White));
        doc.Add(doc.CreateFill(0, 0, 0, Red));
        Assert.Equal(White, doc.ComposeBelow(0).GetBgra(0, 0));
        Assert.Equal(Red, doc.ComposeBelow(1).GetBgra(0, 0));
    }

    [Fact]
    public void UndoRedo()
    {
        var doc = new CaptureDocument(Solid(10, 10, White));
        var a = doc.CreateBlur(new RectI(0, 0, 5, 5), BlurMode.Pixelate, 60)!;
        doc.Add(a);
        doc.Add(a with { Intensity = 10 });
        doc.Undo();
        Assert.Single(doc.Objects);
        Assert.True(doc.CanRedo);
        doc.Redo();
        Assert.Equal(2, doc.Objects.Count);
        doc.Undo();
        doc.Add(a with { Intensity = 90 });
        Assert.False(doc.CanRedo);
        Assert.Equal(90, ((BlurObject)doc.Objects[1]).Intensity);
    }

    [Fact]
    public void Dirty_Lifecycle()
    {
        var doc = new CaptureDocument(Solid(10, 10, White));
        Assert.False(doc.IsDirty);
        doc.Add(doc.CreateFill(0, 0, 0, Red));
        Assert.True(doc.IsDirty);
        doc.MarkClean();
        Assert.False(doc.IsDirty);
        doc.Undo();
        Assert.True(doc.IsDirty);
    }

    [Fact]
    public void AddBlur_ClampsAndIgnoresTiny()
    {
        var doc = new CaptureDocument(Solid(10, 10, White));
        Assert.Equal(new RectI(0, 0, 5, 5), doc.CreateBlur(new RectI(-5, -5, 10, 10), BlurMode.Smooth, 60)!.Bounds);
        Assert.Null(doc.CreateBlur(new RectI(1, 1, 2, 8), BlurMode.Smooth, 60));
        Assert.Null(doc.CreateBlur(new RectI(20, 20, 8, 8), BlurMode.Smooth, 60));
    }

    [Fact]
    public void Replace_IsUndoable()
    {
        var doc = new CaptureDocument(Solid(10, 10, White));
        var a = doc.CreateBlur(new RectI(0, 0, 5, 5), BlurMode.Smooth, 20)!;
        doc.Add(a);
        doc.Replace(a, a with { Intensity = 80 });
        Assert.Equal(80, ((BlurObject)doc.Objects[0]).Intensity);
        doc.Undo();
        Assert.Equal(20, ((BlurObject)doc.Objects[0]).Intensity);
    }

    [Fact]
    public void Remove_And_ChangedEvent()
    {
        var doc = new CaptureDocument(Solid(10, 10, White));
        int changes = 0;
        doc.Changed += () => changes++;
        var f = doc.CreateFill(0, 0, 0, Red);
        doc.Add(f);
        doc.Remove(f);
        Assert.Empty(doc.Objects);
        Assert.Equal(2, changes);
    }
}
