using Nightclash.Mod.Game;
using Nightclash.Mod.Models;

namespace Nightclash.Mod.Repositories;

/// <summary>
/// Reads what the player has equipped (hand weapons and pouch) and replaces it with a saved loadout.
/// Capture only reads memory, so any thread may call it. Restore calls game functions: game thread only (GameThreadService).
/// </summary>
public static class EquipmentRepository
{
    /// <summary>
    /// The first bytes of the game's RemoveItem function on 1.03.3: if they differ, the exe is not the one we know and we call nothing.
    /// </summary>
    static readonly byte[] RemoveItemSignature = [0x48, 0x89, 0x5C, 0x24, 0x18, 0x55, 0x56, 0x57, 0x41, 0x54];

    /// <summary>
    /// The size of the item definition AddItem takes (only the first field, the item id, is used; the rest stays zero).
    /// </summary>
    const int ItemDefinitionSize = 20;

    /// <summary>
    /// The pouch slots in the game's own numbering (FindFreePouchSlot answers 32 to 49).
    /// </summary>
    const int FirstPouchSlot = 32, PouchSlotsEnd = 50;

    public static SavedEquipment Capture(nint exeBase, nint gameData)
    {
        var weapons = new List<SavedWeapon>();
        for (uint handSlot = 0; handSlot < SavedEquipment.HandSlotCount; handSlot++)
        {
            uint itemId = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.WeaponIds + (int)handSlot * 4);
            if (SavedEquipment.IsEmptyWeapon(itemId))
                continue;

            uint handle = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.WeaponHandles + (int)handSlot * 4);
            nint instance = FindItemInstance(exeBase, handle);
            if (instance == 0)
                throw new InvalidOperationException($"hand slot {handSlot}: weapon instance not found");

