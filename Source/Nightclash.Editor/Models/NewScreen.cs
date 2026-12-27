namespace Nightclash.Editor.Models;

/// <summary>
/// What the page sends to make a screen.
/// </summary>
public sealed class NewScreen
{
    /// <summary>
    /// The file, without ".json": small letters, digits and "-".
    /// </summary>
    public required string Name { get; init; }
}
