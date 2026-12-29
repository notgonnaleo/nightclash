namespace Nightclash.GameApi.Models;

/// <summary>
/// The match clock on the combat screen, as ready texts. A record: the repository compares it with the one on the screen.
/// </summary>
public sealed record HudTimer
{
    /// <summary>
    /// True: in the middle, at the top. False: in the top right corner, under the runes.
    /// </summary>
    public required bool IsCentered { get; init; }

    /// <summary>
    /// The clock is red: the overtime, the deathmatch.
    /// </summary>
    public required bool IsRed { get; init; }

    /// <summary>
    /// The small line on top ("Day 2").
    /// </summary>
    public required string Title { get; init; }

    /// <summary>
    /// The time under it ("12:41").
    /// </summary>
    public required string Time { get; init; }
}
