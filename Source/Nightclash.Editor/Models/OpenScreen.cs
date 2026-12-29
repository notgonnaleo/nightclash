using System.Text.Json;

namespace Nightclash.Editor.Models;

/// <summary>
/// A screen file as the page gets it.
/// </summary>
public sealed class OpenScreen
{
    /// <summary>
    /// The file, without ".json".
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Stands for what is in the file: another one means the file changed.
    /// </summary>
    public required string Version { get; init; }

    /// <summary>
    /// The file itself (UI_EDITOR.md §4).
    /// </summary>
    public required JsonElement Content { get; init; }
}
