using System.Text.Json.Serialization;

namespace Nightclash.Shared.UI.Models;

/// <summary>
/// The color of a piece at one frame of its animation. The build works out the frames between two marks.
/// </summary>
public sealed class ColorMark
{
    /// <summary>
    /// The frame, as in AnimationMark.
    /// </summary>
    public required int Frame { get; init; }

    /// <summary>
    /// The color there, "#RRGGBB".
    /// </summary>
    public required string Value { get; init; }

    /// <summary>
    /// How it gets here from the mark before.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public MarkEase Ease { get; init; }
}
