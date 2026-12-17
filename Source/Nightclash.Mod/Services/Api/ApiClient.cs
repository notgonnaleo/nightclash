using System.Net.Http.Json;
using System.Text.Json.Serialization.Metadata;

namespace Nightclash.Mod.Services.Api;

/// <summary>
/// Our API (CLOUD.md). It is an extra (CLOUD.md §3 rule 0): Post never waits and never throws, so the game plays the same when the
/// server is slow, down or gone. After a failure nothing is sent for a while (1 minute, doubling, at most 30 minutes).
/// A build without an API address (every normal F5) sends nothing.
/// </summary>
public static class ApiClient
{
    static readonly HttpClient? http = Create();
    static readonly object gate = new();
    static int failures; // failed requests in a row
    static long retryAtMs;
    static int sent, failed;

    public static bool IsOn => http is not null;

    /// <summary>
    /// Posts `body` as JSON in the background; `onAnswer` gets the server's answer when it took the request. False when nothing
    /// was sent: the API is off, or waiting after a failure.
    /// </summary>
    public static bool Post<TBody, TResponse>(
        string route, TBody body, JsonTypeInfo<TBody> bodyJson, JsonTypeInfo<TResponse> answerJson, Action<TResponse>? onAnswer = null)
    {
        if (http is null || Environment.TickCount64 < Volatile.Read(ref retryAtMs))
            return false;
        _ = Task.Run(async () =>
        {
            try
            {
                using HttpResponseMessage response = await http.PostAsJsonAsync(route, body, bodyJson);
                if (!response.IsSuccessStatusCode)
                {
                    Failed(route, $"HTTP {(int)response.StatusCode}");
                    return;
                }
                Answered();
                if (onAnswer is not null && await response.Content.ReadFromJsonAsync(answerJson) is { } answer)
                    onAnswer(answer);
            }
            catch (Exception e)
            {
                Failed(route, e.Message);
            }
        });
        return true;
    }

    /// <summary>
    /// Console `api`: on or off, the counters, and when the next try is.
    /// </summary>
    public static string Describe()
    {
        if (http is null)
            return $"api: off (version {ApiBuild.ModVersion}, built without an API address)";
        long waitS = (Volatile.Read(ref retryAtMs) - Environment.TickCount64) / 1000;
        return $"api: on (version {ApiBuild.ModVersion}), {sent} answered, {failed} failed" +
               (waitS > 0 ? $", next try in {waitS} s ({failures} failures in a row)" : "");
    }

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

    static void Answered()
    {
        lock (gate)
        {
            if (failures > 0)
                Log.Info($"[API] the server answers again (after {failures} failures)");
            failures = 0;
            sent++;
        }
    }

    static void Failed(string route, string why)
    {
        lock (gate)
        {
            failures++;
            failed++;
            long waitMs = Math.Min(60_000L << Math.Min(failures - 1, 5), 30 * 60_000L);
            Volatile.Write(ref retryAtMs, Environment.TickCount64 + waitMs);
            Log.Info($"[API] {route} failed ({why}); next try in {waitMs / 1000} s");
        }
    }
}
