using System.Diagnostics;
using CaptureLE.Core;

namespace CaptureLE.Tests;

public class ReviewFixTests
{
    static OcrLine OneWord(string w) => new([new OcrWord(w, new RectI(0, 0, w.Length * 10, 20))]);

    [Fact]
    public void LongDigitRun_DoesNotFreeze()
    {
        var sw = Stopwatch.StartNew();
        var digits = new string('1', 40) + "x";
        var line = new OcrLine([new OcrWord("Ref", new RectI(0, 0, 30, 20)), new OcrWord(digits, new RectI(35, 0, 410, 20))]);
        var found = SensitiveData.Find([line], SensitiveKinds.All);
        Assert.True(sw.ElapsedMilliseconds < 1000, $"{sw.ElapsedMilliseconds} ms");
        Assert.Empty(found);
    }

    [Theory]
    [InlineData("06.12.34.56.78")]
    [InlineData("06-12-34-56-78")]
    [InlineData("0612345678")]
    public void FrenchPhoneFormats_StillDetected(string phone) =>
        Assert.Single(SensitiveData.Find([OneWord(phone)], SensitiveKinds.Phone));

    [Fact]
    public void ApplyToImage_KeepsEffectsAsEffects()
    {
        var img = new PixelBuffer(10, 6);
        Array.Fill(img.Pixels, (byte)255);
        var doc = new CaptureDocument(img);
        var border = ImageEffects.None with { BorderWidth = 2, BorderColor = 0xFF0000FF };
        doc.SetEffects(border);
        doc.ApplyToImage(ImageOps.RotateRight);
        Assert.Equal(border, doc.Effects);                    // toujours réglable dans le panneau
        Assert.Equal(0xFFFFFFFFu, doc.Base.GetBgra(0, 0));    // pas de bordure « gravée » dans l'image
        Assert.Equal(0xFF0000FFu, doc.Compose().GetBgra(0, 0));
    }

    [Fact]
    public void UndoHistory_IsCapped()
    {
        var doc = new CaptureDocument(new PixelBuffer(4, 4));
        for (int i = 0; i < CaptureDocument.MaxUndo + 10; i++) doc.Add(new HighlightObject(new RectI(0, 0, 2, 2), 0xFFFFEB3B));
        int undos = 0;
        while (doc.CanUndo) { doc.Undo(); undos++; }
        Assert.Equal(CaptureDocument.MaxUndo, undos);
        Assert.Equal(10, doc.Objects.Count); // les plus anciens pas ne sont plus annulables
    }
}
