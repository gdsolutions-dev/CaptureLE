using CaptureLE.Core;

namespace CaptureLE.Tests;

public class TextTests
{
    static TextObject Text(string s = "Bonjour") => new(new RectI(10, 10, 100, 30), s, TextStyle.Default, AutoWidth: true);

    [Fact]
    public void WithRect_FixesWidth_AndRefitsHeight()
    {
        var previous = TextObject.Measurer;
        TextObject.Measurer = t => t with { Rect = t.Rect with { Height = 55 } }; // hauteur imposée par le texte
        try
        {
            var r = (TextObject)Text().WithRect(new RectI(0, 0, 200, 10));
            Assert.False(r.AutoWidth);
            Assert.Equal(new RectI(0, 0, 200, 55), r.Rect);
        }
        finally { TextObject.Measurer = previous; }
    }

    [Fact]
    public void Fit_WithoutMeasurer_Unchanged() => Assert.Equal(Text(), TextObject.Fit(Text()));

    [Fact]
    public void Offset_MovesRect() => Assert.Equal(new RectI(15, 5, 100, 30), ((TextObject)Text().Offset(5, -5)).Rect);

    [Fact]
    public void Bounds_GrowWithShadowAndOutline()
    {
        var plain = Text();
        var fancy = plain with { Style = plain.Style with { Shadow = true, Outline = true } };
        Assert.Equal(plain.Rect, plain.Bounds);
        Assert.True(fancy.Bounds.Width > plain.Bounds.Width && fancy.Bounds.X < plain.Bounds.X);
    }

    [Fact]
    public void IsBlank()
    {
        Assert.True(Text("  \r\n ").IsBlank);
        Assert.False(Text("a").IsBlank);
    }

    [Fact]
    public void Hidden_SkippedInCompose_WithoutUndoOrDirty()
    {
        var img = new PixelBuffer(10, 10);
        var doc = new CaptureDocument(img);
        var hl = new HighlightObject(new RectI(0, 0, 10, 10), 0xFF000000); // noircit tout
        Array.Fill(img.Pixels, (byte)255);
        doc.Add(hl);
        doc.MarkClean();
        int changes = 0;
        doc.Changed += () => changes++;
        doc.SetHidden(hl);
        Assert.Equal(0xFFFFFFFFu, doc.Compose().GetBgra(5, 5)); // masqué pendant l'édition
        Assert.False(doc.IsDirty);
        Assert.Equal(1, changes);
        doc.SetHidden(null);
        Assert.Equal(0xFF000000u, doc.Compose().GetBgra(5, 5));
        doc.Undo();
        Assert.Empty(doc.Objects); // masquer n'a pas ajouté de pas d'annulation
    }

    [Fact]
    public void Settings_RoundTrip_TextStyle()
    {
        var path = Path.Combine(Path.GetTempPath(), "capturele-test-" + Guid.NewGuid() + ".json");
        var style = TextStyle.Default with { Font = "Consolas", Size = 40, Italic = true, Align = TextAlign.Center, Background = 0xFFFFFFFF };
        new AppSettings { Text = style }.Save(path);
        Assert.Equal(style, AppSettings.Load(path).Text);
        File.Delete(path);
    }
}
