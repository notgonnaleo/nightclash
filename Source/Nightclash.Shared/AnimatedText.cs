namespace Nightclash.Shared;

/// <summary>
/// A text of a screen that plays an animation. The text is fixed: it is in the layout file.
/// </summary>
public sealed class AnimatedText
{
    /// <summary>
    /// The frames an animation shows in a second.
    /// </summary>
    public const int FramesPerSecond = 30;

    /// <summary>
    /// The part's name.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// What is written.
    /// </summary>
    public required string Text { get; init; }

    /// <summary>
    /// Where the middle of the text is.
    /// </summary>
    public required int X { get; init; }

    /// <summary>
    /// Where the middle of the text is.
    /// </summary>
    public required int Y { get; init; }

    /// <summary>
    /// The width the text has.
    /// </summary>
    public required int Width { get; init; }

    /// <summary>
    /// The size of the letters.
    /// </summary>
    public required int Size { get; init; }

    /// <summary>
    /// The color, 0xAARRGGBB.
    /// </summary>
    public required uint Color { get; init; }

    /// <summary>
    /// How many frames the animation has.
    /// </summary>
    public required int FrameCount { get; init; }

    /// <summary>
    /// The game plays it from the moment the screen opens, over and over. If not, it waits on its first frame until the mod plays it, once.
    /// </summary>
    public bool PlaysByItself { get; init; }

    /// <summary>
    /// How the text looks along the animation, in the order of their frames. The frames between two marks go evenly from one to the other.
    /// </summary>
    public required AnimationMark[] Marks { get; init; }
}
