namespace Nightclash.Gfx.Models;

/// <summary>
/// A piece of a game screen as the editor shows it.
/// </summary>
public sealed class GamePart
{
    /// <summary>
    /// How our files write it in a path: its name, or its depth in brackets. Null = it cannot be told from another one, so not changed.
    /// </summary>
    public required string? Piece { get; init; }

    /// <summary>
    /// Where it stands among the others: a higher one is in front.
    /// </summary>
    public required int Depth { get; init; }

    /// <summary>
    /// What it is.
    /// </summary>
    public required GamePartType Type { get; init; }

    /// <summary>
    /// The clip it shows (GameScreen.Clips). Null = it is not one.
    /// </summary>
    public int? Clip { get; init; }

    /// <summary>
    /// How what it shows is stretched, turned and moved: the six numbers of matrix() in CSS, in pixels.
    /// </summary>
    public required double[] Matrix { get; init; }

    /// <summary>
    /// How its colors change: by how much red, green, blue and opacity are multiplied, then what is added to each, 0 to 1. Null = as they are.
    /// </summary>
    public double[]? Color { get; init; }

    /// <summary>
    /// Whether it is there while nothing happens. If not, the game shows it only at times.
    /// </summary>
    public required bool IsShown { get; init; }

    /// <summary>
    /// Whether it goes from one place to another in some animation.
    /// </summary>
    public required bool Moves { get; init; }

    /// <summary>
    /// Not null = it is not seen: it cuts the ones in front of it, up to this depth.
    /// </summary>
    public int? CutsTo { get; init; }

    /// <summary>
    /// The left side of what it draws. The four are 0 for a clip: that is up to what is in it.
    /// </summary>
    public double Left { get; init; }

    /// <summary>
    /// The top side.
    /// </summary>
    public double Top { get; init; }

    /// <summary>
    /// The width.
    /// </summary>
    public double Width { get; init; }

    /// <summary>
    /// The height.
    /// </summary>
    public double Height { get; init; }

    /// <summary>
    /// The texture's name.
    /// </summary>
    public string? Texture { get; init; }

    /// <summary>
    /// What a text says until the game writes something else.
    /// </summary>
    public string? Text { get; init; }

    /// <summary>
    /// The height of the letters.
    /// </summary>
    public double? TextSize { get; init; }

    /// <summary>
    /// The color of the letters, "#RRGGBBAA".
    /// </summary>
    public string? TextColor { get; init; }

    /// <summary>
    /// The side the text keeps to: "left", "center", "right" or "justify".
    /// </summary>
    public string? TextAlign { get; init; }

    /// <summary>
    /// Whether a long text goes on in the next line.
    /// </summary>
    public bool? TextWraps { get; init; }

    /// <summary>
    /// What a shape is made of, the last one in front.
    /// </summary>
    public GameOutline[]? Outlines { get; init; }
}
