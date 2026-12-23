using System.Net;
using System.Text.Json;
using Nightclash.Shared.Models;

namespace Nightclash.Tools.Releases;

/// <summary>
/// Uploads a beta of the mod (BuildReleaseCommand) or of the launcher (BuildLauncherCommand) to our server, with the admin's user and
/// password.
/// </summary>
public static class UploadBetaCommand
{
    /// <summary>
    /// Uploads that version, or the last beta built on this PC when it is null.
    /// </summary>
    public static async Task Run(string repoRoot, ProductType productType, string? version, ServerClient server)
    {
        bool isLauncher = productType == ProductType.Launcher;
        string releasesDirectory = isLauncher ? Path.Combine(repoRoot, "Releases", "launcher") : Path.Combine(repoRoot, "Releases");
        string fileName = isLauncher ? "Nightclash-Launcher.exe" : "Nightclash.zip";
        string route = isLauncher ? "/v1/launcher/releases/beta" : "/v1/releases/beta";
        string buildCommand = isLauncher ? "build-launcher" : "build-release";

        version ??= GetLastBuiltBeta(releasesDirectory, buildCommand);
        string releaseJsonPath = Path.Combine(releasesDirectory, version, "release.json");
        string filePath = Path.Combine(releasesDirectory, version, fileName);
        if (!File.Exists(releaseJsonPath) || !File.Exists(filePath))
        {
            throw new FileNotFoundException($"{version} is not built: run \"{buildCommand} {version}\" first");
        }
        string releaseJson = await File.ReadAllTextAsync(releaseJsonPath);
        JsonSerializerOptions options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        Release release = JsonSerializer.Deserialize<Release>(releaseJson, options)!;
        if (release.Channel != ReleaseChannel.Beta)
        {
            throw new InvalidOperationException($"{version} is not a beta: a stable goes to GitHub");
        }

        Console.WriteLine($"uploading {fileName} {version}: {new FileInfo(filePath).Length / (1024.0 * 1024):F1} MB");
        using MultipartFormDataContent form = new();
        form.Add(new StringContent(releaseJson), "meta");
        form.Add(new StreamContent(File.OpenRead(filePath)), "file", fileName);

        await server.Send(HttpMethod.Post, route, form, HttpStatusCode.Created);
        Console.WriteLine($"beta {version} is on the server");
    }

    private static string GetLastBuiltBeta(string releasesDirectory, string buildCommand)
    {
        DirectoryInfo releases = new(releasesDirectory);
        FileInfo? newest = releases.Exists
            ? releases.GetDirectories("*-beta.*")
                .Select(directory => new FileInfo(Path.Combine(directory.FullName, "release.json")))
                .Where(file => file.Exists)
                .MaxBy(file => file.LastWriteTimeUtc)
            : null;
        if (newest == null)
        {
            throw new FileNotFoundException($"no beta is built: run \"{buildCommand} --beta\" first");
        }
        return newest.Directory!.Name;
    }
}
