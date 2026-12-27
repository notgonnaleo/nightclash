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
    /// Where it stands among the pieces of its clip: a higher one is in front.
    /// </summary>
    public required ushort Depth { get; init; }

    /// <summary>
    /// What says where it is and how large, in every frame that does.
    /// </summary>
    public required IReadOnlyList<GFX.PlaceObject> Placements { get; init; }

    /// <summary>
    /// The number of what is shown there.
    /// </summary>
    public required ushort Character { get; init; }
}
