using Microsoft.Win32;

namespace CaptureLE;

static class Startup
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static void Apply(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
        key.DeleteValue("CaptureIt", throwOnMissingValue: false); // ancien nom
        if (enabled) key.SetValue("CaptureLE", $"\"{Environment.ProcessPath}\" --tray");
        else key.DeleteValue("CaptureLE", throwOnMissingValue: false);
    }
}
