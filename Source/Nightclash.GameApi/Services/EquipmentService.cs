using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;

namespace Nightclash.Mod.Services;

/// <summary>
/// Reads and swaps the equipment a loadout owns: the hand weapons and the pouch goods. Used by the saved loadouts
/// at the Sparring Equipment and by the Arena (the kit built at the Roundtable, given back in the arena).
/// </summary>
public static class EquipmentService
{
    /// <summary>
    /// What a loadout keeps of the player right now: the hand weapons and the pouch goods (not the flask), one entry per
    /// pouch slot. A good in several slots is one stack in the inventory, so its entries repeat the same quantity.
    /// Only reads memory.
    /// </summary>
    public static SavedEquipment Capture(nint exeBase, nint gameData)
    {
        var weapons = InventoryRepository.GetHandWeapons(exeBase, gameData)
            .Select(weapon => new SavedWeapon((uint)weapon.HandSlot, weapon.ItemId, weapon.CustomWeaponRow, weapon.Skill, weapon.Spell1, weapon.Spell2))
            .ToList();

        var quickItems = new List<SavedQuickItem>();
        foreach (PouchItem item in InventoryRepository.GetPouchItems(gameData))
        {
            if (item.Quantity > SavedEquipment.MaxQuantity)
                throw new InvalidOperationException($"pouch slot {item.PouchSlot}: invalid quantity {item.Quantity}");

            if (IsLoadoutGoods(item))
                quickItems.Add(new(item.ItemId, item.Quantity));
        }

        var equipment = new SavedEquipment(weapons, quickItems);
        equipment.Validate();
        return equipment;
    }

    /// <summary>
    /// GAME THREAD. Swaps what a loadout owns (hand weapons, pouch goods) for the requested ones. The flask and anything
    /// else in the pouch stay. Everything that can be checked is checked before the first change.
    /// </summary>
    public static void Apply(nint exeBase, nint gameData, SavedEquipment requested)
    {
        requested.Validate();
        InventoryRepository.EnsureGameFunctions(exeBase);

        // Inventory index -> how many to remove. Sorted so the removals always run in the same order.
        var toRemove = new SortedDictionary<uint, uint>();
        foreach (HandWeapon weapon in InventoryRepository.GetHandWeapons(exeBase, gameData))
            toRemove[weapon.InventoryIndex] = 1;

        List<PouchItem> pouch = InventoryRepository.GetPouchItems(gameData);
        List<PouchItem> replaced = pouch.Where(IsLoadoutGoods).ToList();
        foreach (PouchItem item in replaced)
            toRemove[item.InventoryIndex] = item.Quantity;

        if (pouch.Count - replaced.Count + requested.QuickItems.Count > InventoryRepository.PouchSlotCount)
            throw new InvalidOperationException("the saved quick items do not fit in the pouch");
        if (toRemove.Any(pair => pair.Key == uint.MaxValue || pair.Value > SavedEquipment.MaxQuantity))
            throw new InvalidOperationException("invalid inventory removal");

        // From here on the inventory changes.
        foreach (var (inventoryIndex, quantity) in toRemove)
            InventoryRepository.RemoveItem(exeBase, gameData, inventoryIndex, quantity);

        for (int handSlot = 0; handSlot < InventoryRepository.HandSlotCount; handSlot++)
            InventoryRepository.ClearHand(exeBase, gameData, handSlot);

        foreach (SavedWeapon weapon in requested.Weapons)
        {
            uint countBefore = InventoryRepository.GetInventoryCount(gameData);
            uint inventoryIndex = InventoryRepository.AddItem(exeBase, gameData, weapon.ItemId, 1);
            if (InventoryRepository.GetInventoryCount(gameData) <= countBefore)
                throw new InvalidOperationException($"cannot add weapon {weapon.ItemId}");

            InventoryRepository.EquipWeapon(exeBase, gameData, (int)weapon.HandSlot, inventoryIndex, weapon.ItemId);
            InventoryRepository.SetWeaponExtras(exeBase, gameData, (int)weapon.HandSlot, weapon.CustomWeaponRow, weapon.Skill, weapon.Spell1, weapon.Spell2);
        }

        // A good saved in several pouch slots is one stack: added once, then put in each of its slots.
        var addedStacks = new Dictionary<uint, uint>(); // item id -> inventory index
        foreach (SavedQuickItem item in requested.QuickItems)
        {
            if (!addedStacks.TryGetValue(item.ItemId, out uint inventoryIndex))
            {
                inventoryIndex = InventoryRepository.AddItem(exeBase, gameData, item.ItemId, item.Quantity);
                addedStacks[item.ItemId] = inventoryIndex;
            }
            InventoryRepository.PutInPouch(exeBase, gameData, inventoryIndex);
        }
    }

    /// <summary>
    /// The pouch items a loadout saves and replaces: goods, not the flask.
    /// </summary>
    static bool IsLoadoutGoods(PouchItem item) =>
        SavedEquipment.IsGoods(item.ItemId) && item.Quantity > 0 && !SavedEquipment.IsFlask(item.ItemId);
}
