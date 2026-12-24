using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CaptureLE.Core;

namespace CaptureLE;

/// <summary>Envoie une capture vers une destination (dossier, programme, e-mail, imprimante).</summary>
static class Share
{
    /// <returns>Message à afficher, ou null.</returns>
    public static string? Send(Destination d, PixelBuffer image)
    {
        switch (d.Kind)
        {
            case DestinationKind.Folder:
                return "Enregistrée dans " + Save(image, d.Path);
            case DestinationKind.Program:
                Process.Start(new ProcessStartInfo(d.Path, $"\"{Save(image, TempDir)}\"") { UseShellExecute = true });
                return null;
            case DestinationKind.Email:
                var file = Save(image, TempDir);
                // Fenêtre de rédaction modale chez certains clients : thread à part pour ne pas figer l'app.
                var t = new Thread(() => SendMail(file)) { IsBackground = true };
                t.SetApartmentState(ApartmentState.STA);
                t.Start();
                return null;
            case DestinationKind.Printer:
                Print(image);
                return null;
            default:
                return null;
        }
    }

    // ponytail: les copies pour programme / e-mail s'accumulent dans %TEMP% ; purge si le dossier gonfle.
    static string TempDir => Path.Combine(Path.GetTempPath(), "CaptureLE-partage");

    static string Save(PixelBuffer image, string dir)
    {
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, AutoSave.FileName(DateTime.Now));
        using var s = File.Create(path);
        ImageConvert.SavePng(image, s);
        return path;
    }

    static void Print(PixelBuffer image)
    {
        var dlg = new PrintDialog();
        if (dlg.ShowDialog() != true) return;
        var page = new Size(dlg.PrintableAreaWidth, dlg.PrintableAreaHeight);
        var img = new Image { Source = ImageConvert.ToBitmapSource(image), Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
        img.Measure(page);
        img.Arrange(new Rect(page));
        dlg.PrintVisual(img, "Capture");
    }

    // Simple MAPI : nouveau message avec la capture en pièce jointe dans le client de messagerie par défaut.
    static void SendMail(string file)
    {
        var desc = new MapiFileDesc { position = -1, pathName = file, fileName = Path.GetFileName(file) };
        var ptr = Marshal.AllocHGlobal(Marshal.SizeOf<MapiFileDesc>());
        try
        {
            Marshal.StructureToPtr(desc, ptr, false);
            var msg = new MapiMessage { subject = "Capture", fileCount = 1, files = ptr };
            int r = MAPISendMail(IntPtr.Zero, IntPtr.Zero, msg, MAPI_LOGON_UI | MAPI_DIALOG, 0);
            if (r > 1) // 1 = annulé par l'utilisateur
                Application.Current.Dispatcher.Invoke(() => AppDialog.Show(
                    $"Aucun client de messagerie n'a pu créer le message (code MAPI {r}).", "CaptureLE", MessageBoxButton.OK, MessageBoxImage.Warning));
        }
        finally
        {
            Marshal.DestroyStructure<MapiFileDesc>(ptr);
            Marshal.FreeHGlobal(ptr);
        }
    }

    const int MAPI_LOGON_UI = 0x1, MAPI_DIALOG = 0x8;

    [DllImport("MAPI32.DLL", CharSet = CharSet.Ansi)]
    static extern int MAPISendMail(IntPtr session, IntPtr hwnd, MapiMessage message, int flags, int reserved);

#pragma warning disable CS0169, CS0649 // champs lus par MAPI
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    sealed class MapiMessage
    {
        int reserved;
        public string? subject, noteText, messageType, dateReceived, conversationID;
        int flags;
        IntPtr originator;
        int recipCount;
        IntPtr recips;
        public int fileCount;
        public IntPtr files;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    struct MapiFileDesc
    {
        int reserved, flags;
        public int position;
        public string? pathName, fileName;
        IntPtr fileType;
    }
#pragma warning restore CS0169, CS0649
}
