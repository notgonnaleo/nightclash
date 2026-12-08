using Nightclash.Mod.Game;
using Nightclash.Mod.Models;

namespace Nightclash.Mod.Repositories;

/// <summary>
/// The local player's inventory, hands and pouch, as small read and write operations. Modules put them together
/// (a loadout load, a death drop, a starting kit).
/// Only the local player: the game functions change our own PlayerGameData. Another player's PlayerGameData in our game
/// is a copy their game sends us, and writing it changes nothing on their side.
/// The Get methods only read memory, any thread may call them. The others call game functions: GAME THREAD ONLY (GameThreadService).
/// </summary>
public static class InventoryRepository
{
    public const int HandSlotCount = 6;
    public const int PouchSlotCount = 18;

    /// <summary>
    /// The first bytes of the game's RemoveItem function on 1.03.3. Different bytes = not the exe we know.
    /// </summary>
    static readonly byte[] RemoveItemSignature = [0x48, 0x89, 0x5C, 0x24, 0x18, 0x55, 0x56, 0x57, 0x41, 0x54];

    /// <summary>
    /// The item definition AddItem takes, in uints: only the first one (the item id) is used, the rest stays zero.
    /// </summary>
    const int ItemDefinitionLength = 20;

    /// <summary>
    /// The pouch slots in the game's own numbering (FindFreePouchSlot answers 32 to 49).
    /// </summary>
    const int FirstPouchSlot = 32, PouchSlotsEnd = 50;

    /// <summary>
    /// Throws unless the game functions are where we expect them. Call it before the first change of a batch.
    /// </summary>
    public static void EnsureGameFunctions(nint exeBase)
    {
        for (int index = 0; index < RemoveItemSignature.Length; index++)
            if (GameMemory.Read<byte>(exeBase + Offsets.GameFunctions.RemoveItem + index) != RemoveItemSignature[index])
                throw new InvalidOperationException("RemoveItem signature does not match this game build");
    }

