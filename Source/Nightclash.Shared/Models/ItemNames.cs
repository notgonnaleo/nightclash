namespace Nightclash.Shared.Models;

/// <summary>
/// The game's English names by id, for what runs outside the game. Nightclash.Tools writes them (itemnames), the launcher reads them.
/// </summary>
public class ItemNames
{
    /// <summary>
    /// The weapons, shields, staves and seals, by their id at upgrade level 0.
    /// </summary>
    public required SortedDictionary<uint, string> Weapons { get; init; }

    /// <summary>
    /// The weapon skills.
    /// </summary>
    public required SortedDictionary<uint, string> Skills { get; init; }

    /// <summary>
    /// The sorceries and incantations.
    /// </summary>
    public required SortedDictionary<uint, string> Spells { get; init; }

    /// <summary>
    /// The consumables, without the first hex digit (4) of their item id.
    /// </summary>
    public required SortedDictionary<uint, string> Goods { get; init; }
}
