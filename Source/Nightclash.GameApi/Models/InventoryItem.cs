namespace Nightclash.GameApi.Models;

/// <summary>
/// One stack of something the player carries: a weapon, a pile of Fire Pots, a key item...
/// Weapon and PouchItem are the same thing plus where it sits (a hand or a quick-item slot).
/// </summary>
public class InventoryItem
{
    /// <summary>
    /// The game's ID card for this stack. It stays the same while the stack exists, wherever it goes.
    /// The same Handle in two places (two quick-item slots, say) means it is the same stack, not two.
    /// </summary>
    public uint Handle { get; init; }

    /// <summary>
    /// Which item this is (that exact sword, that exact Fire Pot). Written in hex, the first digit tells the kind:
    /// 0 = weapon, 2 = talisman, 4 = consumables and other goods.
    /// </summary>
    public uint ItemId { get; init; }

    /// <summary>
    /// How many the stack holds (5 Fire Pots = 5). A weapon is always 1.
    /// </summary>
    public uint Quantity { get; init; }

    /// <summary>
    /// Where the stack is in the player's item list, like a line number. The game asks for this number to remove or
    /// equip an item. It can change when items come and go, so to recognise a stack use Handle.
    /// </summary>
    public uint InventoryIndex { get; init; }

    /// <summary>
    /// A weapon (first hex digit of ItemId = 0).
    /// </summary>
    public bool IsWeapon => ItemId >> 28 == 0;

    /// <summary>
    /// A talisman (first hex digit of ItemId = 2).
    /// </summary>
    public bool IsTalisman => ItemId >> 28 == 2;

    /// <summary>
    /// A consumable or other goods: Fire Pots, throwing knives, the flask, relics, keys (first hex digit of ItemId = 4).
    /// </summary>
    public bool IsGoods => ItemId >> 28 == 4;

    /// <summary>
    /// The starting flask (the Flask of Crimson Tears the player always has).
    /// </summary>
    public bool IsFlask => IsGoods && (ItemId & 0x0FFFFFFF) is >= 1000 and <= 1025;

    /// <summary>
    /// The game's own goods: relics, murk, keys. Never dropped or saved as loot.
    /// </summary>
    public bool IsSystemGoods => IsGoods && (ItemId & 0x0FFFFFFF) >= 10000;
}
