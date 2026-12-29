using Nightclash.GameApi.Repositories;
using Nightclash.Mod.Models;
using Nightclash.Shared;

namespace Nightclash.Mod.Services;

/// <summary>
/// Reads and swaps the player's loadout: the weapons in the hands and the consumables in the quick-item slots. Used by
/// the saved loadouts at the Sparring Equipment and by the Arena (the loadout built at the Roundtable, given back in the arena).
/// </summary>
public static class LoadoutService
{
    const int HandSlotCount = 6; // three weapons per hand
    const int PouchSlotCount = 18; // quick-item slots
    const uint MaxQuantity = 999; // the most of one item the game lets a stack hold

    /// <summary>
    /// The loadout an inventory holds: the weapons in the hands and the consumables in the quick-item slots (not the
    /// flask), one entry per slot. A stack in two slots gives two entries with the same quantity.
    /// Null when the inventory was read in the middle of a change: read it again next tick.
    /// </summary>
    public static Loadout? GetLoadout(Inventory inventory)
    {
        // More than the game allows means the read caught an item halfway through a change.
        if (inventory.PouchItems.Any(item => item.Quantity > MaxQuantity))
        {
            return null;
        }

        List<LoadoutWeapon> weapons = inventory.Weapons
            .Select(weapon => new LoadoutWeapon
            {
                HandSlot = (uint)weapon.HandSlot,
                ItemId = weapon.ItemId,
                CustomWeaponRow = weapon.CustomWeaponRow,
                Skill = weapon.Skill,
                Spell1 = weapon.Spell1,
                Spell2 = weapon.Spell2,
            })
            .ToList();

        List<LoadoutQuickItem> quickItems = inventory.PouchItems
            .Where(IsLoadoutGoods)
            .Select(item => new LoadoutQuickItem { ItemId = item.ItemId, Quantity = item.Quantity })
            .ToList();

        return new Loadout { Weapons = weapons, QuickItems = quickItems };
    }

