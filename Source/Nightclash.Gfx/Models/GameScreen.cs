namespace Nightclash.Gfx.Models;

/// <summary>
/// A screen of the game as the editor shows it.
/// </summary>
public sealed class GameScreen
{
    /// <summary>
    /// The game's layout file, without ".gfx".
    /// </summary>
    public required string File { get; init; }

    /// <summary>
    /// The file's SHA-256, for ChangeFile.Original.
    /// </summary>
    public required string Original { get; init; }

    /// <summary>
    /// The pieces of the screen itself, the last one in front.
    /// </summary>
    public required GamePart[] Parts { get; init; }

    /// <summary>
    /// The pieces of each clip, by its number. The same clip can be in many places.
    /// </summary>
    public required Dictionary<int, GamePart[]> Clips { get; init; }
}
