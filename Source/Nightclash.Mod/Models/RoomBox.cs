namespace Nightclash.Mod.Models;

/// <summary>
/// One of the boxes with players on the custom room's screen: the names of its pieces.
/// </summary>
internal sealed class RoomBox
{
    /// <summary>
    /// The dark background.
    /// </summary>
    public required string Background { get; init; }

    /// <summary>
    /// The line at its top: the team and how many are in it.
    /// </summary>
    public required string Title { get; init; }

    /// <summary>
    /// The players, one per line.
    /// </summary>
    public required string Players { get; init; }
}
