using CaptureLE.Core;

namespace CaptureLE.Tests;

public class AutoSaveTests
{
    static string NewDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "capturele-autosave-" + Guid.NewGuid());
        Directory.CreateDirectory(d);
        return d;
    }

    [Fact]
    public void FileName_SortsChronologically() =>
        Assert.Equal("Capture_2026-10-26_09-05-03-007.png", AutoSave.FileName(new DateTime(2026, 10, 26, 9, 5, 3, 7)));

    [Fact]
    public void Prune_KeepsNewest()
    {
        var d = NewDir();
        for (int i = 0; i < 5; i++) File.WriteAllText(Path.Combine(d, AutoSave.FileName(new DateTime(2026, 1, 1, 0, 0, i))), "");
        File.WriteAllText(Path.Combine(d, "autre.txt"), ""); // fichier étranger : jamais supprimé
        AutoSave.Prune(d, 2);
        var left = Directory.GetFiles(d).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "Capture_2026-01-01_00-00-03-000.png", "Capture_2026-01-01_00-00-04-000.png", "autre.txt" }, left);
        Directory.Delete(d, true);
    }

    [Fact]
    public void List_NewestFirst_OnlyCaptures()
    {
        var d = NewDir();
        foreach (var sec in new[] { 2, 0, 1 }) File.WriteAllText(Path.Combine(d, AutoSave.FileName(new DateTime(2026, 1, 1, 0, 0, sec))), "");
        File.WriteAllText(Path.Combine(d, "autre.png"), "");
        Assert.Equal(new[] { "Capture_2026-01-01_00-00-02-000.png", "Capture_2026-01-01_00-00-01-000.png", "Capture_2026-01-01_00-00-00-000.png" },
            AutoSave.List(d).Select(Path.GetFileName).ToArray());
        Directory.Delete(d, true);
    }

    [Fact]
    public void List_MissingDir_Empty() => Assert.Empty(AutoSave.List(Path.Combine(Path.GetTempPath(), "nope-" + Guid.NewGuid())));

    [Fact]
    public void Prune_Zero_RemovesAllCaptures()
    {
        var d = NewDir();
        File.WriteAllText(Path.Combine(d, AutoSave.FileName(DateTime.Now)), "");
        AutoSave.Prune(d, 0);
        Assert.Empty(Directory.GetFiles(d));
        Directory.Delete(d, true);
    }

    [Fact]
    public void Prune_MissingDir_NoError() => AutoSave.Prune(Path.Combine(Path.GetTempPath(), "nope-" + Guid.NewGuid()), 3);

    [Fact]
    public void Setting_DefaultsTo30() => Assert.Equal(30, new AppSettings().AutoSaveCount);
}
