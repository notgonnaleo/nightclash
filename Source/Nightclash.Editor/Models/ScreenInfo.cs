namespace Nightclash.Editor.Models;

/// <summary>
/// A file of ours in the list of what can be opened.
/// </summary>
public sealed class ScreenInfo
{
    /// <summary>
    /// The file, without ".json".
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// The game's layout file it makes or changes, without ".gfx".
    /// </summary>
    public required string File { get; init; }

    /// <summary>
    /// True for the changes to a screen of the game, false for a screen of ours.
    /// </summary>
    public required bool IsChange { get; init; }
}
