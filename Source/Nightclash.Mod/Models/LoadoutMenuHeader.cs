namespace Nightclash.Mod.Models;

/// <summary>
/// The title and summary line at the top of one loadout slot's menu.
/// </summary>
public class LoadoutMenuHeader
{
    /// <summary>
    /// The loadout's name.
    /// </summary>
    public required string Title { get; init; }

    /// <summary>
    /// "2 weapons  ·  3 pouch slots", with "Equipped" in front for the one the player wears.
    /// </summary>
    public required string Summary { get; init; }
}
