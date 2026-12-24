using System.Windows.Interop;
using CaptureLE.Core;

namespace CaptureLE;

/// <summary>Raccourci global via RegisterHotKey sur une fenêtre message-only.</summary>
sealed class HotkeyManager : IDisposable
{
    const int Id = 1;
    readonly HwndSource _source;

    public Hotkey? Current { get; private set; }

    public HotkeyManager(Action pressed)
    {
        _source = new HwndSource(new HwndSourceParameters("CaptureLEHotkey") { ParentWindow = new IntPtr(-3) });
        _source.AddHook((IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            if (msg == Native.WM_HOTKEY && wParam == Id) { pressed(); handled = true; }
            return IntPtr.Zero;
        });
    }

    /// <summary>Remplace le raccourci actif. Échec → l'ancien reste enregistré.</summary>
    public bool TryRegister(Hotkey h)
    {
        var previous = Current;
        Unregister();
        if (Native.RegisterHotKey(_source.Handle, Id, (uint)h.Modifiers | Native.MOD_NOREPEAT, (uint)h.VirtualKey))
        {
            Current = h;
            return true;
        }
        if (previous is { } p) TryRegister(p);
        return false;
    }

    public void Unregister()
    {
        if (Current is null) return;
        Native.UnregisterHotKey(_source.Handle, Id);
        Current = null;
    }

    public void Dispose()
    {
        Unregister();
        _source.Dispose();
    }
}
