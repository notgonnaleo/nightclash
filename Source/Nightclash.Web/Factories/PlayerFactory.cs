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

    /// <summary>
    /// Who is online now and what they are doing. Null when it could not be loaded.
    /// </summary>
    public Task<List<OnlinePlayer>?> GetOnlinePlayers()
    {
        return api.Get<List<OnlinePlayer>>("/v1/players/online");
    }

    /// <summary>
    /// One player. Null when they do not exist or could not be loaded.
    /// </summary>
    public Task<PlayerListItem?> GetPlayer(long steamId)
    {
        return api.Get<PlayerListItem>($"/v1/players/{steamId}");
    }

    /// <summary>
    /// Changes what the player may do. False when it was not saved.
    /// </summary>
    public Task<bool> UpdateAccess(long steamId, bool hasBetaAccess, bool isAdmin)
    {
        return api.Patch($"/v1/players/{steamId}", new PlayerAccessRequest { HasBetaAccess = hasBetaAccess, IsAdmin = isAdmin });
    }
}
