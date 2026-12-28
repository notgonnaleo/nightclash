using Nightclash.Launcher.Models;
using Nightclash.Launcher.Repositories;

namespace Nightclash.Launcher.Services;

/// <summary>
/// What the PLAY button does.
/// </summary>
public static class PlayService
{
    /// <summary>
    /// Starts the game with Seamless Co-op and the mod. Null when it is on its way, else why it did not start in words for the player.
    /// </summary>
    public static async Task<string?> StartGame()
    {
        string? gameDirectory = GameFilesRepository.GetGameDirectory();
        ModState state = ModStatusService.GetModStatus().State;
        if (state == ModState.GameRunning)
        {
            return "The game is already running.";
        }
        if (gameDirectory == null || state != ModState.Ready)
        {
            return "Some files are not there any more. Run the setup again.";
        }

        try
        {
            // Throws when Seamless Co-op would write over the normal game's save.
            SaveFolderRepository.GetSaveExtension(gameDirectory);

            bool isStarted = await Me3Repository.StartGame(gameDirectory);
            return isStarted ? null : "The mod loader stopped. Make sure Steam is running, then try again.";
        }
        catch (InvalidDataException error)
        {
            return error.Message;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return "Windows did not let the launcher use the game's folder. Close anything that uses it and try again.";
        }
    }

    /// <summary>
    /// Waits for the player to close the game.
    /// </summary>
    public static Task WaitForGameToClose()
    {
        return Me3Repository.WaitForGameToClose();
    }
}
