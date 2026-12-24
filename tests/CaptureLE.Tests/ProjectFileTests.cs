using CaptureLE.Core;

namespace CaptureLE.Tests;

public class ProjectFileTests
{
    [Fact]
    public void RoundTrip_KeepsEveryObjectEditable()
    {
        var doc = new CaptureDocument(new PixelBuffer(20, 10));
        doc.Add(new StepObject(new PointI(5, 5), 1, StepStyle.Default with { Pointed = true }, 30));
        doc.Add(new ArrowObject(new PointI(1, 1), new PointI(9, 4), new ArrowStyle(0xFFFF0000, 3, ArrowEnds.End, false, 100, true)));
        doc.Add(new PenObject([new PointI(0, 0), new PointI(3, 3)], new PenStyle(0xFF00FF00, 2, 80)));
        doc.Add(doc.CreateBlur(new RectI(0, 0, 10, 10), BlurMode.Pixelate, 40)!);
        doc.Add(new FillObject(new bool[200], new RectI(0, 0, 20, 10), 0xFF0000FF));
        doc.SetEffects(doc.Effects with { Grayscale = true, Watermark = "x" });

        using var ms = new MemoryStream();
        ProjectFile.Save(doc, ms);
        ms.Position = 0;
        var back = ProjectFile.Load(ms);

        Assert.Equal(doc.Objects.Count, back.Objects.Count);
        for (int i = 0; i < doc.Objects.Count; i++) Assert.Equal(doc.Objects[i].GetType(), back.Objects[i].GetType());
        Assert.Equal(doc.Objects[0], back.Objects[0]);
        Assert.Equal(doc.Effects, back.Effects);
        Assert.Equal(doc.Base.Pixels, back.Base.Pixels);
        Assert.False(back.IsDirty);
    }

    [Fact]
    public void Load_RejectsForeignFile() =>
        Assert.Throws<InvalidDataException>(() => ProjectFile.Load(new MemoryStream("PNG..."u8.ToArray())));
}
