using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Nightclash.Shared.Models;

namespace Nightclash.Tools.Releases;

/// <summary>
/// Uploads a beta that BuildReleaseCommand built to our server, with the admin's user and password (POST /v1/releases/beta).
/// </summary>
public static class UploadBetaCommand
{
    public static async Task Run(string repoRoot, string version, string? apiUrl, string? user, string? password)
    {
        Uri serverAddress = GetApiUrl(apiUrl);
        if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException("Admin:User and Admin:Password must be set (user secrets)");
        }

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

        using HttpRequestMessage request = new(HttpMethod.Post, new Uri(serverAddress, "/v1/releases/beta")) { Content = form };
        string credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        request.Headers.ExpectContinue = true; // the zip is only sent after the server takes the password

        // No redirects: the password only goes to the address in the setting.
        using HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromMinutes(10) };
        using HttpResponseMessage response = await http.SendAsync(request);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new InvalidOperationException("wrong user or password: they must be the server's Admin__User and Admin__Password");
        }
        if (response.StatusCode != HttpStatusCode.Created)
        {
            throw new InvalidOperationException($"the server answered {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        }
        Console.WriteLine($"beta {version} is on the server");
    }

    /// <summary>
    /// The server's address, checked: the password never travels without https, except to a server on this PC.
    /// </summary>
    private static Uri GetApiUrl(string? apiUrl)
    {
        if (string.IsNullOrWhiteSpace(apiUrl))
        {
            throw new InvalidOperationException("Server:NightclashApiUrl is not set (user secrets)");
        }
        if (!Uri.TryCreate(apiUrl, UriKind.Absolute, out Uri? address) || (address.Scheme != Uri.UriSchemeHttps && !address.IsLoopback))
        {
            throw new InvalidOperationException("Server:NightclashApiUrl must be an https address");
        }
        return address;
    }
}
