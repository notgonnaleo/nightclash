namespace Nightclash.Shared.Models;

/// <summary>
/// One match with its players and what happened in it (GET /v1/matches/{id}).
/// </summary>
public sealed class MatchDetails
{
    /// <summary>
    /// The match itself.
    /// </summary>
    public required MatchListItem Match { get; init; }

    /// <summary>
    /// The players whose game sent its result. A player who closed the game in the match is not here.
    /// </summary>
    public required IReadOnlyList<MatchPlayerItem> Players { get; init; }

    /// <summary>
    /// What happened to those players, in order.
    /// </summary>
    public required IReadOnlyList<MatchCombatItem> CombatEvents { get; init; }

    /// <summary>
    /// The rounds, the end of the match and the players who left, in order.
    /// </summary>
    public required IReadOnlyList<MatchEventItem> MatchEvents { get; init; }

    /// <summary>
    /// The name of every player the lists above name by Steam ID, when we know the player.
    /// </summary>
    public required IReadOnlyList<MatchPerson> People { get; init; }
}
