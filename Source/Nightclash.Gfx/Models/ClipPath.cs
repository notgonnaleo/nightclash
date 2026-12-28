using SoulsFormats;

namespace Nightclash.Gfx.Models;

/// <summary>
/// A piece of a game screen, found by its path.
/// </summary>
internal sealed class ClipPath
{
    /// <summary>
    /// The clip it is in. Null = the screen itself.
    /// </summary>
    public required GFX.DefineSprite? Clip { get; init; }

    /// <summary>
    /// The clip's number, 0 for the screen itself: the same for every path that leads to the clip.
    /// </summary>
    public int ClipId => Clip?.Id ?? 0;

    /// <summary>
    /// The piece itself.
    /// </summary>
    public required ClipPart Part { get; init; }
}
