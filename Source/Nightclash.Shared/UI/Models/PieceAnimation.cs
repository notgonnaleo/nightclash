using System.Text.Json.Serialization;

namespace Nightclash.Shared.UI.Models;

/// <summary>
/// How a piece moves. A value without marks stays as the piece has it.
/// </summary>
public sealed class PieceAnimation
{
    /// <summary>
    /// How many frames an animation shows in a second.
    /// </summary>
    public const int FramesPerSecond = 30;

    /// <summary>
    /// The game plays it from the moment the screen opens, over and over. If not, it waits on its first frame until the mod plays it, once.
    /// Not for a banner: the game plays those once.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Repeats { get; init; }

    /// <summary>
    /// How far to the right of its place it is.
    /// </summary>
    public AnimationMark[] X { get; set; } = [];

    /// <summary>
    /// How far under its place it is.
    /// </summary>
    public AnimationMark[] Y { get; set; } = [];

    /// <summary>
    /// How large it is: 1 = its own size. It grows from its middle; a text from the middle of its first line.
    /// </summary>
    public AnimationMark[] Scale { get; set; } = [];

    /// <summary>
    /// How far it is turned to the right, in degrees, on top of its own rotation. It turns around the point it grows from.
    /// </summary>
    public AnimationMark[] Rotation { get; set; } = [];

    /// <summary>
    /// From 0 (not seen) to 1.
    /// </summary>
    public AnimationMark[] Opacity { get; set; } = [];

    /// <summary>
    /// The color of a text or a plain color, in the place of its own. Over anything else it is a colored glass: white = as it is.
    /// </summary>
    public ColorMark[] Color { get; set; } = [];

    /// <summary>
    /// How many frames it has: up to its last mark.
    /// </summary>
    [JsonIgnore]
    public int FrameCount => new[] { X, Y, Scale, Rotation, Opacity }.SelectMany(marks => marks).Select(mark => mark.Frame).Concat(Color.Select(mark => mark.Frame)).Max() + 1;
}
