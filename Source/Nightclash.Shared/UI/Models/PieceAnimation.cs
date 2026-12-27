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
    /// From 0 (not seen) to 1.
    /// </summary>
    public AnimationMark[] Opacity { get; set; } = [];

    /// <summary>
    /// How many frames it has: up to its last mark.
    /// </summary>
    [JsonIgnore]
    public int FrameCount => new[] { X, Y, Scale, Opacity }.SelectMany(marks => marks).Max(mark => mark.Frame) + 1;
}
