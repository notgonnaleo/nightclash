using Nightclash.Launcher.Models;
using Nightclash.Launcher.Repositories;

namespace Nightclash.Launcher.Services;

/// <summary>
/// The save manager: shows the mod's save and changes it, always with the game closed.
/// The changes return null when they worked, else what went wrong in words for the player.
/// </summary>
public static class SaveService
{
    /// <summary>
    /// The longest name a character can have.
    /// </summary>
    public const int LongestName = SaveFileRepository.LongestName;

    /// <summary>
    /// The player's saves as they are on disk now.
    /// </summary>
    public static SaveOverview GetSaves()
    {
        SteamAccount? account = SteamRepository.GetLastAccount();
        if (account == null)
        {
            return new SaveOverview { Problem = "No Steam account found. Sign in to Steam on this PC first." };
        }

        List<SaveCharacter> characters = [];
        bool hasSave = false;
        string? problem = null;
        try
        {
            string savePath = GetSavePath(account);
            hasSave = File.Exists(savePath);
            if (hasSave)
            {
                characters = SaveFileRepository.GetCharacters(File.ReadAllBytes(savePath));
            }
            if (characters.Count == 0)
            {
                problem = "No characters yet. Pick a save below, or start the game to create one.";
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            problem = error.Message;
        }
        return new SaveOverview
        {
            Account = account,
            Characters = characters,
            Problem = problem,
            HasSave = hasSave,
            HasSteamSave = File.Exists(SaveFolderRepository.GetSteamSavePath(account.SteamId)),
        };
    }

    /// <summary>
    /// Gives the character another name.
    /// </summary>
    public static Task<string?> UpdateName(int slot, string name)
    {
        string newName = name.Trim();
        if (newName.Length == 0 || newName.Length > LongestName || newName.Any(char.IsControl))
        {
            return Task.FromResult<string?>($"A name has 1 to {LongestName} characters.");
        }
        return RunChange((_, savePath) => SaveFileRepository.UpdateName(File.ReadAllBytes(savePath), slot, newName));
    }

    /// <summary>
    /// Adds the character with everything unlocked, in the first free slot. A player without a save gets one with only that character.
    /// </summary>
    public static Task<string?> AddUnlockedCharacter()
    {
        return RunChange((account, savePath) =>
        {
            byte[] unlockedSave = SaveFolderRepository.GetUnlockedSave();
            if (!File.Exists(savePath))
            {
                return SaveFileRepository.UpdateOwner(unlockedSave, account.SteamId);
            }
            return SaveFileRepository.AddCharacter(File.ReadAllBytes(savePath), unlockedSave, 0);
        });
    }

    /// <summary>
    /// Gives a player without a save of the mod the one with everything unlocked. A save that exists is never touched.
    /// </summary>
    public static async Task AddMissingSave()
    {
        SaveOverview saves = await Task.Run(GetSaves);
        if (!saves.HasSave)
        {
            await AddUnlockedCharacter();
        }
    }

    /// <summary>
    /// Replaces the mod's save with a copy of the normal game's.
    /// </summary>
    public static Task<string?> ImportSteamSave()
    {
        return RunChange((account, _) => GetImportedSave(account, SaveFolderRepository.GetSteamSavePath(account.SteamId)));
    }

    /// <summary>
    /// Replaces the mod's save with a copy of this file.
    /// </summary>
    public static Task<string?> ImportSave(string path)
    {
        return RunChange((account, _) => GetImportedSave(account, path));
    }

    /// <summary>
    /// The folder with the player's saves, or null when there is none yet.
    /// </summary>
    public static string? GetSaveDirectory()
    {
        SteamAccount? account = SteamRepository.GetLastAccount();
        string? directory = account != null ? SaveFolderRepository.GetSaveDirectory(account.SteamId) : null;
        return Directory.Exists(directory) ? directory : null;
    }

    private static async Task<string?> RunChange(Func<SteamAccount, string, byte[]> getNewSave)
    {
        SteamAccount? account = SteamRepository.GetLastAccount();
        if (account == null)
        {
            return "No Steam account found. Sign in to Steam on this PC first.";
        }

        try
        {
            await Task.Run(() =>
            {
                string savePath = GetSavePath(account);
                byte[] save = getNewSave(account, savePath);
                SaveFileRepository.CheckSave(save);

                // The game writes its save when it closes, over anything changed here.
                if (GameFilesRepository.IsGameRunning())
                {
                    throw new IOException("Close the game first.");
                }
                SaveFolderRepository.UpdateSave(savePath, save);
            });
            return null;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return "The save file is not there any more.";
        }
        catch (UnauthorizedAccessException)
        {
            return "Windows did not let the launcher change the save. Close anything that uses it and try again.";
        }
        catch (Exception error) when (error is IOException or InvalidDataException)
        {
            return error.Message;
        }
    }

    private static string GetSavePath(SteamAccount account)
    {
        return SaveFolderRepository.GetSavePath(account.SteamId, GameFilesRepository.GetGameDirectory());
    }

    private static byte[] GetImportedSave(SteamAccount account, string path)
    {
        byte[] save = File.ReadAllBytes(path);
        return SaveFileRepository.GetOwner(save) == account.SteamId ? save : SaveFileRepository.UpdateOwner(save, account.SteamId);
    }
}
