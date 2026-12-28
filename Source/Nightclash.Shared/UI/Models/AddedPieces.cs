namespace Nightclash.Shared.UI.Models;

/// <summary>
/// New pieces in a screen of the game, in front of what is there.
/// </summary>
public sealed class AddedPieces
{
    /// <summary>
    /// The piece of the game they go in, written as in PieceChange. Null = the screen itself.
    /// </summary>
    public string? Parent { get; init; }

    /// <summary>
    /// The pieces, the last one in front.
    /// </summary>
    public required Piece[] Pieces { get; init; }
}
