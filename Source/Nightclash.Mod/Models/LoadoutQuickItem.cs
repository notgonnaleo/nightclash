namespace Nightclash.Mod.Models;

/// <summary>
/// An item saved in one quick-item slot of a loadout. A stack saved in two slots is two entries with the same item
/// and the same quantity.
/// </summary>
public record LoadoutQuickItem
{
    /// <summary>
    /// The item (a consumable: its first hex digit is 4).
    /// </summary>
    public required uint ItemId { get; init; }

    /// <summary>
    /// How many, 1 to 999.
    /// </summary>
    public required uint Quantity { get; init; }
}
