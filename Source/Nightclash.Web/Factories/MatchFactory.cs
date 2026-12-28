using Nightclash.Shared.Models;

namespace Nightclash.Web.Factories;

/// <summary>
/// The finished matches, for the admin pages.
/// </summary>
public sealed class MatchFactory(ApiClient api)
{
    /// <summary>
    /// One page of the matches; the first page is 1. The search is a part of the name of a player in the match, or a whole Steam ID. A mode
    /// left out asks for all. Null when it could not be loaded.
    /// </summary>
    public Task<MatchListResponse?> GetMatches(MatchMode? mode, string? search, int page)
    {
        string modeFilter = mode != null ? $"&mode={mode}" : "";
        return api.Get<MatchListResponse>($"/v1/matches?search={Uri.EscapeDataString(search ?? "")}{modeFilter}&page={page}");
    }

    /// <summary>
    /// One match with its players and what happened in it. Null when it could not be loaded, also when there is no such match.
    /// </summary>
    public Task<MatchDetails?> GetMatch(long matchId)
    {
        return api.Get<MatchDetails>($"/v1/matches/{matchId}");
    }
}
