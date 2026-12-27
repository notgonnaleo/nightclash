namespace Nightclash.Gfx.Models;

/// <summary>
/// One color of a shape, and where it goes.
/// </summary>
public sealed class GameOutline
{
    /// <summary>
    /// The outline as an SVG path, in pixels.
    /// </summary>
    public required string Path { get; init; }

    /// <summary>
    /// "#RRGGBBAA". For one that goes from a color to another, the middle one.
    /// </summary>
    public required string Color { get; init; }

    /// <summary>
    /// How thick the line is. Null = it is not a line: what is inside has the color.
    /// </summary>
    public double? Line { get; init; }

    /// <summary>
    /// The texture that fills it instead of the color. Null = none.
    /// </summary>
    public string? Texture { get; init; }
}
