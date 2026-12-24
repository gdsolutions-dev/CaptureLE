using CaptureLE.Core;

namespace CaptureLE.Tests;

public class StepTests
{
    static PixelBuffer White(int w, int h)
    {
        var b = new PixelBuffer(w, h);
        Array.Fill(b.Pixels, (byte)255);
        return b;
    }

    static StepObject Step(int x, int y) => new(new PointI(x, y), 0, StepStyle.Default with { Size = 20 });

    static int[] Indexes(CaptureDocument d) => d.Objects.OfType<StepObject>().Select(s => s.Index).ToArray();

    [Theory]
    [InlineData(StepSequence.Numeric, 1, "1")]
    [InlineData(StepSequence.Numeric, 12, "12")]
    [InlineData(StepSequence.Upper, 1, "A")]
    [InlineData(StepSequence.Upper, 26, "Z")]
    [InlineData(StepSequence.Upper, 27, "AA")]
    [InlineData(StepSequence.Lower, 3, "c")]
    public void Label(StepSequence seq, int index, string expected) =>
        Assert.Equal(expected, (Step(0, 0) with { Index = index, Style = StepStyle.Default with { Sequence = seq } }).Label);

    [Fact]
    public void Add_NumbersInOrder()
    {
        var doc = new CaptureDocument(White(100, 100));
        doc.Add(Step(10, 10));
        doc.Add(Step(50, 50));
        doc.Add(Step(80, 80));
        Assert.Equal(new[] { 1, 2, 3 }, Indexes(doc));
    }

    [Fact]
    public void RemoveMiddle_Renumbers_AndUndoRestores()
    {
        var doc = new CaptureDocument(White(100, 100));
        doc.Add(Step(10, 10));
        doc.Add(Step(50, 50));
        doc.Add(Step(80, 80));
        doc.Remove(doc.Objects[1]);
        Assert.Equal(new[] { 1, 2 }, Indexes(doc));
        Assert.Equal(new PointI(80, 80), ((StepObject)doc.Objects[1]).Center);
        doc.Undo();
        Assert.Equal(new[] { 1, 2, 3 }, Indexes(doc));
    }

    [Fact]
    public void OtherObjects_DoNotCount()
    {
        var doc = new CaptureDocument(White(100, 100));
        doc.Add(doc.CreateBlur(new RectI(0, 0, 10, 10), BlurMode.Smooth, 50)!);
        doc.Add(Step(50, 50));
        Assert.Equal(new[] { 1 }, Indexes(doc));
    }

    [Fact]
    public void ReplaceMany_IsOneUndoStep()
    {
        var doc = new CaptureDocument(White(100, 100));
        doc.Add(Step(10, 10));
        doc.Add(Step(50, 50));
        var red = StepStyle.Default with { Size = 20, Fill = 0xFFFF0000 };
        doc.ReplaceMany(doc.Objects.Select(o => (o, (IEditorObject)((StepObject)o with { Style = red }))).ToList());
        Assert.All(doc.Objects, o => Assert.Equal(0xFFFF0000u, ((StepObject)o).Style.Fill));
        doc.Undo();
        Assert.All(doc.Objects, o => Assert.NotEqual(0xFFFF0000u, ((StepObject)o).Style.Fill));
    }

    [Fact]
    public void RemoveMany_IsOneUndoStep_AndRenumbers()
    {
        var doc = new CaptureDocument(White(100, 100));
        doc.Add(Step(10, 10));
        doc.Add(Step(50, 50));
        doc.Add(Step(80, 80));
        doc.RemoveMany([doc.Objects[0], doc.Objects[1]]);
        Assert.Equal(new[] { 1 }, Indexes(doc));
        doc.Undo();
        Assert.Equal(new[] { 1, 2, 3 }, Indexes(doc));
    }

    [Fact]
    public void Bounds_AroundCenter_PointerExtends()
    {
        var round = Step(50, 50);
        Assert.Equal(new RectI(40, 40, 20, 20), round.Bounds);
        var pointed = round with { Style = round.Style with { Pointed = true }, Angle = 0 };
        Assert.True(pointed.Bounds.Right > round.Bounds.Right);
    }


    [Fact]
    public void DefaultSize_ScalesWithImage()
    {
        Assert.Equal(24, StepStyle.AutoSize(200, 150));
        Assert.Equal(60, StepStyle.AutoSize(1902, 1080));
    }

    [Fact]
    public void BlendOver_StraightAlpha_AndOpacity()
    {
        var dst = White(2, 1);
        var src = new PixelBuffer(2, 1);
        src.SetBgra(0, 0, 0xFFFF0000);   // rouge opaque
        src.SetBgra(1, 0, 0x00000000);   // transparent : ne change rien
        dst.BlendOver(src, 0, 0, 100);
        Assert.Equal(0xFFFF0000u, dst.GetBgra(0, 0));
        Assert.Equal(0xFFFFFFFFu, dst.GetBgra(1, 0));
        var half = White(1, 1);
        var red = new PixelBuffer(1, 1);
        red.SetBgra(0, 0, 0xFFFF0000);
        half.BlendOver(red, 0, 0, 50);
        Assert.Equal(0xFFFF7F7Fu, half.GetBgra(0, 0)); // rose : moitié rouge, moitié blanc
    }

    [Fact]
    public void BlendOver_ClipsOutside()
    {
        var dst = White(4, 4);
        var src = new PixelBuffer(3, 3);
        dst.BlendOver(src, -2, 3, 100);   // pas d'exception
    }
}
