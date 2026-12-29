using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Nightclash.Shared.Models;

namespace Nightclash.Tools.Releases;

/// <summary>
/// Publishes a stable of the mod (BuildReleaseCommand): it becomes the "Latest" release on GitHub, then our server lists it. When it
/// stops in the middle, running it again goes on from there.
/// </summary>
public static class UploadStableModCommand
{
    /// <summary>
    /// Publishes that version, or the last stable built on this PC when it is null.
    /// </summary>
    public static async Task Run(string repoRoot, string? version, ServerClient server, string? publishKey)
    {
        const string BuildCommand = "build mod";

        if (string.IsNullOrWhiteSpace(publishKey))
        {
            throw new InvalidOperationException("Release:PublishKey must be set (user secrets), the same as the server's Release__PublishKey");
        }

        string releasesDirectory = Path.Combine(repoRoot, "Releases", "mod");
        version ??= ReleaseBuild.GetLastBuilt(releasesDirectory, ReleaseChannel.Stable, BuildCommand);
        string releaseDirectory = Path.Combine(releasesDirectory, version);
        string releaseJsonPath = Path.Combine(releaseDirectory, "release.json");
        string zipPath = Path.Combine(releaseDirectory, "Nightclash.zip");
        if (!File.Exists(releaseJsonPath) || !File.Exists(zipPath))
        {
            throw new FileNotFoundException($"{version} is not built: run \"{BuildCommand} {version}\" first");
        }
        string releaseJson = await File.ReadAllTextAsync(releaseJsonPath);
        JsonSerializerOptions options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        ModRelease release = JsonSerializer.Deserialize<ModRelease>(releaseJson, options)!;
        if (release.Zip.Sha256 != ReleaseBuild.GetSha256(zipPath))
        {
            throw new InvalidOperationException($"the zip of {version} is not the one of its release.json: build it again");
        }

        await AddGitHubRelease(release, releaseDirectory, server);

        // The build's release.json: the server has no use for what only the old launcher reads.
        using MultipartFormDataContent form = new();
        form.Add(new StringContent(releaseJson), "meta");
        await server.Send(HttpMethod.Post, "/v1/releases", form, HttpStatusCode.Created, publishKey);
        Console.WriteLine($"mod {version} is on the server: every launcher shows it the next time it opens");
    }

    /// <summary>
    /// Makes the files of the GitHub release in the folder `github` of that version, and returns their paths: the zip, the newest stable
    /// launcher and the release.json. The site's download button and the old launcher take the launcher from the "Latest" release.
    /// </summary>
    public static string[] CreateGitHubFiles(ModRelease release, LauncherRelease launcher, string releaseDirectory)
    {
        const string LauncherName = "Nightclash-Launcher.exe";

        string directory = Path.Combine(releaseDirectory, "github");
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
        Directory.CreateDirectory(directory);

        string launcherPath = Path.Combine(directory, LauncherName);
        GitHubClient.DownloadFiles($"launcher-v{launcher.Version}", directory, [LauncherName]);
        if (!ReleaseBuild.GetSha256(launcherPath).Equals(launcher.File.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"the exe of launcher-v{launcher.Version} on GitHub is not the one our server knows");
        }

        string releaseJsonPath = Path.Combine(directory, "release.json");
        JsonNode releaseJson = JsonNode.Parse(File.ReadAllText(Path.Combine(releaseDirectory, "release.json")))!;
        AddOldLauncherFields(releaseJson, release.Version, launcherPath);
        JsonSerializerOptions options = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        File.WriteAllText(releaseJsonPath, releaseJson.ToJsonString(options));

        return [Path.Combine(releaseDirectory, "Nightclash.zip"), launcherPath, releaseJsonPath];
    }

