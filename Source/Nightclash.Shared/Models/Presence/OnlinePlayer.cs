namespace Nightclash.Shared.Models;

/// <summary>
/// A player whose game is open with the mod now, as the admin pages show them (GET /v1/players/online).
/// </summary>
public sealed class OnlinePlayer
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
    /// The character they play with. Null with no character loaded, and for a mod up to v0.4.8.
    /// </summary>
    public string? CharacterName { get; init; }

    /// <summary>
    /// What they are doing.
    /// </summary>
    public required PresenceState State { get; init; }

    /// <summary>
    /// The mode they search, wait or play in. Null in the menu, and for a mod up to v0.4.8.
    /// </summary>
    public MatchMode? Mode { get; init; }

    /// <summary>
    /// How many players a team has. Null in the menu, in a match of a custom room, and for a mod up to v0.4.8.
    /// </summary>
    public int? TeamSize { get; init; }

    /// <summary>
    /// The version of the mod they have.
    /// </summary>
    public string? ModVersion { get; init; }

    /// <summary>
    /// When their game last told us it is open.
    /// </summary>
    public required DateTime LastSeenAt { get; init; }
}
