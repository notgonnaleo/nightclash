using System.Text.RegularExpressions;
using Microsoft.Win32;
using Nightclash.Launcher.Models;

namespace Nightclash.Launcher.Repositories;

/// <summary>
/// What Steam itself keeps on this PC: its folder and the accounts that signed in.
/// </summary>
public static class SteamRepository
{
    /// <summary>
    /// The folder Steam is installed in, or null.
    /// </summary>
    public static string? GetSteamDirectory()
    {
        const string SteamKey = @"HKEY_CURRENT_USER\Software\Valve\Steam";

        string? directory = Registry.GetValue(SteamKey, "SteamPath", null) as string;
        return string.IsNullOrEmpty(directory) ? null : directory;
    }

    /// <summary>
    /// The account that signed in to Steam last: the one the game starts with. Null when there is none.
    /// </summary>
    public static SteamAccount? GetLastAccount()
    {
        const string AccountPattern = "\"(\\d{17})\"\\s*\\{([^{}]*)\\}";

        string? steamDirectory = GetSteamDirectory();
        if (steamDirectory == null)
        {
            return null;
        }

        SteamAccount? lastAccount = null;
        long lastSignIn = -1;
        try
        {
            string accounts = File.ReadAllText(Path.Combine(steamDirectory, "config", "loginusers.vdf"));
            foreach (Match match in Regex.Matches(accounts, AccountPattern))
            {
                string fields = match.Groups[2].Value;
                long.TryParse(GetField(fields, "timestamp"), out long signIn);
                if (signIn > lastSignIn)
                {
                    lastSignIn = signIn;
                    lastAccount = new SteamAccount
                    {
                        SteamId = ulong.Parse(match.Groups[1].Value),
                        Name = GetField(fields, "PersonaName") ?? "",
                    };
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        return lastAccount;
    }

    private static string? GetField(string fields, string name)
    {
        Match match = Regex.Match(fields, $"\"{name}\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase);
        return match.Success ? Regex.Replace(match.Groups[1].Value, @"\\(.)", "$1") : null;
    }
}
