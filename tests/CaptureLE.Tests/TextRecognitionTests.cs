using CaptureLE.Core;

namespace CaptureLE.Tests;

public class TextRecognitionTests
{
    /// <summary>Ligne OCR factice : un mot = 10 px par caractère + 5 px d'espace.</summary>
    static OcrLine Line(int y, params string[] words)
    {
        var list = new List<OcrWord>();
        int x = 0;
        foreach (var w in words)
        {
            list.Add(new OcrWord(w, new RectI(x, y, w.Length * 10, 20)));
            x += w.Length * 10 + 5;
        }
        return new OcrLine(list);
    }

    [Fact]
    public void Line_TextAndRect()
    {
        var l = Line(0, "Bonjour", "Paul");
        Assert.Equal("Bonjour Paul", l.Text);
        Assert.Equal(new RectI(0, 0, 115, 20), l.Rect);
    }

    [Fact]
    public void Email_MatchesOnlyItsWord()
    {
        var rects = SensitiveData.Find([Line(0, "Contact", "jean.dupont@exemple.fr", "merci")], SensitiveKinds.Email);
        Assert.Equal([new RectI(75, 0, 220, 20)], rects);
    }

    [Fact]
    public void Phone_SpanningSeveralWords()
    {
        var rects = SensitiveData.Find([Line(40, "Tél", "06", "12", "34", "56", "78")], SensitiveKinds.Phone);
        Assert.Single(rects);
        Assert.Equal(35, rects[0].X);          // du « 06 »…
        Assert.Equal(40, rects[0].Y);
        Assert.Equal(155 - 35, rects[0].Width); // …jusqu'à la fin du « 78 »
    }

    [Theory]
    [InlineData("https://gd.solutions/page", SensitiveKinds.Url)]
    [InlineData("www.exemple.com", SensitiveKinds.Url)]
    [InlineData("FR7630006000011234567890189", SensitiveKinds.Iban)]
    [InlineData("4970101234567890", SensitiveKinds.CardNumber)]
    [InlineData("192.168.1.70", SensitiveKinds.IpAddress)]
    [InlineData("+33612345678", SensitiveKinds.Phone)]
    public void Kinds_Detected(string word, SensitiveKinds kind) =>
        Assert.Single(SensitiveData.Find([Line(0, "x", word, "y")], kind));

    [Fact]
    public void OnlyRequestedKinds()
    {
        var line = Line(0, "jean@exemple.fr", "06", "12", "34", "56", "78");
        Assert.Single(SensitiveData.Find([line], SensitiveKinds.Email));
        Assert.Equal(2, SensitiveData.Find([line], SensitiveKinds.Email | SensitiveKinds.Phone).Count);
        Assert.Empty(SensitiveData.Find([Line(0, "rien", "de", "sensible")], SensitiveKinds.All));
    }

    [Fact]
    public void Simplify_OneBarPerLine_VerticallyCentered()
    {
        var bars = Simplify.Bars([Line(0, "Titre"), Line(30, "Un", "texte")]);
        Assert.Equal(2, bars.Count);
        Assert.Equal(new RectI(0, 4, 50, 12), bars[0]); // 60 % de la hauteur, centré
    }

    [Fact]
    public void AddMany_IsOneUndoStep()
    {
        var doc = new CaptureDocument(new PixelBuffer(50, 50));
        doc.AddMany([new HighlightObject(new RectI(0, 0, 5, 5), 0xFFFFEB3B), new HighlightObject(new RectI(5, 5, 5, 5), 0xFFFFEB3B)]);
        Assert.Equal(2, doc.Objects.Count);
        doc.Undo();
        Assert.Empty(doc.Objects);
    }
}
