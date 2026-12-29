using System.Text.Json.Serialization;

namespace Nightclash.Shared.UI.Models;

/// <summary>
/// What is different in a piece of the game. Null = as the game has it.
/// </summary>
public sealed class PieceChange
{
    /// <summary>
    /// The piece, with the ones it is in before it ("ItemList/Item_0_0"). One without a name is its depth ("[18]"). A piece the game
    /// uses in several places is one: it changes in all of them.
    /// </summary>
    public required string Piece { get; init; }

    /// <summary>
    /// From the left. For a piece that moves in the game, where it is while nothing happens; the rest of its way moves along.
    /// </summary>
    public double? X { get; init; }

    /// <summary>
    /// From the top.
    /// </summary>
    public double? Y { get; init; }

    /// <summary>
    /// Its width: 1 = the size it was drawn with.
    /// </summary>
    public double? ScaleX { get; init; }

    /// <summary>
    /// Its height: 1 = the size it was drawn with.
    /// </summary>
    public double? ScaleY { get; init; }

    /// <summary>
    /// The game never shows it.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Hidden { get; init; }
}
