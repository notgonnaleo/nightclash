namespace Nightclash.Shared.Models;

/// <summary>
/// A player's result in a match, as the admin pages show it.
/// </summary>
public sealed class MatchPlayerItem
{
    /// <summary>
    /// The player's SteamID64.
    /// </summary>
    public required long SteamId { get; init; }

    /// <summary>
    /// The character they played with.
    /// </summary>
    public string? CharacterName { get; init; }

    /// <summary>
    /// Their team, 0 is the first. Null without teams.
    /// </summary>
    public int? Team { get; init; }

    /// <summary>
    /// The host of the party they searched with. Null in a custom room's match.
    /// </summary>
    public long? PartyLeaderSteamId { get; init; }

    /// <summary>
    /// How many players searched together, 1 = alone. Null in a custom room's match.
    /// </summary>
    public int? PartySize { get; init; }

    /// <summary>
    /// How many players they killed.
    /// </summary>
    public required int Kills { get; init; }

    /// <summary>
    /// How many times they died.
    /// </summary>
    public required int Deaths { get; init; }

    /// <summary>
    /// How many rounds their side won. Null in a Battle Royale.
    /// </summary>
    public int? RoundsWon { get; init; }
}
