using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using Nightclash.Launcher.Repositories;
using Nightclash.Shared.Models;

namespace Nightclash.Launcher.Services;

/// <summary>
/// Our API (Nightclash.Server). The launcher works without it: a call that fails gives null.
/// </summary>
public static class NightclashApiService
{
    private static readonly HttpClient? Client = GetClient(TimeSpan.FromSeconds(15));
    private static readonly HttpClient? UploadClient = GetClient(TimeSpan.FromMinutes(2));
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>
    /// False in a build without the API's address.
    /// </summary>
    public static bool IsOn => Client != null;

    /// <summary>
    /// The newest stable, and the newest beta when the signed-in player has access.
    /// </summary>
    public static Task<List<ModRelease>?> GetReleases()
    {
        return Send<List<ModRelease>>(HttpMethod.Get, "/v1/releases");
    }

    /// <summary>
    /// The newest stable of the launcher, and its newest beta when the signed-in player has access.
    /// </summary>
    public static Task<List<LauncherRelease>?> GetLauncherReleases()
    {
        return Send<List<LauncherRelease>>(HttpMethod.Get, "/v1/launcher/releases");
    }

    /// <summary>
    /// Opens the download of a beta of the mod. Throws when it cannot.
    /// </summary>
    public static Task<Stream> OpenReleaseFile(ModRelease release)
    {
        return OpenFile($"/v1/releases/{Uri.EscapeDataString(release.Version)}/file");
    }

    /// <summary>
    /// Opens the download of a beta of the launcher. Throws when it cannot.
    /// </summary>
    public static Task<Stream> OpenReleaseFile(LauncherRelease release)
    {
        return OpenFile($"/v1/launcher/releases/{Uri.EscapeDataString(release.Version)}/file");
    }

    /// <summary>
    /// Opens a download, always from our own server: never from a link in its answer.
    /// </summary>
    private static async Task<Stream> OpenFile(string route)
    {
        if (Client == null)
        {
            throw new HttpRequestException("This launcher was built without our server's address.");
        }
        using HttpRequestMessage request = GetRequest(HttpMethod.Get, route);
        HttpResponseMessage response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStreamAsync();
    }

    /// <summary>
    /// Trades Steam's answer for our token.
    /// </summary>
    public static Task<SignInResponse?> SignIn(SteamSignInRequest answer)
    {
        return Send<SignInResponse>(HttpMethod.Post, "/v1/auth/steam", answer);
    }

    /// <summary>
    /// The signed-in player. A token the server does not know any more is removed.
    /// </summary>
    public static Task<PlayerAccount?> GetPlayer()
    {
        return Send<PlayerAccount>(HttpMethod.Get, "/v1/auth/me");
    }

    /// <summary>
    /// Tells the server which version of the mod the signed-in player has installed.
    /// </summary>
    public static Task UpdateModVersion(string modVersion)
    {
        return Send<object>(HttpMethod.Patch, "/v1/auth/me", new ModVersionRequest { ModVersion = modVersion });
    }

    /// <summary>
    /// Ends the session on the server.
    /// </summary>
    public static Task SignOut()
    {
        return Send<object>(HttpMethod.Delete, "/v1/auth/me");
    }

    /// <summary>
    /// Sends the zip of one log and when that log was written. False when it did not arrive and has to be sent again. A log the server
    /// does not accept counts as sent: it would never accept it.
    /// </summary>
    public static async Task<bool> SendLog(long steamId, DateTime writtenAt, byte[] zip)
    {
        if (UploadClient == null)
        {
            return false;
        }
        LogUploadMeta meta = new() { SteamId = steamId, CreatedAt = writtenAt };
        try
        {
            using HttpRequestMessage request = GetRequest(HttpMethod.Post, "/v1/logs");
            request.Content = new MultipartFormDataContent
            {
                { new StringContent(JsonSerializer.Serialize(meta, JsonOptions)), "meta" },
                { new ByteArrayContent(zip), "file", "log.zip" },
            };
            using HttpResponseMessage response = await UploadClient.SendAsync(request);
            return response.IsSuccessStatusCode
                || response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge;
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException)
        {
            return false;
        }
    }

    private static async Task<T?> Send<T>(HttpMethod method, string route, object? body = null) where T : class
    {
        // The launcher does not wait long for what it can do without. A sign-in can: the server asks Steam, up to 10 seconds.
        TimeSpan longestWait = TimeSpan.FromSeconds(method == HttpMethod.Post ? 15 : 5);

        if (Client == null)
        {
            return null;
        }
        try
        {
            using HttpRequestMessage request = GetRequest(method, route);
            if (body != null)
            {
                request.Content = JsonContent.Create(body, body.GetType(), options: JsonOptions);
            }
            using CancellationTokenSource timeout = new(longestWait);
            using HttpResponseMessage response = await Client.SendAsync(request, timeout.Token);
            if (response.StatusCode == HttpStatusCode.Unauthorized && request.Headers.Authorization != null)
            {
                SessionRepository.UpdateToken(null);
            }
            response.EnsureSuccessStatusCode();
            if (response.StatusCode == HttpStatusCode.NoContent)
            {
                return null;
            }
            return await response.Content.ReadFromJsonAsync<T>(JsonOptions);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException or JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// A request that says who the player is, when they are signed in.
    /// </summary>
    private static HttpRequestMessage GetRequest(HttpMethod method, string route)
    {
        HttpRequestMessage request = new(method, route);
        string? token = SessionRepository.GetToken();
        if (token != null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        return request;
    }

    private static HttpClient? GetClient(TimeSpan timeout)
    {
        string? url = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(metadata => metadata.Key == "NightclashApiUrl")?.Value;
        if (string.IsNullOrEmpty(url))
        {
            return null;
        }
        return new HttpClient { BaseAddress = new Uri(url), Timeout = timeout };
    }
}
