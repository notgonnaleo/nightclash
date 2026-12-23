using Nightclash.Launcher.Models;
using Nightclash.Launcher.Repositories;

namespace Nightclash.Launcher.Services;

/// <summary>
/// The mod's logs: every one goes to our server by itself, so we can see what went wrong in a player's game.
/// </summary>
public static class LogService
{
    /// <summary>
    /// Sends the logs that were not sent yet, the oldest first. What does not arrive goes the next time the launcher opens.
    /// </summary>
    public static async Task SendNewLogs(long steamId)
    {
        TimeSpan oldestLog = TimeSpan.FromDays(7);

        string? gameDirectory = GameFilesRepository.GetGameDirectory();
        if (gameDirectory == null)
        {
            return;
        }

        DateTime sentUntil = LauncherSettingsRepository.GetSettings().LogsSentUntil ?? DateTime.MinValue;
        DateTime oldestTime = DateTime.UtcNow - oldestLog;
        List<FileInfo> logs = GameFilesRepository.GetLogs(gameDirectory)
            .Where(log => log.LastWriteTimeUtc > sentUntil && log.LastWriteTimeUtc > oldestTime)
            .OrderBy(log => log.LastWriteTimeUtc)
            .ToList();
        foreach (FileInfo log in logs)
        {
            // The game still writes in the newest one.
            if (GameFilesRepository.IsGameRunning() || !await SendLog(steamId, log))
            {
                return;
            }
            UpdateSentUntil(log.LastWriteTimeUtc);
        }
    }

    /// <summary>
    /// False when the log has to be sent again later.
    /// </summary>
    private static async Task<bool> SendLog(long steamId, FileInfo log)
    {
        try
        {
            byte[] zip = await Task.Run(() => GameFilesRepository.GetZippedLog(log.FullName));
            return await NightclashApiService.SendLog(steamId, log.LastWriteTimeUtc, zip);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void UpdateSentUntil(DateTime time)
    {
        LauncherSettings settings = LauncherSettingsRepository.GetSettings();
        settings.LogsSentUntil = time;
        LauncherSettingsRepository.UpdateSettings(settings);
    }
}
