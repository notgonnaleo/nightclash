namespace Nightclash.Shared.UI.Models;

/// <summary>
/// The copies of a group, evenly apart.
/// </summary>
public sealed class PieceRepeat
{
    /// <summary>
    /// How many there are.
    /// </summary>
    public required int Count { get; init; }

    /// <summary>
    /// How far to the right each one is of the one before.
    /// </summary>
    public int X { get; init; }

    /// <summary>
    /// How far under the one before each one is.
    /// </summary>
    public int Y { get; init; }
}
