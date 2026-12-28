namespace Nightclash.Shared.Models;

/// <summary>
/// What an admin lets a player do (PATCH /v1/players/{steamId}).
/// </summary>
public sealed class PlayerAccessRequest
{
    /// <summary>
    /// True when the player may play the beta.
    /// </summary>
    public required bool HasBetaAccess { get; init; }

    /// <summary>
    /// True when the player may open the admin pages of the site.
    /// </summary>
    public required bool IsAdmin { get; init; }
}
