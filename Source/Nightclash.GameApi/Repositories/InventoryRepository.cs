using System.Numerics;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// What the player carries, in their hands and in their quick-item slots: read it, and change it in small steps that the
/// mod puts together (a loadout load, a drop on death, a starting loadout).
/// Changes only last on this game's own player (slot 0): the other players' items here are a copy their game sends us.
/// Get reads, any thread. Methods marked GAME THREAD call the game's own item functions: run them through GameThread.
/// Nothing here throws: a change that did not happen answers false or null.
/// </summary>
public static class InventoryRepository
{
    /// <summary>
    /// True when the game's item functions are the ones we know (game 1.03.3). A patched game moves them, and calling one at
    /// the old place would crash the game, so every method that calls them checks this first and does nothing when false.
    /// The answer is the same for the whole game session: if the first change of a batch worked, the rest will not stop on this.
    /// </summary>
    private static bool HasKnownGameFunctions()
    {
        byte[] RemoveItemSignature = [0x48, 0x89, 0x5C, 0x24, 0x18, 0x55, 0x56, 0x57, 0x41, 0x54];
        for (int index = 0; index < RemoveItemSignature.Length; index++)
        {
            if (GameMemory.Read<byte>(GameMemory.ExeBase + Offsets.GameFunctions.RemoveItem + index) != RemoveItemSignature[index])
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// The player's own item data, or 0 while it is not loaded.
    /// </summary>
    private static nint GetGameData(Player player) =>
        GameMemory.Read<nint>(player.Address + Offsets.Player.GameData);

    private static uint GetInventoryCount(nint gameData) =>
        GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.InventoryCount);

    /// <summary>
    /// The stack on one line of the item list, or null when that line is empty.
    /// </summary>
    private static InventoryItem? GetItem(nint gameData, uint inventoryIndex)
    {
        nint entries = GameMemory.Read<nint>(gameData + Offsets.PlayerGameData.Inventory);
        nint entry = entries + (nint)inventoryIndex * Offsets.InventoryEntry.Size;
        uint handle = GameMemory.Read<uint>(entry + Offsets.InventoryEntry.Handle);
        if (handle == 0)
        {
            return null; // an empty line of the list
        }

        return new InventoryItem
        {
            Handle = handle,
            ItemId = GameMemory.Read<uint>(entry + Offsets.InventoryEntry.ItemId),
            Quantity = GameMemory.Read<uint>(entry + Offsets.InventoryEntry.Quantity),
            InventoryIndex = inventoryIndex,
        };
    }

    /// <summary>
    /// Everything the player carries, what is in their hands and what is in their quick-item slots. Null while the player's
    /// data is not loaded, or when it reads as something half-changed (an item moving right now): ask again next tick.
    /// Works while the player is dying too, which the drop on death needs.
    /// </summary>
    public static Inventory? GetPlayerInventory(Player player)
    {
        nint gameData = GetGameData(player);
        if (gameData == 0)
        {
            return null;
        }

        // The game's item list always has room for 384 stacks: anything else means this is not a real item list.
        // That check is also why this works on a dying player, when the usual "is the character still loaded" check fails.
        uint count = GetInventoryCount(gameData);
        if (count > 0x1000 || GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.InventoryCapacity) != 0x180)
        {
            return null;
        }

        List<InventoryItem> items = GetItems(gameData, count);
        List<Weapon>? weapons = GetWeapons(gameData);
        List<PouchItem>? pouchItems = GetPouchItems(gameData, items);
        if (weapons is null || pouchItems is null)
        {
            return null;
        }

        return new Inventory { Items = items, Weapons = weapons, PouchItems = pouchItems };
    }

    /// <summary>
    /// Every stack in the item list. Empty lines of the list are left out.
    /// </summary>
    private static List<InventoryItem> GetItems(nint gameData, uint count)
    {
        var items = new List<InventoryItem>();
        for (uint index = 0; index < count; index++)
        {
            InventoryItem? item = GetItem(gameData, index);
            if (item is not null)
            {
                items.Add(item);
            }
        }
        return items;
    }

