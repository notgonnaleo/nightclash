namespace Nightclash.Shared.UI.Models;

/// <summary>
/// A rectangle of one plain color.
/// </summary>
public sealed class FillPiece : Piece
{
    /// <summary>
    /// The color, "#RRGGBB".
    /// </summary>
    public required string Color { get; init; }

    /// <summary>
    /// From 0 (not seen) to 1.
    /// </summary>
    public double Opacity { get; set; } = 1;
}
