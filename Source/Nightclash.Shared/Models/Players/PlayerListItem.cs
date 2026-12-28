namespace Nightclash.Shared.Models;

/// <summary>
/// A player as the admin pages show them, in the list and on their own page.
/// </summary>
public sealed class PlayerListItem
{
    /// <summary>
    /// The player's SteamID64.
    /// </summary>
    public required long SteamId { get; init; }

    /// <summary>
    /// The player's Steam name. Null until the mod or Steam told us.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// The version of the mod they last had.
    /// </summary>
    public string? ModVersion { get; init; }

    /// <summary>
    /// True when the player may play the beta.
    /// </summary>
    public required bool HasBetaAccess { get; init; }

    /// <summary>
    /// True when the player may open the admin pages of the site.
    /// </summary>
    public bool IsAdmin { get; init; }

    /// <summary>
    /// When we first saw the player.
    /// </summary>
    public required DateTime CreatedAt { get; init; }

    /// <summary>
    /// The last time their game was open with the mod. Null when it never was.
    /// </summary>
    public DateTime? LastOnlineAt { get; init; }
}
