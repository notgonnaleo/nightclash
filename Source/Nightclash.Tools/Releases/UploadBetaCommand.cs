using System.Net;
using System.Text.Json;
using Nightclash.Shared.Models;

namespace Nightclash.Tools.Releases;

/// <summary>
/// Uploads a beta that BuildReleaseCommand built to our server, with the admin's user and password (POST /v1/releases/beta).
/// </summary>
public static class UploadBetaCommand
{
    /// <summary>
    /// Uploads that version, or the last beta built on this PC when it is null.
    /// </summary>
    public static async Task Run(string repoRoot, string? version, ServerClient server)
    {
        version ??= GetLastBuiltBeta(repoRoot);
        string releaseDirectory = Path.Combine(repoRoot, "Releases", version);
        string releaseJsonPath = Path.Combine(releaseDirectory, "release.json");
        string zipPath = Path.Combine(releaseDirectory, "Nightclash.zip");
        if (!File.Exists(releaseJsonPath) || !File.Exists(zipPath))
        {
            throw new FileNotFoundException($"{version} is not built: run \"build-release {version}\" first");
        }
        string releaseJson = await File.ReadAllTextAsync(releaseJsonPath);
        JsonSerializerOptions options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        ModRelease release = JsonSerializer.Deserialize<ModRelease>(releaseJson, options)!;
        if (release.Channel != ReleaseChannel.Beta)
        {
            throw new InvalidOperationException($"{version} is not a beta: a stable goes to GitHub");
        }

        Console.WriteLine($"uploading {version}: {release.Zip.Size / (1024.0 * 1024):F1} MB");
        using MultipartFormDataContent form = new();
        form.Add(new StringContent(releaseJson), "meta");
        form.Add(new StreamContent(File.OpenRead(zipPath)), "file", Path.GetFileName(zipPath));

        await server.Send(HttpMethod.Post, "/v1/releases/beta", form, HttpStatusCode.Created);
        Console.WriteLine($"beta {version} is on the server");
    }

    private static string GetLastBuiltBeta(string repoRoot)
    {
        DirectoryInfo releases = new(Path.Combine(repoRoot, "Releases"));
        FileInfo? newest = releases.Exists
            ? releases.GetDirectories("*-beta.*")
                .Select(directory => new FileInfo(Path.Combine(directory.FullName, "release.json")))
                .Where(file => file.Exists)
                .MaxBy(file => file.LastWriteTimeUtc)
            : null;
        if (newest == null)
        {
            throw new FileNotFoundException("no beta is built: run \"build-release --beta\" first");
        }
        return newest.Directory!.Name;
    }
}
