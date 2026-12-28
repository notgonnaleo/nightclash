namespace Nightclash.Shared.Models;

/// <summary>
/// Something that happened in the match, as the sending game saw it (a match_events row). Every game of the match sends the same
/// ones; the first to arrive is kept.
/// </summary>
public sealed class MatchEvent
{
    public required MatchEventType Type { get; init; }
    /// <summary>The Arena round (1 = the first fight, a draw counts too). Null in a Battle Royale and for the match's end.</summary>
    public int? Round { get; init; }
    /// <summary>The player or bot (BotSteamId) it is about (player_left), null otherwise.</summary>
    public long? SteamId { get; init; }
    /// <summary>round_ended, match_ended: the players and bots of the side that won, empty for a draw or when nobody won.</summary>
    public List<long>? WinnerSteamIds { get; init; }
    /// <summary>round_ended: decided by the clock (the overtime's end) rather than by a death.</summary>
    public bool? Timed { get; init; }
    public required DateTimeOffset OccurredAt { get; init; }
}
