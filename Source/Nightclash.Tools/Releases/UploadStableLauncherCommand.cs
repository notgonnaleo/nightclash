using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Nightclash.Shared.Models;

namespace Nightclash.Tools.Releases;

/// <summary>
/// Publishes a stable of the launcher (BuildLauncherCommand): its exe goes to GitHub, then our server tells every launcher about it.
/// When it stops in the middle, running it again goes on from there.
/// </summary>
public static class UploadStableLauncherCommand
{
    /// <summary>
    /// Publishes that version, or the last stable built on this PC when it is null.
    /// </summary>
    public static async Task Run(string repoRoot, string? version, ServerClient server)
    {
        const string BuildCommand = "build launcher";

        string releasesDirectory = Path.Combine(repoRoot, "Releases", "launcher");
        version ??= ReleaseBuild.GetLastBuilt(releasesDirectory, ReleaseChannel.Stable, BuildCommand);
        string releaseJsonPath = Path.Combine(releasesDirectory, version, "release.json");
        string exePath = Path.Combine(releasesDirectory, version, "Nightclash-Launcher.exe");
        if (!File.Exists(releaseJsonPath) || !File.Exists(exePath))
        {
            throw new FileNotFoundException($"{version} is not built: run \"{BuildCommand} {version}\" first");
        }
        string releaseJson = await File.ReadAllTextAsync(releaseJsonPath);
        JsonSerializerOptions options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        LauncherRelease release = JsonSerializer.Deserialize<LauncherRelease>(releaseJson, options)!;
        if (release.File.Sha256 != ReleaseBuild.GetSha256(exePath))
        {
            throw new InvalidOperationException($"the exe of {version} is not the one of its release.json: build it again");
        }

        AddGitHubRelease(release, exePath);
        OldLauncherRelease.AddDraft(repoRoot, exePath);

        // Last: from here on the launchers download it.
        using MultipartFormDataContent form = new();
        form.Add(new StringContent(releaseJson), "meta");
        await server.Send(HttpMethod.Post, "/v1/launcher/releases", form, HttpStatusCode.Created);
        Console.WriteLine($"launcher {version} is on the server: every launcher updates the next time it opens");
    }

    /// <summary>
    /// A pre-release on purpose: the site's download and the old launcher read the "Latest" release, which has to hold the mod.
    /// </summary>
    private static void AddGitHubRelease(LauncherRelease release, string exePath)
    {
        string tag = $"launcher-v{release.Version}";
        GitHubRelease? published = GitHubClient.GetRelease(tag);
        if (published != null && published.IsDraft)
        {
            throw new InvalidOperationException($"GitHub has a draft of {tag}, from an upload that stopped: delete it there and run this again");
        }
        if (published != null)
        {
            // Built again after it was published: the launchers would refuse the exe that is on GitHub.
            if (!published.Assets.Any(file => file.Digest.Equals($"sha256:{release.File.Sha256}", StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException($"{tag} is on GitHub with another exe: delete that release there, or build the next version");
            }
            Console.WriteLine($"{tag} is already on GitHub");
            return;
        }

        // The build writes "1.0.0+(commit)" in the exe.
        string commit = FileVersionInfo.GetVersionInfo(exePath).ProductVersion!.Split('+').Last();
        if (!GitHubClient.HasCommit(commit))
        {
            throw new InvalidOperationException($"the launcher was built from a commit that is not on GitHub: push it, or build {release.Version} again");
        }
        Console.WriteLine($"uploading {tag} to GitHub: {release.File.Size / (1024.0 * 1024):F1} MB");
        GitHubClient.AddRelease(tag, $"Nightclash Launcher {release.Version}", release.Notes, commit, "--prerelease", [exePath]);
        Console.WriteLine($"{tag} is on GitHub");
    }
}
