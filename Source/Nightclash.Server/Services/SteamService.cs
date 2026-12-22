using System.Text.Json.Serialization;

namespace Nightclash.Server.Services;

public class SteamService
{
    public async Task<GetSteamProfileResponse?> GetProfileById(long steamId)
    {
        string key = "";
        var client = new HttpClient();
        var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.steampowered.com/ISteamUser/GetPlayerSummaries/v2/?key={key}&steamids={steamId}");
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<GetSteamProfileResponse>();
    }
}

public class Player
{
    [JsonPropertyName("steamid")]
    public string? SteamId;

    [JsonPropertyName("communityvisibilitystate")]
    public int? CommunityVisibilityState;

    [JsonPropertyName("profilestate")]
    public int? ProfileState;

    [JsonPropertyName("personaname")]
    public string? PersonaName;

    [JsonPropertyName("profileurl")]
    public string? ProfileUrl;

    [JsonPropertyName("avatar")]
    public string? Avatar;

    [JsonPropertyName("avatarmedium")]
    public string? AvatarMedium;

    [JsonPropertyName("avatarfull")]
    public string? AvatarFull;

    [JsonPropertyName("avatarhash")]
    public string? AvatarHash;

    [JsonPropertyName("personastate")]
    public int? PersonaState;

    [JsonPropertyName("primaryclanid")]
    public string? PrimaryClanId;

    [JsonPropertyName("timecreated")]
    public int? TimeCreated;

    [JsonPropertyName("personastateflags")]
    public int? PersonaStateFlags;
}

public class Response
{
    [JsonPropertyName("players")]
    public List<Player>? Players;
}

public class GetSteamProfileResponse
{
    [JsonPropertyName("response")]
    public Response? Response;
}

