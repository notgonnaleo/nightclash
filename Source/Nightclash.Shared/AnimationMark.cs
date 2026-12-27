namespace Nightclash.Shared;

/// <summary>
/// How a part looks at one frame of its animation.
/// </summary>
public sealed class AnimationMark
{
    /// <summary>
    /// The frame. The first one is 0.
    /// </summary>
    public required int Frame { get; init; }

    /// <summary>
    /// How far to the right of its place it is, in pixels.
    /// </summary>
    public int MoveX { get; init; }

    /// <summary>
    /// How large it is: 1 = its own size.
    /// </summary>
    public double Scale { get; init; } = 1;

    /// <summary>
    /// How solid it is, from 0 (not seen) to 1.
    /// </summary>
    public double Opacity { get; init; } = 1;
}
