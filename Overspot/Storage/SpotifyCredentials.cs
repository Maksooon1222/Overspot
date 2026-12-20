using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Account = Overspot.SpotifyLogin.Account;

namespace Overspot;

internal static class SpotifyCredentials
{
    private static readonly string FileName = Path.Combine(Settings.Folder, "spotify.dat");

    internal static SpotifyLogin Load()
    {
        Account? saved = null;
        try
        {
            if (File.Exists(FileName))
                saved = JsonSerializer.Deserialize<Account>(
                    ProtectedData.Unprotect(File.ReadAllBytes(FileName), null, DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) when (ex is IOException or CryptographicException or JsonException or UnauthorizedAccessException) { }
        return new SpotifyLogin(SpotifyLogin.Http, saved, Persist);
    }

    private static void Persist(Account? data)
    {
        string temp = FileName + ".tmp";
        if (data == null)
        {
            if (File.Exists(temp)) File.Delete(temp);
            if (File.Exists(FileName)) File.Delete(FileName);
            return;
        }
        Directory.CreateDirectory(Settings.Folder);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(data);
        try
        {
            File.WriteAllBytes(temp, ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser));
            File.Move(temp, FileName, true);
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
}
