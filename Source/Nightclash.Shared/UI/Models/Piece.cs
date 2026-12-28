using System.Text.Json.Serialization;

namespace Nightclash.Shared.UI.Models;

/// <summary>
/// Something on a screen. Positions and sizes are pixels of a 1920x1080 stage, whatever the player's resolution.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(TexturePiece), "texture")]
[JsonDerivedType(typeof(PicturePiece), "picture")]
[JsonDerivedType(typeof(TextPiece), "text")]
[JsonDerivedType(typeof(BoxPiece), "box")]
[JsonDerivedType(typeof(FillPiece), "fill")]
[JsonDerivedType(typeof(GroupPiece), "group")]
public abstract class Piece
{
    /// <summary>
    /// How the mod finds it: letters, digits and "_" only. Null = the mod never needs it.
    /// </summary>
    [JsonPropertyOrder(-7)]
    public string? Name { get; init; }

    /// <summary>
    /// The left side.
    /// </summary>
    [JsonPropertyOrder(-5)]
    public int X { get; init; }

    /// <summary>
    /// The top side.
    /// </summary>
    [JsonPropertyOrder(-4)]
    public int Y { get; init; }

    /// <summary>
    /// The width.
    /// </summary>
    [JsonPropertyOrder(-3), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Width { get; init; }

    /// <summary>
    /// The height.
    /// </summary>
    [JsonPropertyOrder(-2), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Height { get; init; }

    /// <summary>
    /// How far it is turned to the right, in degrees, around its middle; a text around the middle of its first line.
    /// </summary>
    [JsonPropertyOrder(-1), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Rotation { get; init; }

    /// <summary>
    /// Only for the editor, which does not show it: for pieces in the same place, such as "Victory" and "Defeat".
    /// </summary>
    [JsonPropertyOrder(1), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Hidden { get; init; }

    /// <summary>
    /// How it moves. Null = it stands still.
    /// </summary>
    [JsonPropertyOrder(2)]
    public PieceAnimation? Animate { get; init; }
}
