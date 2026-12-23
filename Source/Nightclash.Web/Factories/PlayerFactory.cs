using Nightclash.Shared.Models;

namespace Nightclash.Web.Factories;

/// <summary>
/// The players, for the admin pages.
/// </summary>
public sealed class PlayerFactory(ApiClient api)
{
    /// <summary>
    /// One page of the players; the first page is 1. Null when it could not be loaded.
    /// </summary>
    public Task<PlayerListResponse?> GetPlayers(int page)
    {
        return api.Get<PlayerListResponse>($"/v1/players?page={page}");
    }
}