    /// <summary>
    /// The weapons in the six hand slots, empty hands left out. Null when a weapon's extras cannot be found (it is moving).
    /// </summary>
    private static List<Weapon>? GetWeapons(nint gameData)
    {
        const int HandSlotCount = 6;
        var weapons = new List<Weapon>();
        for (int handSlot = 0; handSlot < HandSlotCount; handSlot++)
        {
            uint itemId = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.WeaponIds + handSlot * 4);
            // An empty hand holds "Unarmed" (110000), or 0 / uint.MaxValue for nothing at all.
            if (itemId is 0 or 110000 or uint.MaxValue)
            {
                continue;
            }

            // The rolled extras (skill, spells, variant) are kept with the weapon itself, found by its Handle.
            uint handle = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.WeaponHandles + handSlot * 4);
            nint instance = FindItemInstance(handle);
            if (instance == 0)
            {
                return null;
            }

            weapons.Add(new Weapon
            {
                HandSlot = handSlot,
                ItemId = itemId,
                Handle = handle,
                Quantity = 1,
                InventoryIndex = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.WeaponInventoryIndices + handSlot * 4),
                CustomWeaponRow = GameMemory.Read<uint>(instance + Offsets.ItemInstance.CustomWeaponRow),
                Skill = GameMemory.Read<uint>(instance + Offsets.ItemInstance.Skill),
                Spell1 = GameMemory.Read<uint>(instance + Offsets.ItemInstance.Spell1),
                Spell2 = GameMemory.Read<uint>(instance + Offsets.ItemInstance.Spell2),
            });
        }
        return weapons;
    }

    /// <summary>
    /// The items in the 18 quick-item slots, in slot order, empty slots left out. Null when a slot points at a stack that is
    /// not in the item list (it is moving).
    /// </summary>
    private static List<PouchItem>? GetPouchItems(nint gameData, List<InventoryItem> items)
    {
        // A quick-item slot only says which stack it holds (by Handle); the item and how many come from the item list.
        var stacks = new Dictionary<uint, InventoryItem>();
        foreach (InventoryItem item in items)
        {
            stacks[item.Handle] = item;
        }

        const int PouchSlotCount = 18;
        var pouchItems = new List<PouchItem>();
        for (int pouchSlot = 0; pouchSlot < PouchSlotCount; pouchSlot++)
        {
            nint entry = gameData + Offsets.PlayerGameData.Pouch + pouchSlot * Offsets.PouchEntry.Size;
            uint handle = GameMemory.Read<uint>(entry + Offsets.PouchEntry.Handle);
            uint inventoryIndex = GameMemory.Read<uint>(entry + Offsets.PouchEntry.InventoryIndex);
            if (handle is 0 or uint.MaxValue || inventoryIndex == uint.MaxValue)
            {
                continue; // an empty slot
            }

            if (!stacks.TryGetValue(handle, out InventoryItem? stack))
            {
                return null;
            }

            pouchItems.Add(new PouchItem
            {
                PouchSlot = pouchSlot,
                ItemId = stack.ItemId,
                Quantity = stack.Quantity,
                Handle = handle,
                InventoryIndex = inventoryIndex,
            });
        }
        return pouchItems;
    }

    /// <summary>
    /// GAME THREAD. Gives the player an item, like picking it up. Answers the stack it went to (a new one, or the stack of
    /// the same item they already had), or null when it did not happen. Consumables stay hidden until they sit in a
    /// quick-item slot (AddPouchItem); a weapon stays in the bag until it is equipped (EquipWeapon).
    /// The game's answer is only where the stack is (InventoryIndex): the answered item has Handle 0 and Quantity = what was
    /// given. Read the inventory again for the real stack.
    /// </summary>
    public static unsafe InventoryItem? AddItem(Player player, uint itemId, uint quantity)
    {
        const int ItemDefinitionLength = 20;
        nint gameData = GetGameData(player);
        if (gameData == 0 || !HasKnownGameFunctions())
        {
            return null;
        }

        // The game's function takes an item "form": only the first field (the item id) is filled, the rest stays zero.
        var addItem = (delegate* unmanaged<nint, uint*, uint, byte, byte, byte, uint>)(GameMemory.ExeBase + Offsets.GameFunctions.AddItem);
        uint* itemDefinition = stackalloc uint[ItemDefinitionLength];
        new Span<uint>(itemDefinition, ItemDefinitionLength).Clear();
        itemDefinition[0] = itemId;
        uint countBefore = GetInventoryCount(gameData);
        uint inventoryIndex = addItem(gameData + Offsets.PlayerGameData.Equipment, itemDefinition, quantity, 0, 0, 0);

        // The answer is the game's own inventory index, not a line of the item list we read (MEMORY_MAP §29: index 0x3D9
        // with 609 lines), so it cannot be checked there. A weapon never stacks: a new one adds a line to the list. A
        // consumable may go to a stack the player already has and add no line, so it is not checked.
        bool isWeapon = itemId >> 28 == 0;
        if (isWeapon && GetInventoryCount(gameData) <= countBefore)
        {
            return null;
        }

        return new InventoryItem { ItemId = itemId, Quantity = quantity, InventoryIndex = inventoryIndex };
    }

    /// <summary>
    /// GAME THREAD. Takes some of a stack away, like using or dropping it; the stack is gone when it reaches zero.
    /// False when it did not happen.
    /// </summary>
    public static unsafe bool RemoveItem(Player player, InventoryItem item, uint quantity)
    {
        nint gameData = GetGameData(player);
        if (gameData == 0 || !HasKnownGameFunctions())
        {
            return false;
        }

        var removeItem = (delegate* unmanaged<nint, uint, int, byte, int>)(GameMemory.ExeBase + Offsets.GameFunctions.RemoveItem);
        removeItem(gameData + Offsets.PlayerGameData.Equipment, item.InventoryIndex, -(int)quantity, 1);
        return true;
    }

    /// <summary>
    /// GAME THREAD. Puts a weapon from the bag in a hand slot (0 to 5, see Weapon.HandSlot). False when the hand does not
    /// hold it afterwards.
    /// </summary>
    public static unsafe bool EquipWeapon(Player player, InventoryItem weapon, int handSlot)
    {
        nint gameData = GetGameData(player);
        if (gameData == 0 || !HasKnownGameFunctions())
        {
            return false;
        }

        var equipWeapon = (delegate* unmanaged<nint, int, int, byte, ulong>)(GameMemory.ExeBase + Offsets.GameFunctions.EquipWeapon);
        equipWeapon(gameData + Offsets.PlayerGameData.Equipment, handSlot, (int)weapon.InventoryIndex, 0);

        return GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.WeaponIds + handSlot * 4) == weapon.ItemId;
    }

    /// <summary>
    /// GAME THREAD. Empties a hand slot, as unequipping in the game's menu does; the weapon goes back to the bag. The hand holds the
    /// game's "Unarmed" weapon then, which punches need to do damage. False when it did not happen.
    /// </summary>
    public static unsafe bool ClearHand(Player player, int handSlot)
    {
        const uint Unarmed = 110000;
        nint gameData = GetGameData(player);
        if (gameData == 0 || !HasKnownGameFunctions())
        {
            return false;
        }

        var clearHand = (delegate* unmanaged<nint, int, byte, void>)(GameMemory.ExeBase + Offsets.GameFunctions.ClearHand);
        clearHand(gameData + Offsets.PlayerGameData.Equipment, handSlot, 1);
        return GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.WeaponIds + handSlot * 4) == Unarmed;
    }

    /// <summary>
    /// Gives the weapon in a hand slot its rolled extras: the variant, the skill and, for a seal or staff, the two spells
    /// (uint.MaxValue = the weapon's normal one). A weapon just added has the normal ones. False when that hand is empty.
    /// Any thread.
    /// </summary>
    public static bool UpdateWeaponExtras(Player player, int handSlot, uint customWeaponRow, uint skill, uint spell1, uint spell2)
    {
        nint gameData = GetGameData(player);
        if (gameData == 0)
        {
            return false;
        }

        uint handle = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.WeaponHandles + handSlot * 4);
        nint instance = FindItemInstance(handle);
        if (instance == 0)
        {
            return false;
        }

        GameMemory.Write(instance + Offsets.ItemInstance.CustomWeaponRow, customWeaponRow);
        GameMemory.Write(instance + Offsets.ItemInstance.Skill, skill);
        GameMemory.Write(instance + Offsets.ItemInstance.Spell1, spell1);
        GameMemory.Write(instance + Offsets.ItemInstance.Spell2, spell2);
        return true;
    }

    /// <summary>
    /// GAME THREAD. Puts a stack in the first free quick-item slot and answers which one (0 to 17). Null when the slots are
    /// full or it did not happen. Call it again to put the same stack in a second slot.
    /// </summary>
    public static unsafe int? AddPouchItem(Player player, InventoryItem item)
    {
        nint gameData = GetGameData(player);
        if (gameData == 0 || !HasKnownGameFunctions())
        {
            return null;
        }

        const int FirstPouchSlot = 32, PouchSlotsEnd = 50;
        nint equipment = gameData + Offsets.PlayerGameData.Equipment;
        var findFreePouchSlot = (delegate* unmanaged<nint, int>)(GameMemory.ExeBase + Offsets.GameFunctions.FindFreePouchSlot);
        var assignPouchItem = (delegate* unmanaged<nint, int, uint, ulong>)(GameMemory.ExeBase + Offsets.GameFunctions.AssignPouchItem);

        // The game numbers the quick-item slots 32 to 49 here, not 0 to 17.
        int pouchSlot = findFreePouchSlot(equipment);
        if (pouchSlot is < FirstPouchSlot or >= PouchSlotsEnd)
        {
            return null;
        }

        assignPouchItem(equipment, pouchSlot, item.InventoryIndex);
        return pouchSlot - FirstPouchSlot;
    }

    /// <summary>
    /// Where the game keeps the weapon with this Handle and its rolled extras, or 0 when it is not found. The game can throw
    /// one away while we look, so one that fails to read is just skipped.
    /// </summary>
    private static nint FindItemInstance(uint handle)
    {
        nint itemManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.ItemManager);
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
    /// GAME THREAD. Drops the items on the ground where the player is, with the game's own drop function, also when their body is
    /// dead; anyone picks them up (MEMORY_MAP §24). Null when the game's item manager is not there.
    /// </summary>
    public static unsafe DroppedItems? DropItems(Player player, IReadOnlyList<(uint ItemId, ushort Count)> items)
    {
        nint mapItemManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.MapItemManager);
        if (mapItemManager == 0)
            return null;

        var getMap = (delegate* unmanaged<nint, uint*, uint*>)(GameMemory.ExeBase + Offsets.GameFunctions.CharacterMapId);
        var getPosition = (delegate* unmanaged<nint, float*, float*>)(GameMemory.ExeBase + Offsets.GameFunctions.CharacterBlockPosition);
        var makeEntry = (delegate* unmanaged<byte*, uint*, ushort, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.ItemDropEntry);
        var drop = (delegate* unmanaged<nint, ulong*, float*, uint*, float, ulong>)(GameMemory.ExeBase + Offsets.GameFunctions.ItemDrop);

        uint mapOut = 0;
        float* positionOut = stackalloc float[3];
        uint map = *getMap(player.Address, &mapOut);
        float* position = getPosition(player.Address, positionOut);
        float* place = stackalloc float[3] { position[0], position[1], position[2] };

        byte* entries = stackalloc byte[items.Count * Offsets.ItemDropEntry.Size];
        new Span<byte>(entries, items.Count * Offsets.ItemDropEntry.Size).Clear();
        for (int index = 0; index < items.Count; index++)
        {
            uint id = items[index].ItemId;
            makeEntry(entries + index * Offsets.ItemDropEntry.Size, &id, items[index].Count);
        }

        // Vector header: [0] unused, [1] begin, [2] end, [3] capacity end. The function does not take ownership.
        ulong begin = (ulong)entries, end = begin + (ulong)(items.Count * Offsets.ItemDropEntry.Size);
        ulong* vector = stackalloc ulong[4] { 0, begin, end, end };
        ulong answer = drop(mapItemManager, vector, place, &map, 0f);
        return new DroppedItems { MapId = map, Position = new Vector3(place[0], place[1], place[2]), GameAnswer = answer };
    }
}
