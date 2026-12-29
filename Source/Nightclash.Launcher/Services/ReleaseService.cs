using System.Security.Cryptography;
using Nightclash.Shared.Models;

namespace Nightclash.Launcher.Services;

/// <summary>
/// The versions of the mod this player can install: from our API, or from GitHub when the API does not answer.
/// </summary>
public static class ReleaseService
{
    /// <summary>
    /// The newest stable, and the newest beta when this player has access. Empty when neither our API nor GitHub answers.
    /// </summary>
    public static async Task<List<ModRelease>> GetReleases()
    {
        // A test folder stands in for everything.
        bool isLocalTest = !string.IsNullOrEmpty(GitHubReleaseService.LocalDirectory);
        List<ModRelease> releases = isLocalTest ? [] : await NightclashApiService.GetReleases() ?? [];
        if (!releases.Any(release => release.Channel == ReleaseChannel.Stable))
        {
            ModRelease? stable = await GitHubReleaseService.GetLatestRelease();
            if (stable != null)
            {
                releases.Insert(0, stable);
            }
        }
        return releases;
    }

    /// <summary>
    /// The newest stable release, or null when it cannot be reached.
    /// </summary>
    public static async Task<ModRelease?> GetLatestRelease()
    {
        List<ModRelease> releases = await GetReleases();
        return releases.FirstOrDefault(release => release.Channel == ReleaseChannel.Stable);
    }

    /// <summary>
    /// Downloads the release's zip and checks that it is the published one. Progress goes from 0 to 1.
    /// </summary>
    public static async Task DownloadMod(ModRelease release, string targetPath, IProgress<double> progress)
    {
        await using Stream source = release.Channel == ReleaseChannel.Beta
            ? await NightclashApiService.OpenReleaseFile(release)
            : await GitHubReleaseService.OpenReleaseFile(release);
        await SaveDownload(source, release.Zip, targetPath, progress);
    }

    /// <summary>
    /// Saves a download and checks that it is the published file. Progress goes from 0 to 1.
    /// </summary>
    public static async Task SaveDownload(Stream source, ReleaseFile file, string targetPath, IProgress<double> progress)
    {
        await using (FileStream target = File.Create(targetPath))
        {
            await CopyWithProgress(source, target, file.Size, progress);
        }

        await using FileStream downloaded = File.OpenRead(targetPath);
        string hash = Convert.ToHexString(await SHA256.HashDataAsync(downloaded));
        if (!hash.Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("The download arrived damaged. Try again.");
        }
    }

    private static async Task CopyWithProgress(Stream source, Stream target, long size, IProgress<double> progress)
    {
        TimeSpan longestSilence = TimeSpan.FromSeconds(30);

        byte[] buffer = new byte[81920];
        long copied = 0;
        while (true)
        {
            using CancellationTokenSource silence = new(longestSilence);
            int read = await source.ReadAsync(buffer, silence.Token);
            if (read == 0)
            {
                return;
            }
            await target.WriteAsync(buffer.AsMemory(0, read));
            copied += read;
            progress.Report(Math.Min(1, (double)copied / size));
        }
    }
}