    /// <summary>
    /// GAME THREAD. Swaps the player's weapons in the hands and consumables in the quick-item slots for the loadout's.
    /// The flask and anything else in the quick-item slots stay. False when it did not work.
    /// Everything that can be checked is checked before the first change. A failure after that leaves the player with
    /// part of the loadout: the caller keeps the loadout from before and compares the result with GetLoadout.
    /// </summary>
    public static bool EquipLoadout(Player player, Loadout loadout)
    {
        if (!IsValid(loadout))
        {
            return false;
        }

        Inventory? inventory = InventoryRepository.GetPlayerInventory(player);
        if (inventory is null)
        {
            return false;
        }

        if (!FitsInPouch(loadout, inventory))
        {
            return false;
        }

        List<InventoryItem> toRemove = GetReplacedItems(inventory);
        if (toRemove.Any(item => item.InventoryIndex == uint.MaxValue || item.Quantity > MaxQuantity))
        {
            return false;
        }

        // From here on the inventory changes.
        foreach (InventoryItem item in toRemove)
        {
            if (!InventoryRepository.RemoveItem(player, item, item.Quantity))
            {
                return false;
            }
        }

        for (int handSlot = 0; handSlot < HandSlotCount; handSlot++)
        {
            if (!InventoryRepository.ClearHand(player, handSlot))
            {
                return false;
            }
        }

        foreach (LoadoutWeapon weapon in loadout.Weapons)
        {
            InventoryItem? added = InventoryRepository.AddItem(player, weapon.ItemId, 1);
            if (added is null ||
                !InventoryRepository.EquipWeapon(player, added, (int)weapon.HandSlot) ||
                !InventoryRepository.UpdateWeaponExtras(player, (int)weapon.HandSlot, weapon.CustomWeaponRow, weapon.Skill, weapon.Spell1, weapon.Spell2))
            {
                return false;
            }
        }

        // A consumable saved in several quick-item slots is one stack: given once, then put in each of its slots.
        var addedStacks = new Dictionary<uint, InventoryItem>(); // item id -> the stack given
        foreach (LoadoutQuickItem item in loadout.QuickItems)
        {
            if (!addedStacks.TryGetValue(item.ItemId, out InventoryItem? stack))
            {
                stack = InventoryRepository.AddItem(player, item.ItemId, item.Quantity);
                if (stack is null)
                {
                    return false;
                }
                addedStacks[item.ItemId] = stack;
            }

            if (InventoryRepository.AddPouchItem(player, stack) is null)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The loadout's consumables fit in the 18 quick-item slots next to what stays there (the flask).
    /// </summary>
    internal static bool FitsInPouch(Loadout loadout, Inventory inventory)
    {
        int staying = inventory.PouchItems.Count(item => !IsLoadoutGoods(item));
        return staying + loadout.QuickItems.Count <= PouchSlotCount;
    }

    /// <summary>
    /// What a loadout takes away: the weapons in the hands and the consumables in the quick-item slots, each stack once (a stack
    /// in two quick-item slots is one stack), in item-list order.
    /// </summary>
    internal static List<InventoryItem> GetReplacedItems(Inventory inventory)
    {
        var replaced = new SortedDictionary<uint, InventoryItem>();
        foreach (Weapon weapon in inventory.Weapons)
        {
            replaced[weapon.InventoryIndex] = weapon;
        }
        foreach (PouchItem item in inventory.PouchItems.Where(IsLoadoutGoods))
        {
            replaced[item.InventoryIndex] = item;
        }
        return [.. replaced.Values];
    }

    /// <summary>
    /// True when the game would accept everything in the loadout. A hand-edited or broken loadouts.json must never reach
    /// the inventory, so the file is checked with this on read and on write, and EquipLoadout checks it again.
    /// </summary>
    public static bool IsValid(Loadout loadout)
    {
        // A name the name dialog would not let the player type.
        if (loadout.Name is not null && !LoadoutMenuText.IsValidName(loadout.Name))
        {
            return false;
        }

        // Each weapon: a real weapon (not "Unarmed" or nothing), in one of the six hand slots, two never in the same slot.
        var usedHandSlots = new HashSet<uint>();
        foreach (LoadoutWeapon weapon in loadout.Weapons)
        {
            bool isWeapon = weapon.ItemId >> 28 == 0 && weapon.ItemId is not (0 or 110000 or uint.MaxValue);
            if (!isWeapon || weapon.HandSlot >= HandSlotCount || !usedHandSlots.Add(weapon.HandSlot))
            {
                return false;
            }
        }

        if (loadout.QuickItems.Count > PouchSlotCount)
        {
            return false;
        }

        // Each quick item: a consumable, not the flask, 1 to 999 of it. A consumable in two slots is one stack, so both
        // entries must say the same quantity.
        var stackQuantities = new Dictionary<uint, uint>();
        foreach (LoadoutQuickItem item in loadout.QuickItems)
        {
            bool isGoods = item.ItemId >> 28 == 4;
            bool isFlask = isGoods && (item.ItemId & 0x0FFFFFFF) is >= 1000 and <= 1025;
            if (!isGoods || isFlask || item.Quantity is 0 or > MaxQuantity)
            {
                return false;
            }

            if (!stackQuantities.TryAdd(item.ItemId, item.Quantity) && stackQuantities[item.ItemId] != item.Quantity)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Same weapons in the same hands and the same quick items in the same order; the name is not compared.
    /// Works both ways round. LoadoutWeapon and LoadoutQuickItem are records, so two with the same values count as equal.
    /// </summary>
    public static bool IsSameLoadout(Loadout first, Loadout second) =>
        first.Weapons.OrderBy(weapon => weapon.HandSlot).SequenceEqual(second.Weapons.OrderBy(weapon => weapon.HandSlot)) &&
        first.QuickItems.SequenceEqual(second.QuickItems);

    /// <summary>
    /// One line for the log: each weapon with its extras, then the quick items. -1 = none / the game's default.
    /// </summary>
    public static string Describe(Loadout loadout) =>
        $"weapons [{string.Join(", ", loadout.Weapons.Select(weapon =>
            $"hand {weapon.HandSlot} item {weapon.ItemId} custom {(int)weapon.CustomWeaponRow} skill {(int)weapon.Skill} spells {(int)weapon.Spell1}/{(int)weapon.Spell2}"))}] " +
        $"quick items [{string.Join(", ", loadout.QuickItems.Select(item => $"{item.ItemId:X8} x{item.Quantity}"))}]";

    /// <summary>
    /// The pouch items a loadout saves and replaces: goods, not the flask.
    /// </summary>
    static bool IsLoadoutGoods(PouchItem item) =>
        item.IsGoods && item.Quantity > 0 && !item.IsFlask;
}
