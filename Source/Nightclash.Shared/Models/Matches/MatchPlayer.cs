namespace Nightclash.Shared.Models;

/// <summary>
/// The sending game's own player in a finished match (a player_matches row).
/// </summary>
public sealed class MatchPlayer
{
    public required long SteamId { get; init; }
    /// <summary>The Steam profile name.</summary>
    public string? GameName { get; init; }
    /// <summary>The save slot of the character played (0 to 9), with its name.</summary>
    public int? SaveSlot { get; init; }
    public string? CharacterName { get; init; }
    /// <summary>The team in the match (0 = the first), null without teams (a solo queue match).</summary>
    public int? Team { get; init; }
    /// <summary>The host of the party they searched with: the same for everybody in it, the player themself when alone. Null in a custom room's match.</summary>
    public long? PartyLeaderSteamId { get; init; }
    /// <summary>How many players searched together, 1 = alone. Null in a custom room's match.</summary>
    public int? PartySize { get; init; }
    public required int Kills { get; init; }
    public required int Deaths { get; init; }
    /// <summary>Arena and Free-for-All: rounds this player's side won. Null in a Battle Royale.</summary>
    public int? RoundsWon { get; init; }
}
