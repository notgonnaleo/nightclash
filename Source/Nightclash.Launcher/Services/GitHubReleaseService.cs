using System.Text.Json;
using Nightclash.Shared.Models;

namespace Nightclash.Launcher.Services;

/// <summary>
/// The stable releases on GitHub, through the plain download links: GitHub's API allows only 60 requests an hour per IP.
/// The NIGHTCLASH_RELEASE_DIR environment variable takes the release from a folder instead, to test one before it is published.
/// </summary>
public static class GitHubReleaseService
{
    private const string ReleasesUrl = "https://github.com/notgonnaleo/nightclash/releases/";

    // The timeout is for the answer to start, not for a whole download.
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(15) };

    /// <summary>
    /// The folder that stands in for GitHub during a test, or null.
    /// </summary>
    public static string? LocalDirectory => Environment.GetEnvironmentVariable("NIGHTCLASH_RELEASE_DIR");

    /// <summary>
    /// The release.json of the newest stable release, or null when it cannot be reached or read.
    /// </summary>
    public static async Task<ModRelease?> GetLatestRelease()
    {
        try
        {
            await using Stream json = await OpenFile(ReleasesUrl + "latest/download/release.json");
            JsonSerializerOptions options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
            return await JsonSerializer.DeserializeAsync<ModRelease>(json, options);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException
            or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Opens the download of a stable zip, always from our own releases: never from a link our API sends. Throws when it cannot.
    /// </summary>
    public static Task<Stream> OpenReleaseFile(ModRelease release)
    {
        return OpenFile($"{ReleasesUrl}download/v{Uri.EscapeDataString(release.Version)}/Nightclash.zip");
    }

    /// <summary>
    /// Opens the download of a stable launcher, always from our own releases. Throws when it cannot.
    /// </summary>
    public static Task<Stream> OpenReleaseFile(LauncherRelease release)
    {
        return OpenFile($"{ReleasesUrl}download/launcher-v{Uri.EscapeDataString(release.Version)}/Nightclash-Launcher.exe");
    }

    private static async Task<Stream> OpenFile(string url)
    {
        string? localDirectory = LocalDirectory;
        if (!string.IsNullOrEmpty(localDirectory))
        {
            return File.OpenRead(Path.Combine(localDirectory, Path.GetFileName(url)));
        }

        HttpResponseMessage response = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStreamAsync();
    }
}
