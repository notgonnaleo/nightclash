using System.Text.Json.Serialization;

namespace Nightclash.Shared.UI.Models;

/// <summary>
/// The value of a piece at one frame of its animation. The build works out the frames between two marks.
/// </summary>
public sealed class AnimationMark
{
    /// <summary>
    /// The frame. The first one is 0; before it, the piece is already on its way when it shows.
    /// </summary>
    public required int Frame { get; init; }

    /// <summary>
    /// The value there.
    /// </summary>
    public required double Value { get; init; }

    /// <summary>
    /// How it gets here from the mark before.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public MarkEase Ease { get; init; }
}
