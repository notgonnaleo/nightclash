using System.Reflection;
using Nightclash.Launcher.Models;
using Nightclash.Launcher.Repositories;

namespace Nightclash.Launcher.Services;

/// <summary>
/// The launcher's settings, and what the Settings page tells about this PC.
/// </summary>
public static class SettingsService
{
    /// <summary>
    /// True when the background moves.
    /// </summary>
    public static bool IsBackgroundAnimated()
    {
        return LauncherSettingsRepository.GetSettings().IsBackgroundAnimated;
    }

    /// <summary>
    /// Remembers whether the background moves.
    /// </summary>
    public static void UpdateBackgroundAnimated(bool isAnimated)
    {
        LauncherSettings settings = LauncherSettingsRepository.GetSettings();
        settings.IsBackgroundAnimated = isAnimated;
        LauncherSettingsRepository.UpdateSettings(settings);
    }

    /// <summary>
    /// The log of the last time the mod ran, or null when there is none yet.
    /// </summary>
    public static string? GetNewestLog()
    {
        string? gameDirectory = GameFilesRepository.GetGameDirectory();
        return gameDirectory != null ? GameFilesRepository.GetNewestLog(gameDirectory) : null;
    }

    /// <summary>
    /// True when there is something to uninstall, even an incomplete mod.
    /// </summary>
    public static bool IsModInstalled()
    {
        string? gameDirectory = GameFilesRepository.GetGameDirectory();
        return gameDirectory != null && GameFilesRepository.IsModInstalled(gameDirectory);
    }

    /// <summary>
    /// The versions of the launcher, the mod and Seamless Co-op.
    /// </summary>
    public static InstalledVersions GetVersions()
    {
        const string NotInstalled = "not installed";

        string launcher = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        string? gameDirectory = GameFilesRepository.GetGameDirectory();
        string? mod = gameDirectory != null ? GameFilesRepository.GetModVersion(gameDirectory) : null;
        string? coopHash = gameDirectory != null ? GameFilesRepository.GetSeamlessCoopHash(gameDirectory) : null;
        return new InstalledVersions
        {
            Launcher = "v" + launcher.Split('+')[0],
            Mod = mod != null ? "v" + mod : IsModInstalled() ? "files missing" : NotInstalled,
            SeamlessCoop = coopHash != null ? $"installed ({coopHash[..8]})" : NotInstalled,
        };
    }
}
