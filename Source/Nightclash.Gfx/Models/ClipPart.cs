using SoulsFormats;

namespace Nightclash.Gfx.Models;

/// <summary>
/// A piece of a game screen, or of a clip in it, through all the frames it is in.
/// </summary>
internal sealed class ClipPart
{
    /// <summary>
    /// Its name. Null = the game's code never looks for it.
    /// </summary>
    public required string? Name { get; init; }

    /// <summary>
    /// Where it stands among the others: a higher one is in front.
    /// </summary>
    public required ushort Depth { get; init; }

    /// <summary>
    /// The number of what is shown there.
    /// </summary>
    public required ushort Character { get; init; }

    /// <summary>
    /// Not null = it is not seen: it cuts the ones in front of it, up to this depth.
    /// </summary>
    public required ushort? ClipDepth { get; init; }

    /// <summary>
    /// What puts it on the screen and moves it, in every frame that does.
    /// </summary>
    public List<GFX.PlaceObject> Placements { get; } = [];

    /// <summary>
    /// Whether it is there while the clip rests. If not, the game shows it only at times.
    /// </summary>
    public bool IsShown { get; set; }

    /// <summary>
    /// Its place and size while the clip rests, or else when it first shows. Null = at the corner, as it was drawn.
    /// </summary>
    public GFX.Matrix? Matrix { get; set; }

    /// <summary>
    /// Its color change at that moment. Null = none.
    /// </summary>
    public GFX.ColorTransform? Color { get; set; }
}
