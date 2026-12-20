using System.Net.Http.Json;
using System.Text.Json.Serialization.Metadata;

namespace Nightclash.Mod.Services;

/// <summary>
/// Our API (CLOUD.md). It is an extra (CLOUD.md §3 rule 0): Post never waits and never throws, so the game plays the same when the
/// server is slow, down or gone. A build without an API address (every normal F5) sends nothing.
/// </summary>
public static class ApiClient
{
    static readonly HttpClient? http = Create();

    /// <summary>
    /// Sends `body` as JSON and returns the server's answer. Null when the API is off or the request failed (the failure is logged).
    /// </summary>
    public static async Task<TResponse?> Post<TRequest, TResponse>(string route, TRequest body)
    {
        if (http is null)
        {
            return default;
        }
        try
        {
            using HttpResponseMessage response = await http.PostAsJsonAsync(route, body, Json<TRequest>());
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync(Json<TResponse>());
        }
        catch (Exception e)
        {
            Log.Info($"[API] {route} failed: {e.Message}");
            return default;
        }
    }

    /// <summary>
    /// Sends `body` as JSON to a route that answers with no body. False when the API is off or the request failed (the failure is logged).
    /// </summary>
    public static async Task<bool> Post<TRequest>(string route, TRequest body)
    {
        if (http is null)
        {
            return false;
        }
        try
        {
            using HttpResponseMessage response = await http.PostAsJsonAsync(route, body, Json<TRequest>());
            response.EnsureSuccessStatusCode();
            return true;
        }
        catch (Exception e)
        {
            Log.Info($"[API] {route} failed: {e.Message}");
            return false;
        }
    }

    // The JSON of a type listed in ApiJson (NativeAOT has no reflection).
    static JsonTypeInfo<T> Json<T>() => (JsonTypeInfo<T>)ApiJson.Default.GetTypeInfo(typeof(T))!;

    static HttpClient? Create()
    {
        if (!Uri.TryCreate(ApiBuild.ApiUrl.TrimEnd('/') + "/", UriKind.Absolute, out Uri? address) || address.Scheme is not ("https" or "http"))
        {
            Log.Info($"[API] off: {(ApiBuild.ApiUrl == "" ? "built without an API address (NRPVP_API_URL)" : "the API address is not an http(s) address")}");
            return null;
        }
        Log.Info($"[API] on (version {ApiBuild.ModVersion})");
        return new HttpClient { BaseAddress = address, Timeout = TimeSpan.FromSeconds(5) };
    }
}
