namespace Nightclash.GameApi.Models;

/// <summary>
/// The expedition's Night's Tide as this game sees it: the day clock and the circle's radius (MEMORY_MAP §16).
/// </summary>
public class NightTide
{
    /// <summary>
    /// The day clock's time now.
    /// </summary>
    public ClockTime Time { get; init; }

    /// <summary>
    /// How fast the day clock runs: game seconds per real second.
    /// </summary>
    public float ClockSpeed { get; init; }

    /// <summary>
    /// The circle's radius now, in metres.
    /// </summary>
    public float CircleRadius { get; init; }

    /// <summary>
    /// The game took the last time we asked for, so a new one can be asked.
    /// </summary>
    public bool CanRequestTime { get; init; }
}
