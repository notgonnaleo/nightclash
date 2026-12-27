using System.Text.Json.Serialization;

namespace Nightclash.Shared.UI.Models;

/// <summary>
/// A JSON file of ours that changes how the game looks (UI_EDITOR.md). `kind` in the file says which of the three it is.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(ScreenFile), "screen")]
[JsonDerivedType(typeof(ChangeFile), "change")]
[JsonDerivedType(typeof(BannerFile), "banner")]
public abstract class UiFile
{
    /// <summary>
    /// The game's layout file it makes or changes, without ".gfx".
    /// </summary>
    [JsonPropertyOrder(-1)]
    public required string File { get; init; }
}
