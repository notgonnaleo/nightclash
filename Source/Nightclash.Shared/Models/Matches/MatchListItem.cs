namespace Nightclash.Shared.Models;

/// <summary>
/// A finished match, as the admin pages show it.
/// </summary>
public sealed class MatchListItem
{
    /// <summary>
    /// The number of the match, for its page.
    /// </summary>
    public required long Id { get; init; }

    /// <summary>
    /// The id the match has in the log of every player who was in it.
    /// </summary>
    public required Guid MatchGuid { get; init; }

    /// <summary>
    /// The mode it was played in.
    /// </summary>
    public required MatchMode Mode { get; init; }

    /// <summary>
    /// What started it: the queue or a custom room.
    /// </summary>
    public required MatchOrigin Origin { get; init; }

    /// <summary>
    /// How many players a team has. In a custom room's match, its biggest team.
    /// </summary>
    public required int TeamSize { get; init; }

    /// <summary>
    /// How many players started it.
    /// </summary>
    public required int PlayerCount { get; init; }

    /// <summary>
    /// The version of the mod of the first player who sent it.
    /// </summary>
    public string? ModVersion { get; init; }

    /// <summary>
    /// When the first game was in the match.
    /// </summary>
    public required DateTime StartedAt { get; init; }

    /// <summary>
    /// When the last game was back from the match.
    /// </summary>
    public required DateTime EndedAt { get; init; }

    /// <summary>
    /// The names of the players and bots who won, the Steam ID for a player with no name. Empty when nobody won, null when no game saw the match decided.
    /// </summary>
    public IReadOnlyList<string>? WinnerNames { get; init; }
}
