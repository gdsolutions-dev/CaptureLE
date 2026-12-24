using System.Security.Cryptography;
using System.Text;

namespace CaptureLE.Core;

/// <summary>Chiffre un secret (clé API) pour l'utilisateur Windows courant (DPAPI) : le fichier de réglages copié ailleurs ne le révèle pas.</summary>
public static class Secrets
{
    const string Prefix = "dpapi:";

    public static string Protect(string plain) =>
        Prefix + Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser));

    /// <summary>Valeur illisible (autre utilisateur ou machine, fichier abîmé) → chaîne vide : le client ressaisit sa clé.</summary>
    public static string Unprotect(string stored)
    {
        if (!stored.StartsWith(Prefix, StringComparison.Ordinal)) return "";
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored[Prefix.Length..]), null, DataProtectionScope.CurrentUser)); }
        catch (Exception e) when (e is CryptographicException or FormatException) { return ""; }
    }
}
