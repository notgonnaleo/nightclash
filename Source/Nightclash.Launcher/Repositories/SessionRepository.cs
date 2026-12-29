using System.Security.Cryptography;
using System.Text;

namespace Nightclash.Launcher.Repositories;

/// <summary>
/// The sign-in's token on disk: %LOCALAPPDATA%\Nightclash\session.dat, encrypted by Windows for this Windows user only.
/// </summary>
public static class SessionRepository
{
    private static readonly string SessionPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nightclash", "session.dat");

    /// <summary>
    /// The saved token, or null when nobody is signed in or the file cannot be read.
    /// </summary>
    public static string? GetToken()
    {
        try
        {
            if (!File.Exists(SessionPath))
            {
                return null;
            }
            byte[] token = ProtectedData.Unprotect(File.ReadAllBytes(SessionPath), null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(token);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return null;
        }
    }

    /// <summary>
    /// Saves the token, or removes it when it is null.
    /// </summary>
    public static void UpdateToken(string? token)
    {
        if (token == null)
        {
            if (File.Exists(SessionPath))
            {
                File.Delete(SessionPath);
            }
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(SessionPath)!);
        File.WriteAllBytes(SessionPath, ProtectedData.Protect(Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser));
    }
}
