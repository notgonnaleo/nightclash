namespace Nightclash.Shared.Models;

/// <summary>
/// The signed-in player.
/// </summary>
public sealed class PlayerAccount
{
    /// <summary>
    /// The player's SteamID64, proven by Steam.
    /// </summary>
    public required long SteamId { get; init; }

    /// <summary>
    /// The player's Steam name. Null until they have played with the mod once.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// True when the player may play the beta.
    /// </summary>
    public required bool HasBetaAccess { get; init; }

    /// <summary>
    /// True when the player may open the admin pages of the site.
    /// </summary>
    public bool IsAdmin { get; init; }
}
