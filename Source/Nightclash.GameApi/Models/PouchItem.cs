namespace Nightclash.GameApi.Models;

/// <summary>
/// An item the player has in one of the 18 quick-item slots: Fire Pots, throwing knives, and so on.
/// </summary>
public class PouchItem : InventoryItem
{
    /// <summary>
    /// Which quick-item slot, 0 to 17. One stack can sit in two slots: then there are two PouchItems with the same Handle,
    /// and they share the same Quantity.
    /// </summary>
    public int PouchSlot { get; init; }
}
