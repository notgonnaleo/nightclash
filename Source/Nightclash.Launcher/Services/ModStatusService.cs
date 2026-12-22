using Nightclash.Launcher.Models;
using Nightclash.Launcher.Repositories;

namespace Nightclash.Launcher.Services;

/// <summary>
/// Whether the player can play, and what is missing when they cannot.
/// </summary>
public static class ModStatusService
{
    /// <summary>
    /// Looks at the disk again on every call, so it is right after the player installs or deletes something.
    /// </summary>
    public static ModStatus GetModStatus()
    {
        string? gameDirectory = GameFilesRepository.GetGameDirectory();
        if (gameDirectory == null)
        {
            return new ModStatus { State = ModState.GameNotFound };
        }
        if (!GameFilesRepository.IsSeamlessCoopInstalled(gameDirectory))
        {
            return new ModStatus { State = ModState.SeamlessCoopNotInstalled };
        }
        if (!GameFilesRepository.IsModInstalled(gameDirectory))
        {
            return new ModStatus { State = ModState.ModNotInstalled };
        }

        List<string> missingFiles = GameFilesRepository.GetMissingModFiles(gameDirectory);
        if (missingFiles.Count > 0)
        {
            return new ModStatus { State = ModState.FilesMissing, MissingFiles = missingFiles };
        }
        if (GameFilesRepository.IsGameRunning())
        {
            return new ModStatus { State = ModState.GameRunning };
        }
        return new ModStatus { State = ModState.Ready };
    }
}
