using System.Text.Json;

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

    /// <summary>
    /// What is in it, for the changes to a screen of the game. Null = an empty screen of ours.
    /// </summary>
    public JsonElement? Content { get; init; }
}
