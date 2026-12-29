using Nightclash.Launcher.Models;
using Nightclash.Launcher.Repositories;
using Nightclash.Shared.Models;

namespace Nightclash.Launcher.Services;

/// <summary>
/// The mod's logs and the launcher's crashes: all of them go to our server by themselves, so we can see what went wrong.
/// </summary>
public static class LogService
{
    /// <summary>
    /// Sends what made the launcher close by mistake. A crash that was sent is deleted, the others go the next time the launcher opens.
    /// </summary>
    public static async Task SendCrashes(long steamId)
    {
        foreach (FileInfo crash in CrashRepository.GetCrashes())
        {
            if (!await SendLog(steamId, crash, true))
            {
                return;
            }
            CrashRepository.DeleteCrash(crash);
        }
    }

    /// <summary>
    /// Sends the logs that were not sent yet, the oldest first. What does not arrive goes the next time the launcher opens.
    /// </summary>
    public static async Task SendNewLogs(long steamId)
    {
        // The player can have two launchers open, one of them next to the clock: only one sends, so no log goes twice.
        using Semaphore sending = new(1, 1, "Nightclash.Launcher.SendLogs");
        if (!sending.WaitOne(0))
        {
            return;
        }
        try
        {
            await SendLogsInOrder(steamId);
        }
        finally
        {
            sending.Release();
        }
    }

    private static async Task SendLogsInOrder(long steamId)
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
            if (GameFilesRepository.IsGameRunning() || !await SendLog(steamId, log, false))
            {
                return;
            }
            UpdateSentUntil(log.LastWriteTimeUtc);
        }
    }

    /// <summary>
    /// False when the log has to be sent again later.
    /// </summary>
    private static async Task<bool> SendLog(long steamId, FileInfo log, bool isLauncherCrash)
    {
        try
        {
            byte[] zip = await Task.Run(() => GameFilesRepository.GetZippedLog(log.FullName));
            LogUploadMeta meta = new() { SteamId = steamId, CreatedAt = log.LastWriteTimeUtc, IsLauncherCrash = isLauncherCrash };
            return await NightclashApiService.SendLog(meta, zip);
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
