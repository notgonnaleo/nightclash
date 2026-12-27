namespace Nightclash.GameApi.UI;

/// <summary>
/// Where a part of a Screen is, from the left and the top of the screen or of its group.
/// </summary>
internal sealed record PartPosition
{
    /// <summary>
    /// From the left.
    /// </summary>
    public required int X { get; init; }

    /// <summary>
    /// From the top.
    /// </summary>
    public required int Y { get; init; }
}
