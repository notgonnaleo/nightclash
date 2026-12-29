using System.Numerics;

namespace Nightclash.GameApi.Models;

/// <summary>
/// The circle of the Night's Tide (MEMORY_MAP §16), centres as x / z in the players' Position frame. While it closes its centre
/// moves in a straight line to where the closing ends: EndCentre and EndRadius. Both equal the live ones while it stands still.
/// </summary>
public class TideCircle
{
    /// <summary>
    /// The circle's centre now.
    /// </summary>
    public Vector2 Centre { get; init; }

    /// <summary>
    /// The circle's radius now, in metres.
    /// </summary>
    public float Radius { get; init; }

    /// <summary>
    /// Where the centre will be when the circle stops closing.
    /// </summary>
    public Vector2 EndCentre { get; init; }

    /// <summary>
    /// The radius when the circle stops closing, in metres.
    /// </summary>
    public float EndRadius { get; init; }
}
