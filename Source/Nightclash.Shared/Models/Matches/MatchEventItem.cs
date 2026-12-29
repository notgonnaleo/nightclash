namespace Nightclash.Shared.Models;

/// <summary>
/// Something that happened in a match, as the admin pages show it.
/// </summary>
public sealed class MatchEventItem
{
    /// <summary>
    /// What happened.
    /// </summary>
    public required MatchEventType Type { get; init; }

    /// <summary>
    /// The Arena round. Null in a Battle Royale and for the match's end.
    /// </summary>
    public int? Round { get; init; }

    /// <summary>
    /// The player or bot (BotSteamId) who left, null otherwise.
    /// </summary>
    public long? SteamId { get; init; }

    /// <summary>
    /// The players and bots (BotSteamId) who won the round or the match. Empty when nobody won.
    /// </summary>
    public required IReadOnlyList<long> WinnerSteamIds { get; init; }

    /// <summary>
    /// The round was decided by the clock.
    /// </summary>
    public required bool Timed { get; init; }

    /// <summary>
    /// When it happened.
    /// </summary>
    public required DateTime OccurredAt { get; init; }
}
