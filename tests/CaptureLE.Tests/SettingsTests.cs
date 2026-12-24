using CaptureLE.Core;

namespace CaptureLE.Tests;

public class SettingsTests
{
    static string TempFile() => Path.Combine(Path.GetTempPath(), "capturele-test-" + Guid.NewGuid() + ".json");

    [Fact]
    public void Missing_Defaults()
    {
        var s = AppSettings.Load(TempFile());
        Assert.True(s.OpenEditor);
        Assert.False(s.CaptureCursor);
        Assert.False(s.StartWithWindows);
        Assert.Equal(15, s.FillTolerance);
        Assert.Equal(60, s.BlurIntensity);
        Assert.Equal(BlurMode.Pixelate, s.BlurMode);
        Assert.Equal(0u, s.FillColor);
        Assert.Equal(Hotkey.Default, s.Hotkey);
        Assert.False(s.CompactCaptureBar);
        Assert.Equal(StepStyle.Default, s.Step);
    }

    [Fact]
    public void Corrupt_Defaults()
    {
        var path = TempFile();
        File.WriteAllText(path, "{{");
        Assert.Equal(15, AppSettings.Load(path).FillTolerance);
        File.Delete(path);
    }

    [Fact]
    public void RoundTrip()
    {
        var path = Path.Combine(Path.GetTempPath(), "capturele-test-" + Guid.NewGuid(), "settings.json");
        var hk = new Hotkey(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, 0x74);
        new AppSettings { CaptureCursor = true, FillTolerance = 42, Hotkey = hk, CompactCaptureBar = true, CaptureMode = CaptureArea.Window, Timer = true, TimerMode = TimerMode.Schedule, ScheduleTime = new(14, 30), Step = StepStyle.Default with { Sequence = StepSequence.Upper, Fill = 0xFF1E88E5 } }.Save(path);
        var s = AppSettings.Load(path);
        Assert.True(s.CaptureCursor);
        Assert.Equal(42, s.FillTolerance);
        Assert.Equal(hk, s.Hotkey);
        Assert.True(s.CompactCaptureBar);
        Assert.Equal(CaptureArea.Window, s.CaptureMode);
        Assert.Equal((true, TimerMode.Schedule, new TimeOnly(14, 30)), (s.Timer, s.TimerMode, s.ScheduleTime));
        Assert.Equal(StepStyle.Default with { Sequence = StepSequence.Upper, Fill = 0xFF1E88E5 }, s.Step);
        Directory.Delete(Path.GetDirectoryName(path)!, true);

        // Liste modifiée et destination choisie : relues à l'identique (une destination supprimée ne revient pas).
        var word = new Destination("Word", DestinationKind.Program, @"C:\Office\WINWORD.EXE");
        new AppSettings { Destinations = [word], ShareTo = word }.Save(path);
        s = AppSettings.Load(path);
        Assert.Equal([word], s.Destinations);
        Assert.Equal(word, s.ShareTo);
        Directory.Delete(Path.GetDirectoryName(path)!, true);
    }

    [Fact]
    public void Hotkey_Text()
    {
        Assert.Equal("Impr. écran", Hotkey.Default.ToString());
        Assert.Equal("Ctrl+Maj+C", Hotkey.Fallback.ToString());
        Assert.Equal("Ctrl+Alt+F5", new Hotkey(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, 0x74).ToString());
        Assert.Equal("Maj+Win+7", new Hotkey(HotkeyModifiers.Win | HotkeyModifiers.Shift, 0x37).ToString());
    }
}

public class HotkeyValidityTests
{
    [Fact]
    public void PlainEnter_Rejected() => Assert.False(new Hotkey(HotkeyModifiers.None, 0x0D).IsAllowed);

    [Fact]
    public void PlainLetter_Rejected() => Assert.False(new Hotkey(HotkeyModifiers.None, 0x43).IsAllowed);

    [Fact]
    public void PrintScreen_F5_Pause_Allowed()
    {
        Assert.True(Hotkey.Default.IsAllowed);
        Assert.True(new Hotkey(HotkeyModifiers.None, 0x74).IsAllowed);
        Assert.True(new Hotkey(HotkeyModifiers.None, 0x13).IsAllowed);
    }

    [Fact]
    public void SpecialKeyNames()
    {
        Assert.Equal("Maj+Verr. Maj", new Hotkey(HotkeyModifiers.Shift, 0x14).ToString());
        Assert.Equal("Pause", new Hotkey(HotkeyModifiers.None, 0x13).ToString());
        Assert.Equal("Ctrl+Inser", new Hotkey(HotkeyModifiers.Ctrl, 0x2D).ToString());
        Assert.Equal("Ctrl+Pavé 5", new Hotkey(HotkeyModifiers.Ctrl, 0x65).ToString());
    }

    [Fact]
    public void WithModifier_Allowed() => Assert.True(Hotkey.Fallback.IsAllowed);
}
