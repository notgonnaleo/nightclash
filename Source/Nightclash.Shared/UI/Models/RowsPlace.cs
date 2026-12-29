namespace Nightclash.Shared.UI.Models;

/// <summary>
/// The top left corner of the first row; the others go under it, 54 pixels apart.
/// </summary>
public sealed class RowsPlace
{
    /// <summary>
    /// The width of a row.
    /// </summary>
    public const int RowWidth = 490;

    /// <summary>
    /// The height of a row.
    /// </summary>
    public const int RowHeight = 52;

    /// <summary>
    /// From the left.
    /// </summary>
    public required int X { get; init; }

    /// <summary>
    /// From the top.
    /// </summary>
    public required int Y { get; init; }
}
