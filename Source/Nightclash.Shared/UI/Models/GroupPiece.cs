using System.Text.Json.Serialization;

namespace Nightclash.Shared.UI.Models;

/// <summary>
/// Pieces that go together: the mod can move or hide them as one. In the mod the name of a piece in it is "Group/Piece".
/// </summary>
public sealed class GroupPiece : Piece
{
    /// <summary>
    /// The pieces, the last one in front. Their places start at the group's.
    /// </summary>
    [JsonPropertyOrder(3)]
    public required Piece[] Pieces { get; init; }

    /// <summary>
    /// Several of the same group. The mod sees a number after the name: "Row0", "Row1". Null = one, without a number.
    /// </summary>
    public PieceRepeat? Repeat { get; init; }

    /// <summary>
    /// What is different in one of the copies.
    /// </summary>
    public CopyException[] Exceptions { get; set; } = [];
}
