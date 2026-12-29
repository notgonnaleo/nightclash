using Nightclash.Launcher.Repositories;
using Nightclash.Shared.Models;

namespace Nightclash.Launcher.Services;

/// <summary>
/// Which version of the mod this player should have.
/// </summary>
public static class VersionService
{
    /// <summary>
    /// True when the player may choose: our server only sends a beta to a player with beta access.
    /// </summary>
    public static bool CanChoose(List<ModRelease> releases)
    {
        return releases.Any(release => release.Channel == ReleaseChannel.Beta);
    }

    /// <summary>
    /// The release to show first: the stable, or the beta to a player who has one installed, until its stable comes out. Null when the
    /// player stays with what is installed: there is no release to be reached, or nothing newer for a player who cannot choose.
    /// </summary>
    public static ModRelease? GetDefaultRelease(List<ModRelease> releases)
    {
        string? installedVersion = GetInstalledVersion();
        ModRelease? stable = releases.FirstOrDefault(release => release.Channel == ReleaseChannel.Stable);
        if (CanChoose(releases))
        {
            ModRelease beta = releases.First(release => release.Channel == ReleaseChannel.Beta);
            if (stable == null)
            {
                return beta;
            }
            bool hasBeta = installedVersion != null && installedVersion.Contains("-beta.");
            bool isBetaNewest = GetVersionNumber(beta.Version) > GetVersionNumber(stable.Version); // 0.5.0 comes after 0.5.0-beta.9
            return hasBeta && isBetaNewest ? beta : stable;
        }
        if (stable == null || installedVersion == null)
        {
            return stable;
        }
        return GetVersionNumber(stable.Version) >= GetVersionNumber(installedVersion) ? stable : null;
    }

    /// <summary>
    /// True when the release is not the installed one.
    /// </summary>
    public static bool NeedsInstall(ModRelease? release)
    {
        return release != null && release.Version != GetInstalledVersion();
    }

    /// <summary>
    /// The version of the installed mod, or null.
    /// </summary>
    public static string? GetInstalledVersion()
    {
        string? gameDirectory = GameFilesRepository.GetGameDirectory();
        return gameDirectory != null ? GameFilesRepository.GetModVersion(gameDirectory) : null;
    }

    /// <summary>
    /// Keeps the installed version of a signed-in player up to date on the server.
    /// </summary>
    public static async Task UpdateServerVersion()
    {
        string? installedVersion = GetInstalledVersion();
        if (installedVersion != null && SessionRepository.GetToken() != null)
        {
            await NightclashApiService.UpdateModVersion(installedVersion);
        }
    }

    /// <summary>
    /// The numbers of a version, to compare them: 0.5.0 for "0.5.0-beta.1".
    /// </summary>
    public static Version GetVersionNumber(string version)
    {
        return Version.Parse(version.Split('-')[0]);
    }
}
