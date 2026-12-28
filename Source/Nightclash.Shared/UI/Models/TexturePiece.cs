using System.Text.Json.Serialization;

namespace Nightclash.Shared.UI.Models;

/// <summary>
/// One of the game's menu textures, stretched to its size.
/// </summary>
public sealed class TexturePiece : Piece
{
    /// <summary>
    /// The texture's name. Only the ones of the common menu textures (01_common) are always in memory: the UI gallery shows them.
    /// </summary>
    [JsonPropertyOrder(-6)]
    public required string Texture { get; init; }

    /// <summary>
    /// From 0 (not seen) to 1, on top of the texture's own.
    /// </summary>
    public double Opacity { get; set; } = 1;
}