    private static async Task AddGitHubRelease(ModRelease release, string releaseDirectory, ServerClient server)
    {
        string tag = $"v{release.Version}";
        GitHubRelease? published = GitHubClient.GetRelease(tag);
        if (published != null && published.IsDraft)
        {
            throw new InvalidOperationException($"GitHub has a draft of {tag}, from an upload that stopped: delete it there and run this again");
        }
        if (published != null)
        {
            // Built again after it was published: the launchers would refuse the zip that is on GitHub.
            if (!published.Assets.Any(file => file.Digest.Equals($"sha256:{release.Zip.Sha256}", StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException($"{tag} is on GitHub with another zip: build the next version");
            }
            Console.WriteLine($"{tag} is already on GitHub");
            return;
        }

        string commit = GetCommit(releaseDirectory);
        if (!GitHubClient.HasCommit(commit))
        {
            throw new InvalidOperationException($"the mod was built from a commit that is not on GitHub: push it, or build {release.Version} again");
        }
        LauncherRelease launcher = await GetNewestLauncher(server);
        string[] files = CreateGitHubFiles(release, launcher, releaseDirectory);
        Console.WriteLine($"uploading {tag} to GitHub, with the launcher {launcher.Version}");
        GitHubClient.AddRelease(tag, $"Nightclash {tag}", release.Notes, commit, "--latest", files);
        Console.WriteLine($"{tag} is the Latest release on GitHub");
    }

    /// <summary>
    /// The newest stable launcher our server has.
    /// </summary>
    private static async Task<LauncherRelease> GetNewestLauncher(ServerClient server)
    {
        string json = await server.Send(HttpMethod.Get, "/v1/launcher/releases/newest", null, HttpStatusCode.OK);
        JsonSerializerOptions options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        List<LauncherRelease> releases = JsonSerializer.Deserialize<List<LauncherRelease>>(json, options)!;
        LauncherRelease? launcher = releases.FirstOrDefault(release => release.Channel == ReleaseChannel.Stable);
        return launcher ?? throw new InvalidOperationException("the server has no stable launcher: run \"upload launcher --stable\" first");
    }

    /// <summary>
    /// The commit the mod was built from: the build writes "0.5.0+(commit)" in the dll inside the zip.
    /// </summary>
    private static string GetCommit(string releaseDirectory)
    {
        const string DllName = "Nightclash/Nightclash.Mod.dll";

        string dllPath = Path.Combine(releaseDirectory, "Nightclash.Mod.dll");
        using (ZipArchive zip = ZipFile.OpenRead(Path.Combine(releaseDirectory, "Nightclash.zip")))
        {
            ZipArchiveEntry? entry = zip.GetEntry(DllName);
            if (entry == null)
            {
                throw new InvalidDataException($"the zip has no {DllName}");
            }
            entry.ExtractToFile(dllPath, overwrite: true);
        }
        string productVersion = FileVersionInfo.GetVersionInfo(dllPath).ProductVersion!;
        File.Delete(dllPath);
        return productVersion.Split('+').Last();
    }

    /// <summary>
    /// What the old launcher reads and the new one does not: without it, the old one cannot change itself to the new one.
    /// Migration strategy related, remove this when all players are off the old launcher.
    /// </summary>
    private static void AddOldLauncherFields(JsonNode releaseJson, string version, string launcherPath)
    {
        // The game the mod is made for, and its nightreign.exe.
        const string GameVersion = "1.03.3";
        const string GameSha256 = "9545E8732919BB6A63904CB73223641B3C4F9A67869BE5722612ACCA413E8B3A";

        releaseJson["schema"] = 1;
        releaseJson["tag"] = $"v{version}";
        releaseJson["launcher"] = new JsonObject
        {
            ["name"] = Path.GetFileName(launcherPath),
            ["sha256"] = ReleaseBuild.GetSha256(launcherPath),
            ["size"] = new FileInfo(launcherPath).Length,
        };
        releaseJson["game"] = new JsonObject
        {
            ["version"] = GameVersion,
            ["exe_sha256"] = GameSha256,
        };
    }
}
