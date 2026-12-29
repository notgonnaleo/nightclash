using System.Text.Json;

namespace Nightclash.Editor.Models;

/// <summary>
/// What the page sends to save a screen.
/// </summary>
public sealed class ScreenChange
{
    /// <summary>
    /// The version the page opened or saved last. The save is refused when the file is another by now.
    /// </summary>
    public required string Version { get; init; }

    /// <summary>
    /// The whole file.
    /// </summary>
    public required JsonElement Content { get; init; }
}
