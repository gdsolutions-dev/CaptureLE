using CaptureLE.Core;

namespace CaptureLE.Tests;

public class AutoRecordTests
{
    static string TempDir() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ar-" + Guid.NewGuid())).FullName;
    static readonly DateTime At = new(2026, 10, 31, 9, 5, 3);

    [Fact]
    public void DateToken_Formatted() =>
        Assert.Equal("a_2026-10-31.png", Path.GetFileName(AutoRecord.Resolve(TempDir(), "a_{yyyy-MM-dd}", false, At)));

    [Fact]
    public void Existing_GetsSuffix_UnlessOverwrite()
    {
        var d = TempDir();
        File.WriteAllText(Path.Combine(d, "x.png"), "");
        Assert.Equal("x (2).png", Path.GetFileName(AutoRecord.Resolve(d, "x", false, At)));
        Assert.Equal("x.png", Path.GetFileName(AutoRecord.Resolve(d, "x", true, At)));
    }

    [Fact]
    public void Counter_TakesFirstFree()
    {
        var d = TempDir();
        File.WriteAllText(Path.Combine(d, "s1.png"), "");
        File.WriteAllText(Path.Combine(d, "s2.png"), "");
        Assert.Equal("s3.png", Path.GetFileName(AutoRecord.Resolve(d, "s{n}", false, At)));
    }

    [Fact]
    public void InvalidChars_Replaced() =>
        Assert.Equal("a_b.png", Path.GetFileName(AutoRecord.Resolve(TempDir(), "a?b", false, At)));
}
