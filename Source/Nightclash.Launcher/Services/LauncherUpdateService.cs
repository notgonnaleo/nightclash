using System.ComponentModel;
using System.Reflection;
using Nightclash.Launcher.Models;
using Nightclash.Launcher.Repositories;
using Nightclash.Shared.Models;

namespace Nightclash.Launcher.Services;

/// <summary>
/// The launcher's own versions: which one this player should have, and changing to it.
/// </summary>
public static class LauncherUpdateService
{
    /// <summary>
    /// The version of this launcher, such as "1.0.0-beta.2".
    /// </summary>
    public static string GetInstalledVersion()
    {
        string version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        return version.Split('+')[0]; // the rest is the commit
    }

    /// <summary>
    /// Which versions the player gets: what they chose in the settings, else the sort they downloaded.
    /// </summary>
    public static ReleaseChannel GetChannel()
    {
        ReleaseChannel? chosen = LauncherSettingsRepository.GetSettings().LauncherChannel;
        if (chosen != null)
        {
            return chosen.Value;
        }
        return IsBeta(GetInstalledVersion()) ? ReleaseChannel.Beta : ReleaseChannel.Stable;
    }

    /// <summary>
    /// Remembers which versions the player gets.
    /// </summary>
    public static void UpdateChannel(ReleaseChannel channel)
    {
        LauncherSettings settings = LauncherSettingsRepository.GetSettings();
        settings.LauncherChannel = channel;
        LauncherSettingsRepository.UpdateSettings(settings);
    }

    /// <summary>
    /// The newest stable, and the newest beta when this player has access. Empty when our API does not answer.
    /// </summary>
    public static async Task<List<LauncherRelease>> GetReleases()
    {
        return await NightclashApiService.GetLauncherReleases() ?? [];
    }

    /// <summary>
    /// The release this launcher has to change to, or null when it stays as it is.
    /// </summary>
    public static LauncherRelease? GetUpdate(List<LauncherRelease> releases)
    {
        const string DevelopmentVersion = "0.0.0-dev"; // built by us, not by "build launcher"

        string installedVersion = GetInstalledVersion();
        return installedVersion != DevelopmentVersion ? GetUpdate(releases, GetChannel(), installedVersion) : null;
    }

    /// <summary>
    /// Stable: the newest stable, also when that means going back from a beta. Beta: the newest of all, never an older one.
    /// </summary>
    public static LauncherRelease? GetUpdate(List<LauncherRelease> releases, ReleaseChannel channel, string installedVersion)
    {
        LauncherRelease? stable = releases.FirstOrDefault(release => release.Channel == ReleaseChannel.Stable);
        LauncherRelease? beta = releases.FirstOrDefault(release => release.Channel == ReleaseChannel.Beta);
        if (channel == ReleaseChannel.Stable)
        {
            return stable != null && (IsBeta(installedVersion) || IsNewer(stable.Version, installedVersion)) ? stable : null;
        }

        bool isBetaNewest = beta != null && (stable == null || IsNewer(beta.Version, stable.Version));
        LauncherRelease? newest = isBetaNewest ? beta : stable;
        return newest != null && IsNewer(newest.Version, installedVersion) ? newest : null;
    }

    /// <summary>
    /// Downloads the release and leaves it ready to take this launcher's place. Null when all that is left is to close this one: the
    /// new one opens by itself. Else why it did not work, in words for the player.
    /// </summary>
    public static async Task<string?> InstallUpdate(LauncherRelease release, IProgress<double> progress)
    {
        try
        {
            LauncherUpdateRepository.CheckCanReplace();
            string downloadPath = LauncherUpdateRepository.GetDownloadPath();
            await using (Stream source = release.Channel == ReleaseChannel.Beta
                ? await NightclashApiService.OpenReleaseFile(release)
                : await GitHubReleaseService.OpenReleaseFile(release))
            {
                await ReleaseService.SaveDownload(source, release.File, downloadPath, progress);
            }

            // A tester who goes from a beta to the stable that came out of it still gets the next beta.
            UpdateChannel(GetChannel());
            await Task.Run(LauncherUpdateRepository.StartInstaller);
            return null;
        }
        catch (InvalidDataException error)
        {
            return error.Message;
        }
        catch (UnauthorizedAccessException)
        {
            return "Windows does not let the launcher change its own folder. Move the launcher to another one, such as the Desktop.";
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException or Win32Exception)
        {
            return "The new version of the launcher could not be downloaded. Try again later.";
        }
    }

    private static bool IsBeta(string version)
    {
        return version.Contains("-beta.");
    }

    /// <summary>
    /// True when the version came after the other one: 1.0.0-beta.2 after 1.0.0-beta.1, and 1.0.0 after all of its betas.
    /// </summary>
    private static bool IsNewer(string version, string otherVersion)
    {
        int order = VersionService.GetVersionNumber(version).CompareTo(VersionService.GetVersionNumber(otherVersion));
        return order != 0 ? order > 0 : GetBetaNumber(version) > GetBetaNumber(otherVersion);
    }

    private static int GetBetaNumber(string version)
    {
        return IsBeta(version) ? int.Parse(version.Split("-beta.")[1]) : int.MaxValue;
    }
}
