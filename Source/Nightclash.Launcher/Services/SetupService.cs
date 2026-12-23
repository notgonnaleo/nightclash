using System.Diagnostics;
using System.Threading.Channels;
using Nightclash.Launcher.Models;
using Nightclash.Launcher.Repositories;
using Nightclash.Shared.Models;

namespace Nightclash.Launcher.Services;

/// <summary>
/// What the setup does: choose the game's folder, install Seamless Co-op, install Nightclash and uninstall it.
/// The installs return null when they worked, else what went wrong in words for the player.
/// </summary>
public static class SetupService
{
    /// <summary>
    /// The first step that still has something to do. The chosen release has to be the installed one; null = any will do.
    /// </summary>
    public static SetupStep GetNextStep(ModRelease? chosenRelease)
    {
        switch (ModStatusService.GetModStatus().State)
        {
            case ModState.GameNotFound:
                return SetupStep.GameFolder;
            case ModState.SeamlessCoopNotInstalled:
                return SetupStep.SeamlessCoop;
            case ModState.ModNotInstalled:
            case ModState.FilesMissing:
                return SetupStep.Nightclash;
            default:
                if (VersionService.NeedsInstall(chosenRelease))
                {
                    return SetupStep.Nightclash;
                }
                return SaveService.HasSave() ? SetupStep.Done : SetupStep.Save;
        }
    }

    /// <summary>
    /// The game's folder in use, or null when it is not found.
    /// </summary>
    public static string? GetGameDirectory()
    {
        return GameFilesRepository.GetGameDirectory();
    }

    /// <summary>
    /// Uses the folder the player chose, the game's own or the one above it. False when the game is in neither.
    /// </summary>
    public static bool UpdateGameDirectory(string directory)
    {
        string innerDirectory = Path.Combine(directory, "Game");
        string gameDirectory = GameFilesRepository.IsGameDirectory(innerDirectory) ? innerDirectory : directory;
        if (!GameFilesRepository.IsGameDirectory(gameDirectory))
        {
            return false;
        }

        LauncherSettings settings = LauncherSettingsRepository.GetSettings();
        settings.GameDirectory = gameDirectory;
        LauncherSettingsRepository.UpdateSettings(settings);
        return true;
    }

    /// <summary>
    /// True when the installed Seamless Co-op is not the version the release needs.
    /// </summary>
    public static bool IsOtherSeamlessCoopVersion(ModRelease release)
    {
        string? gameDirectory = GameFilesRepository.GetGameDirectory();
        if (gameDirectory == null)
        {
            return false;
        }
        string? hash = GameFilesRepository.GetSeamlessCoopHash(gameDirectory);
        return hash != null && !hash.Equals(release.SeamlessCoop.NrscSha256, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Opens Seamless Co-op's files on Nexus Mods in the player's browser.
    /// </summary>
    public static void OpenSeamlessCoopPage()
    {
        const string NexusUrl = "https://www.nexusmods.com/eldenringnightreign/mods/3?tab=files";

        Process.Start(new ProcessStartInfo(NexusUrl) { UseShellExecute = true });
    }

    /// <summary>
    /// Finds the zip the player downloaded and installs it.
    /// </summary>
    public static async Task<string?> InstallSeamlessCoopFromDownloads()
    {
        string? zipPath = await Task.Run(InstallRepository.GetSeamlessCoopZip);
        if (zipPath == null)
        {
            return "There is no Seamless Co-op zip in your Downloads yet. Download the Main file first, or choose the zip yourself.";
        }
        return await InstallSeamlessCoop(zipPath);
    }

    /// <summary>
    /// Installs Seamless Co-op from this zip.
    /// </summary>
    public static Task<string?> InstallSeamlessCoop(string zipPath)
    {
        return RunInstall(gameDirectory => Task.Run(() => InstallRepository.InstallSeamlessCoop(gameDirectory, zipPath)));
    }

    /// <summary>
    /// Downloads the release and installs it.
    /// </summary>
    public static async Task<string?> InstallMod(ModRelease release, IProgress<double> progress)
    {
        Version lastOldVersion = new(0, 4, 7);

        string zipPath = Path.Combine(Path.GetTempPath(), $"nightclash-{Guid.NewGuid():N}.zip");
        try
        {
            return await RunInstall(async gameDirectory =>
            {
                await ReleaseService.DownloadMod(release, zipPath, progress);
                if (GameFilesRepository.IsGameRunning())
                {
                    throw new IOException("The game was opened during the download. Close it and try again.");
                }
                await Task.Run(() => InstallRepository.InstallMod(gameDirectory, zipPath));

                if (VersionService.GetVersionNumber(release.Version) > lastOldVersion)
                {
                    await Task.Run(MoveOldLoadouts);
                    if (release.Channel == ReleaseChannel.Stable)
                    {
                        await Task.Run(() => DeleteOldModFiles(gameDirectory));
                    }
                }
            });
        }
        finally
        {
            File.Delete(zipPath);
        }
    }

    /// <summary>
    /// The player came from a release up to v0.4.x: the new version gets a copy of their loadouts, in a beta too.
    /// Migration strategy related feature, remove this when all players are off this one.
    /// </summary>
    private static void MoveOldLoadouts()
    {
        try
        {
            OldModRepository.MoveLoadouts();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            throw new IOException($"Nightclash is installed, but your old loadouts were not copied: {error.Message}", error);
        }
    }

    /// <summary>
    /// The old version is deleted, only when a stable takes its place.
    /// Migration strategy related feature, remove this when all players are off this one.
    /// </summary>
    private static void DeleteOldModFiles(string gameDirectory)
    {
        try
        {
            OldModRepository.RemoveOldMod(gameDirectory);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"Nightclash is installed, but the old version was not fully removed: {error.Message}", error);
        }
    }

    /// <summary>
    /// Deletes Nightclash from the game's folder.
    /// </summary>
    public static Task<string?> UninstallMod()
    {
        return RunInstall(gameDirectory => Task.Run(() => InstallRepository.RemoveMod(gameDirectory)));
    }

    private static async Task<string?> RunInstall(Func<string, Task> install)
    {
        string? gameDirectory = GameFilesRepository.GetGameDirectory();
        if (gameDirectory == null)
        {
            return "Choose the game's folder first.";
        }
        if (GameFilesRepository.IsGameRunning())
        {
            return "Close the game first.";
        }

        try
        {
            await install(gameDirectory);
            return null;
        }
        catch (OperationCanceledException)
        {
            return "The download stopped answering. Check your connection and try again.";
        }
        catch (HttpRequestException)
        {
            return "Could not download Nightclash. Check your connection and try again.";
        }
        catch (UnauthorizedAccessException)
        {
            return "Windows did not let the launcher change the game's folder. Close anything that uses it and try again.";
        }
        catch (Exception error) when (error is IOException or InvalidDataException)
        {
            return error.Message;
        }
    }
}