    public static uint GetInventoryCount(nint gameData) =>
        GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.InventoryCount);

    /// <summary>
    /// Every stack in the inventory.
    /// </summary>
    public static List<InventoryItem> GetInventory(nint gameData)
    {
        uint count = GetInventoryCount(gameData);
        if (count > 0x1000 || GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.InventoryCapacity) != 0x180)
            throw new InvalidOperationException("invalid inventory layout");

        nint entries = GameMemory.Read<nint>(gameData + Offsets.PlayerGameData.Inventory);
        var items = new List<InventoryItem>((int)count);
        for (int index = 0; index < count; index++)
        {
            nint entry = entries + index * Offsets.InventoryEntry.Size;
            items.Add(new(
                GameMemory.Read<uint>(entry + Offsets.InventoryEntry.Handle),
                GameMemory.Read<uint>(entry + Offsets.InventoryEntry.ItemId),
                GameMemory.Read<uint>(entry + Offsets.InventoryEntry.Quantity)));
        }
        return items;
    }

    /// <summary>
    /// The weapons in the hands, empty hands left out.
    /// </summary>
    public static List<HandWeapon> GetHandWeapons(nint exeBase, nint gameData)
    {
        var weapons = new List<HandWeapon>();
        for (int handSlot = 0; handSlot < HandSlotCount; handSlot++)
        {
            uint itemId = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.WeaponIds + handSlot * 4);
            if (SavedEquipment.IsEmptyWeapon(itemId))
                continue;

            uint handle = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.WeaponHandles + handSlot * 4);
            nint instance = FindItemInstance(exeBase, handle);
            if (instance == 0)
                throw new InvalidOperationException($"hand slot {handSlot}: weapon instance not found");

            weapons.Add(new(handSlot, itemId, handle,
                GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.WeaponInventoryIndices + handSlot * 4),
                GameMemory.Read<uint>(instance + Offsets.ItemInstance.CustomWeaponRow),
                GameMemory.Read<uint>(instance + Offsets.ItemInstance.Skill),
                GameMemory.Read<uint>(instance + Offsets.ItemInstance.Spell1),
                GameMemory.Read<uint>(instance + Offsets.ItemInstance.Spell2)));
        }
        return weapons;
    }

    /// <summary>
    /// The items in the pouch, in pouch order, empty slots left out.
    /// </summary>
    public static List<PouchItem> GetPouchItems(nint gameData)
    {
        // Free inventory entries all have handle 0, so the same handle shows up many times: the last one wins (only real handles are looked up).
        var inventory = new Dictionary<uint, InventoryItem>();

        foreach (InventoryItem item in GetInventory(gameData))
        {
            inventory[item.Handle] = item;
        }

        var items = new List<PouchItem>();
        for (int pouchSlot = 0; pouchSlot < PouchSlotCount; pouchSlot++)
        {
            nint entry = gameData + Offsets.PlayerGameData.Pouch + pouchSlot * Offsets.PouchEntry.Size;
            uint handle = GameMemory.Read<uint>(entry + Offsets.PouchEntry.Handle);
            uint inventoryIndex = GameMemory.Read<uint>(entry + Offsets.PouchEntry.InventoryIndex);
            if (handle is 0 or uint.MaxValue || inventoryIndex == uint.MaxValue)
                continue;

            if (!inventory.TryGetValue(handle, out InventoryItem item))
                throw new InvalidOperationException($"pouch slot {pouchSlot}: item not in the inventory");

            items.Add(new(pouchSlot, handle, inventoryIndex, item.ItemId, item.Quantity));
        }
        return items;
    }

    /// <summary>
    /// GAME THREAD. Adds a stack and answers its inventory index.
    /// </summary>
    public static unsafe uint AddItem(nint exeBase, nint gameData, uint itemId, uint quantity)
    {
        var addItem = (delegate* unmanaged<nint, uint*, uint, byte, byte, byte, uint>)(exeBase + Offsets.GameFunctions.AddItem);
        uint* itemDefinition = stackalloc uint[ItemDefinitionLength];
        new Span<uint>(itemDefinition, ItemDefinitionLength).Clear();
        itemDefinition[0] = itemId;
        return addItem(gameData + Offsets.PlayerGameData.Equipment, itemDefinition, quantity, 0, 0, 0);
    }

    /// <summary>
    /// GAME THREAD. Takes quantity off the stack; the stack leaves the inventory when it reaches zero.
    /// </summary>
    public static unsafe void RemoveItem(nint exeBase, nint gameData, uint inventoryIndex, uint quantity)
    {
        var removeItem = (delegate* unmanaged<nint, uint, int, byte, int>)(exeBase + Offsets.GameFunctions.RemoveItem);
        removeItem(gameData + Offsets.PlayerGameData.Equipment, inventoryIndex, -(int)quantity, 1);
    }

    /// <summary>
    /// GAME THREAD. Puts the inventory stack in a hand slot and checks the hand now holds it.
    /// </summary>
    public static unsafe void EquipWeapon(nint exeBase, nint gameData, int handSlot, uint inventoryIndex, uint expectedItemId)
    {
        var equipWeapon = (delegate* unmanaged<nint, int, int, byte, ulong>)(exeBase + Offsets.GameFunctions.EquipWeapon);
        equipWeapon(gameData + Offsets.PlayerGameData.Equipment, handSlot, (int)inventoryIndex, 0);

        if (GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.WeaponIds + handSlot * 4) != expectedItemId)
            throw new InvalidOperationException($"hand slot {handSlot}: cannot equip weapon {expectedItemId}");
    }

    /// <summary>
    /// GAME THREAD. Empties a hand slot (the weapon stays in the inventory).
    /// </summary>
    public static unsafe void ClearHand(nint exeBase, nint gameData, int handSlot)
    {
        var equipWeapon = (delegate* unmanaged<nint, int, int, byte, ulong>)(exeBase + Offsets.GameFunctions.EquipWeapon);
        equipWeapon(gameData + Offsets.PlayerGameData.Equipment, handSlot, -1, 0);
    }

    /// <summary>
    /// Writes the rolled extras of the weapon in a hand slot. A freshly added weapon has the defaults.
    /// </summary>
    public static void SetWeaponExtras(nint exeBase, nint gameData, int handSlot, uint customWeaponRow, uint skill, uint spell1, uint spell2)
    {
        uint handle = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.WeaponHandles + handSlot * 4);
        nint instance = FindItemInstance(exeBase, handle);
        if (instance == 0)
            throw new InvalidOperationException($"hand slot {handSlot}: weapon instance not found");

        GameMemory.Write(instance + Offsets.ItemInstance.CustomWeaponRow, customWeaponRow);
        GameMemory.Write(instance + Offsets.ItemInstance.Skill, skill);
        GameMemory.Write(instance + Offsets.ItemInstance.Spell1, spell1);
        GameMemory.Write(instance + Offsets.ItemInstance.Spell2, spell2);
    }

    /// <summary>
    /// GAME THREAD. Puts an inventory stack in the first free pouch slot. Added goods stay invisible until they sit in the pouch.
    /// </summary>
    public static unsafe void PutInPouch(nint exeBase, nint gameData, uint inventoryIndex)
    {
        nint equipment = gameData + Offsets.PlayerGameData.Equipment;
        var findFreePouchSlot = (delegate* unmanaged<nint, int>)(exeBase + Offsets.GameFunctions.FindFreePouchSlot);
        var assignPouchItem = (delegate* unmanaged<nint, int, uint, ulong>)(exeBase + Offsets.GameFunctions.AssignPouchItem);

        int pouchSlot = findFreePouchSlot(equipment);
        if (pouchSlot is < FirstPouchSlot or >= PouchSlotsEnd)
            throw new InvalidOperationException("pouch is full");

        assignPouchItem(equipment, pouchSlot, inventoryIndex);
    }

    /// <summary>
    /// TEMPORARY (seal spells bug): the first 0x80 bytes of each hand weapon's instance, one line per weapon, as u32 values in hex.
    /// </summary>
    public static List<string> DumpHandWeaponInstances(nint exeBase, nint gameData)
    {
        var lines = new List<string>();
        for (int handSlot = 0; handSlot < HandSlotCount; handSlot++)
        {
            uint itemId = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.WeaponIds + handSlot * 4);
            if (SavedEquipment.IsEmptyWeapon(itemId))
                continue;

            uint handle = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.WeaponHandles + handSlot * 4);
            nint instance = FindItemInstance(exeBase, handle);
            var values = new List<string>();
            for (int offset = 0; offset < 0x80 && instance != 0; offset += 4)
            {
                try { values.Add($"[{offset:X2}] {GameMemory.Read<uint>(instance + offset):X8}"); }
                catch (InvalidOperationException) { values.Add($"[{offset:X2}] ????????"); }
            }
            lines.Add($"hand slot {handSlot} item {itemId} handle {handle:X8} instance 0x{instance:X}: {string.Join(" ", values)}");
        }
        return lines;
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
}
