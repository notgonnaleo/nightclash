namespace Nightclash.Shared;

/// <summary>
/// The texts a menu of the mod (Nightclash.GameApi.UI.Menu) writes its lines over. The game shows text by id, so the game data
/// holds placeholders with these ids and the mod replaces them in memory each time it opens a menu.
/// </summary>
public static class MenuTextIds
{
    public const int FirstRow = 99102000;
    public const int MaxRows = 20;
    public const int Title = 99102100;

    /// <summary>
    /// UTF-16 units of a placeholder, the terminator included.
    /// </summary>
    public const int Units = 120;
}
