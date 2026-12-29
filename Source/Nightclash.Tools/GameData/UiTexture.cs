namespace Nightclash.Tools.GameData;

/// <summary>
/// One of the game's menu textures, as the UI gallery shows it.
/// </summary>
internal sealed class UiTexture
{
    /// <summary>
    /// The name the game's screens use for it, such as "MENU_Cmn_bg_01".
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Its width in the game's screens, in pixels.
    /// </summary>
    public required int Width { get; init; }

    /// <summary>
    /// Its height in the game's screens, in pixels.
    /// </summary>
    public required int Height { get; init; }

    /// <summary>
    /// The layout files that show it, without ".gfx". Empty when no file names it: then the game picks it while it runs, as it does with icons.
    /// </summary>
    public required IReadOnlyList<string> Screens { get; init; }
}
