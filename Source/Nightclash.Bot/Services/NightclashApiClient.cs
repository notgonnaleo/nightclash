using System.Net.Http.Json;
using System.Text.Json;
using Nightclash.Bot.Models;

namespace Nightclash.Bot.Services;

/// <summary>Reads public numbers from Nightclash.Server. The bot never touches the database itself.</summary>
public sealed class NightclashApiClient(HttpClient http)
{
    // The API speaks snake_case JSON (in_match, ...).
    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public Task<StatsResponse?> GetStatsAsync(CancellationToken ct) =>
        http.GetFromJsonAsync<StatsResponse>("v1/stats", Json, ct);
}
