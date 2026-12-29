namespace Nightclash.GameApi.Models;

/// <summary>
/// What the game counts while a player lies downed (MEMORY_MAP §6): the revive bar their teammates' hits empty, and the
/// clock that kills them when it runs out.
/// </summary>
public class DownedState
{
    /// <summary>
    /// What is left of the revive bar. Hits empty it, and at 0 the player gets up.
    /// </summary>
    public float ReviveBar { get; init; }

    /// <summary>
    /// Seconds left before the downed player dies.
    /// </summary>
    public float BleedOutClock { get; init; }

    /// <summary>
    /// A hit sets it to about 3.5 seconds; the bleed-out clock stands still while it is above 0.
    /// </summary>
    public float BleedOutPause { get; init; }

    /// <summary>
    /// The Handle of the player whose hit emptied the revive bar; null = nobody.
    /// </summary>
    public ulong? RevivedBy { get; init; }
}
