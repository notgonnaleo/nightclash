using System.Numerics;

namespace Nightclash.GameApi.Models;

/// <summary>
/// The circle of the Night's Tide (MEMORY_MAP §16), centres as x / z in the players' Position frame. While it closes its centre
/// moves in a straight line to where the closing ends: EndCentre and EndRadius. Both equal the live ones while it stands still.
/// </summary>
public record TideCircle(Vector2 Centre, float Radius, Vector2 EndCentre, float EndRadius);
