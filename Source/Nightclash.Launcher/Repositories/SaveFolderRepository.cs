using Avalonia.Platform;

namespace Nightclash.Launcher.Repositories;

/// <summary>
/// The save files on this PC, in %APPDATA%\Nightreign\(Steam ID): the mod's own (.co2) and the normal game's (.sl2).
/// The normal game's save is only ever read.
/// </summary>
public static class SaveFolderRepository
{
    /// <summary>
    /// The folder with this account's saves.
    /// </summary>
    public static string GetSaveDirectory(ulong steamId)
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Nightreign", steamId.ToString());
    }

    /// <summary>
    /// The mod's save. Seamless Co-op's settings choose its extension.
    /// </summary>
    public static string GetSavePath(ulong steamId, string? gameDirectory)
    {
        string extension = gameDirectory != null ? GetSaveExtension(gameDirectory) : "co2";
        if (extension.Equals("sl2", StringComparison.OrdinalIgnoreCase) || !extension.All(char.IsAsciiLetterOrDigit))
        {
            throw new InvalidDataException("Seamless Co-op is set to use the normal game's save. Set save_file_extension back to co2 in nrsc_settings.ini.");
        }
        return Path.Combine(GetSaveDirectory(steamId), "NR0000." + extension);
    }

    /// <summary>
    /// The normal game's save. Never write to it.
    /// </summary>
    public static string GetSteamSavePath(ulong steamId)
    {
        return Path.Combine(GetSaveDirectory(steamId), "NR0000.sl2");
    }

    /// <summary>
    /// Replaces the mod's save. The old one stays next to it, as one .nightclash.bak file. The new one is written to its own file first,
    /// so the PC going off halfway never leaves half a save.
    /// </summary>
    public static void UpdateSave(string savePath, byte[] save)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(savePath)!);
        string newPath = savePath + ".new";
        try
        {
            File.WriteAllBytes(newPath, save);
            if (File.Exists(savePath))
            {
                File.Copy(savePath, savePath + ".nightclash.bak", true);
            }
            File.Move(newPath, savePath, true);
        }
        finally
        {
            File.Delete(newPath);
        }
    }

    /// <summary>
    /// The save that comes with the launcher, with everything unlocked. It still has to be given to the player's Steam account.
    /// </summary>
    public static byte[] GetUnlockedSave()
    {
        using Stream file = AssetLoader.Open(new Uri("avares://Nightclash.Launcher/Assets/starter.sl2"));
        using MemoryStream save = new();
        file.CopyTo(save);
        return save.ToArray();
    }

    private static string GetSaveExtension(string gameDirectory)
    {
        string settingsPath = Path.Combine(gameDirectory, "SeamlessCoop", "nrsc_settings.ini");
        if (File.Exists(settingsPath))
        {
            foreach (string line in File.ReadLines(settingsPath))
            {
                string[] setting = line.Split(';')[0].Split('=');
                if (setting.Length == 2 && setting[0].Trim().Equals("save_file_extension", StringComparison.OrdinalIgnoreCase))
                {
                    string extension = setting[1].Trim();
                    return extension != "" ? extension : "co2";
                }
            }
        }
        return "co2";
    }
}
