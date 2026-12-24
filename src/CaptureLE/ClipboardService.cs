using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using CaptureLE.Core;

namespace CaptureLE;

/// <summary>Prévient quand l'outil de capture de Windows (Win+Maj+S) dépose une image dans le presse-papiers.
/// Reconnu au processus propriétaire : copier une image depuis un navigateur ou Paint ne déclenche rien.</summary>
sealed class SystemCaptureWatcher : IDisposable
{
    // ponytail: noms de processus connus des outils Windows 10/11 ; en ajouter ici si un autre outil s'avère utilisé.
    static readonly string[] Owners = ["ScreenClippingHost", "SnippingTool", "ScreenSketch"];
    readonly System.Windows.Interop.HwndSource _source;

    public SystemCaptureWatcher(Action<PixelBuffer> found)
    {
        _source = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("CaptureLEClipboard") { ParentWindow = new IntPtr(-3) });
        _source.AddHook((IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            if (msg == Native.WM_CLIPBOARDUPDATE && Native.ClipboardOwnerProcess() is { } name && Owners.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                try { if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } img) found(ImageConvert.FromBitmapSource(img)); }
                catch (COMException) { } // presse-papiers occupé : on rate cette capture plutôt que de bloquer
            }
            return IntPtr.Zero;
        });
        Native.AddClipboardFormatListener(_source.Handle);
    }

    public void Dispose()
    {
        Native.RemoveClipboardFormatListener(_source.Handle);
        _source.Dispose();
    }
}

static class ClipboardService
{
    public static void SetFiles(IEnumerable<string> paths)
    {
        var list = new System.Collections.Specialized.StringCollection();
        list.AddRange([.. paths]);
        Retry(() => Clipboard.SetFileDropList(list));
    }

    public static void SetText(string text) => Retry(() => Clipboard.SetText(text));

    static void Retry(Action set)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { set(); return; }
            catch (COMException) when (attempt < 2) { Thread.Sleep(100); } // presse-papiers occupé par une autre appli
        }
    }

    /// <summary>Bitmap standard (toutes applis) + "PNG" (garde la transparence pour Office, navigateurs…).</summary>
    public static void SetImage(PixelBuffer p)
    {
        var data = new DataObject();
        data.SetImage(ImageConvert.ToBitmapSource(p));
        var png = new MemoryStream();
        ImageConvert.SavePng(p, png);
        data.SetData("PNG", png, false);
        for (int attempt = 0; ; attempt++)
        {
            try { Clipboard.SetDataObject(data, true); return; }
            catch (COMException) when (attempt < 2) { Thread.Sleep(100); } // presse-papiers occupé par une autre appli
        }
    }
}
