namespace Nightclash.Mod.Models;

/// <summary>
/// How a finished match ended for everyone in it, as the scoreboard shows it.
/// </summary>
public class MatchResult
{
    /// <summary>
    /// The match as the player calls it ("Battle Royale Duo").
    /// </summary>
    public required string ModeText { get; init; }

    /// <summary>
    /// The local player's team won.
    /// </summary>
    public required bool IsWon { get; init; }

    /// <summary>
    /// The rounds of an Arena match, the local player's first ("2 – 1"). Null in a Battle Royale.
    /// </summary>
    public required string? RoundsText { get; init; }

    /// <summary>
    /// How long the match took, until it was decided.
    /// </summary>
    public required long Seconds { get; init; }

    /// <summary>
    /// Everyone who was in the match, the winning team first, a team's players together.
    /// </summary>
    public required IReadOnlyList<MatchResultPlayer> Players { get; init; }
}
