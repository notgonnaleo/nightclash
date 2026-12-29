using System.Text.Json.Serialization;

namespace Nightclash.Shared.UI.Models;

/// <summary>
/// A text in the game's font. It wraps at its width; what does not fit in its height is cut.
/// </summary>
public sealed class TextPiece : Piece
{
    /// <summary>
    /// The size of the letters.
    /// </summary>
    public required int Size { get; init; }

    /// <summary>
    /// The color, "#RRGGBB".
    /// </summary>
    public string Color { get; set; } = "#C4C9CE";

    /// <summary>
    /// The side its lines start from.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public TextAlign Align { get; init; }

    /// <summary>
    /// The dark shade around the letters, to read them on any background. Null = none.
    /// </summary>
    public TextHalo? Halo { get; init; }

    /// <summary>
    /// What is written, when the mod never writes in it.
    /// </summary>
    public string? Text { get; init; }

    /// <summary>
    /// Only for the editor: an example of what the mod or the game writes.
    /// </summary>
    public string? Sample { get; init; }
}
