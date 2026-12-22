namespace Nightclash.Launcher.Models;

/// <summary>
/// A weapon or an item of a loadout, as the Loadouts page shows it.
/// </summary>
public class LoadoutItem
{
    /// <summary>
    /// The name in the game.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// The skill and spells that are not the weapon's normal ones, or how many of an item. Empty when there is nothing to add.
    /// </summary>
    public required string Detail { get; init; }
}