            weapons.Add(new(handSlot, itemId,
                GameMemory.Read<uint>(instance + Offsets.ItemInstance.CustomWeaponRow),
                GameMemory.Read<uint>(instance + Offsets.ItemInstance.Skill)));
        }

        Dictionary<uint, (uint ItemId, uint Quantity)> inventory = ReadInventory(gameData);
        var quickItems = new List<SavedQuickItem>();
        var seen = new HashSet<uint>();
        for (int pouchSlot = 0; pouchSlot < SavedEquipment.PouchSlotCount; pouchSlot++)
        {
            uint handle = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.Pouch + pouchSlot * Offsets.PouchEntry.Size + Offsets.PouchEntry.Handle);
            if (handle is 0 or uint.MaxValue)
                continue;

            if (!inventory.TryGetValue(handle, out var item))
                throw new InvalidOperationException($"pouch slot {pouchSlot}: item not in the inventory");
            if (item.Quantity > SavedEquipment.MaxQuantity)
                throw new InvalidOperationException($"pouch slot {pouchSlot}: invalid quantity {item.Quantity}");

            // Only goods are saved, never the flask, and each item once.
            if (SavedEquipment.IsGoods(item.ItemId) && item.Quantity > 0 && !SavedEquipment.IsFlask(item.ItemId) && seen.Add(item.ItemId))
                quickItems.Add(new(item.ItemId, item.Quantity));
        }

        var equipment = new SavedEquipment(weapons, quickItems);
        equipment.Validate();
        return equipment;
    }

    /// <summary>
    /// Removes the current hand weapons and saved-kind pouch items, then adds and equips the requested ones.
    /// GAME THREAD ONLY. Everything that can be checked is checked before the first change.
    /// </summary>
    public static unsafe void Restore(nint exeBase, nint gameData, SavedEquipment requested)
    {
        requested.Validate();
        for (int index = 0; index < RemoveItemSignature.Length; index++)
            if (GameMemory.Read<byte>(exeBase + Offsets.GameFunctions.RemoveItem + index) != RemoveItemSignature[index])
                throw new InvalidOperationException("RemoveItem signature does not match this game build");

        SavedEquipment current = Capture(exeBase, gameData);

        // Inventory index -> how many to remove. Sorted so the removals always run in the same order.
        var toRemove = new SortedDictionary<uint, uint>();
        foreach (SavedWeapon weapon in current.Weapons)
            toRemove[GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.WeaponInventoryIndices + (int)weapon.HandSlot * 4)] = 1;

        Dictionary<uint, (uint ItemId, uint Quantity)> inventory = ReadInventory(gameData);
        Dictionary<uint, uint> currentQuickItems = current.QuickItems.ToDictionary(item => item.ItemId, item => item.Quantity);
        int keptPouchSlots = 0;
        for (int pouchSlot = 0; pouchSlot < SavedEquipment.PouchSlotCount; pouchSlot++)
        {
            nint pouchEntry = gameData + Offsets.PlayerGameData.Pouch + pouchSlot * Offsets.PouchEntry.Size;
            uint handle = GameMemory.Read<uint>(pouchEntry + Offsets.PouchEntry.Handle);
            uint inventoryIndex = GameMemory.Read<uint>(pouchEntry + Offsets.PouchEntry.InventoryIndex);
            if (inventoryIndex == uint.MaxValue)
                continue;

            if (inventory.TryGetValue(handle, out var item) && currentQuickItems.TryGetValue(item.ItemId, out uint quantity))
                toRemove[inventoryIndex] = quantity;
            else
                keptPouchSlots++; // the flask and anything a loadout does not save stay where they are
        }

        if (keptPouchSlots + requested.QuickItems.Count > SavedEquipment.PouchSlotCount)
            throw new InvalidOperationException("the saved quick items do not fit in the pouch");
        if (toRemove.Any(pair => pair.Key == uint.MaxValue || pair.Value > SavedEquipment.MaxQuantity))
            throw new InvalidOperationException("invalid inventory removal");

        nint equipment = gameData + Offsets.PlayerGameData.Equipment;
        var removeItem = (delegate* unmanaged<nint, uint, int, byte, int>)(exeBase + Offsets.GameFunctions.RemoveItem);
        var equipWeapon = (delegate* unmanaged<nint, int, int, byte, ulong>)(exeBase + Offsets.GameFunctions.EquipWeapon);
        var addItem = (delegate* unmanaged<nint, uint*, uint, byte, byte, byte, uint>)(exeBase + Offsets.GameFunctions.AddItem);
        var findFreePouchSlot = (delegate* unmanaged<nint, int>)(exeBase + Offsets.GameFunctions.FindFreePouchSlot);
        var assignPouchItem = (delegate* unmanaged<nint, int, uint, ulong>)(exeBase + Offsets.GameFunctions.AssignPouchItem);

        // From here on the inventory changes.
        foreach (var (inventoryIndex, quantity) in toRemove)
            removeItem(equipment, inventoryIndex, -(int)quantity, 1);

        for (int handSlot = 0; handSlot < SavedEquipment.HandSlotCount; handSlot++)
            equipWeapon(equipment, handSlot, -1, 0); // -1 = empty hand

        uint* itemDefinition = stackalloc uint[ItemDefinitionSize];
        foreach (SavedWeapon weapon in requested.Weapons)
        {
            new Span<uint>(itemDefinition, ItemDefinitionSize).Clear();
            itemDefinition[0] = weapon.ItemId;

            uint countBefore = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.InventoryCount);
            uint inventoryIndex = addItem(equipment, itemDefinition, 1, 0, 0, 0);
            if (GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.InventoryCount) <= countBefore)
                throw new InvalidOperationException($"cannot add weapon {weapon.ItemId}");

            equipWeapon(equipment, (int)weapon.HandSlot, (int)inventoryIndex, 0);
            if (GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.WeaponIds + (int)weapon.HandSlot * 4) != weapon.ItemId)
                throw new InvalidOperationException($"cannot equip weapon {weapon.ItemId}");

            // The new weapon got the default extras: write back the custom row and skill it was saved with.
            uint handle = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.WeaponHandles + (int)weapon.HandSlot * 4);
            nint instance = FindItemInstance(exeBase, handle);
            if (instance == 0)
                throw new InvalidOperationException($"weapon {weapon.ItemId}: instance not found");

            GameMemory.Write(instance + Offsets.ItemInstance.CustomWeaponRow, weapon.CustomWeaponRow);
            GameMemory.Write(instance + Offsets.ItemInstance.Skill, weapon.Skill);
        }

        foreach (SavedQuickItem item in requested.QuickItems)
        {
            new Span<uint>(itemDefinition, ItemDefinitionSize).Clear();
            itemDefinition[0] = item.ItemId;
            uint inventoryIndex = addItem(equipment, itemDefinition, item.Quantity, 0, 0, 0);

            // Added goods stay invisible until they sit in a pouch slot.
            int pouchSlot = findFreePouchSlot(equipment);
            if (pouchSlot is < FirstPouchSlot or >= PouchSlotsEnd)
                throw new InvalidOperationException("pouch is full");
            assignPouchItem(equipment, pouchSlot, inventoryIndex);
        }
    }

    /// <summary>
    /// The ItemManager instance with this handle, or 0. Instances can be freed while we scan, so a failed read just skips one.
    /// </summary>
    static nint FindItemInstance(nint exeBase, uint handle)
    {
        nint itemManager = GameMemory.Read<nint>(exeBase + Offsets.Executable.ItemManager);
        for (int offset = Offsets.ItemManager.FirstInstance; offset < Offsets.ItemManager.InstancesEnd; offset += 8)
        {
            nint instance = GameMemory.Read<nint>(itemManager + offset);
            if (instance == 0)
                continue;

            try
            {
                if (GameMemory.Read<uint>(instance + Offsets.ItemInstance.Handle) == handle)
                    return instance;
            }
            catch (InvalidOperationException) { }
        }
        return 0;
    }

    /// <summary>
    /// The inventory by item handle: (item id, quantity).
    /// </summary>
    static Dictionary<uint, (uint ItemId, uint Quantity)> ReadInventory(nint gameData)
    {
        uint count = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.InventoryCount);
        if (count > 0x1000 || GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.InventoryCapacity) != 0x180)
            throw new InvalidOperationException("invalid inventory layout");

        nint entries = GameMemory.Read<nint>(gameData + Offsets.PlayerGameData.Inventory);
        var inventory = new Dictionary<uint, (uint, uint)>();
        for (int index = 0; index < count; index++)
        {
            nint entry = entries + index * Offsets.InventoryEntry.Size;
            inventory[GameMemory.Read<uint>(entry + Offsets.InventoryEntry.Handle)] =
                (GameMemory.Read<uint>(entry + Offsets.InventoryEntry.ItemId), GameMemory.Read<uint>(entry + Offsets.InventoryEntry.Quantity));
        }
        return inventory;
    }
}
