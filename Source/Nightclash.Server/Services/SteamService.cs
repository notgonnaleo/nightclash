using System.Globalization;
using System.Text.Json.Serialization;

namespace Nightclash.Server.Services;

/// <summary>
/// Asks Steam's Web API about players.
/// </summary>
public static class SteamService
{
    /// <summary>
    /// The most players Steam answers about in one call.
    /// </summary>
    public const int MaxPlayersPerCall = 100;

    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>
    /// The players' Steam names by SteamID64, without the ones Steam does not know. Throws HttpRequestException or
    /// OperationCanceledException when Steam cannot be asked.
    /// </summary>
    public static async Task<Dictionary<long, string>> GetNames(IReadOnlyList<long> steamIds, string apiKey, CancellationToken ct)
    {
        const string ProfilesUrl = "https://api.steampowered.com/ISteamUser/GetPlayerSummaries/v2/";

        string url = $"{ProfilesUrl}?key={Uri.EscapeDataString(apiKey)}&steamids={string.Join(',', steamIds)}";
        SteamAnswer? answer = await Client.GetFromJsonAsync<SteamAnswer>(url, ct);

        Dictionary<long, string> names = [];
        if (answer == null || answer.Response == null)
        {
            return names;
        }
        foreach (SteamProfile profile in answer.Response.Players)
        {
            if (!string.IsNullOrWhiteSpace(profile.PersonaName))
            {
                names[long.Parse(profile.SteamId, CultureInfo.InvariantCulture)] = profile.PersonaName;
            }
        }
        return names;
    }

    private sealed class SteamAnswer
    {
        [JsonPropertyName("response")]
        public SteamProfiles? Response { get; init; }
    }

    private sealed class SteamProfiles
    {
        [JsonPropertyName("players")]
        public List<SteamProfile> Players { get; init; } = [];
    }

    private sealed class SteamProfile
    {
        [JsonPropertyName("steamid")]
        public required string SteamId { get; init; }

        [JsonPropertyName("personaname")]
        public string? PersonaName { get; init; }
    }
}
