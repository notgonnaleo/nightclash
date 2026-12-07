using Tomlyn;
using Tomlyn.Model;
using Tomlyn.Serialization;
using System.Diagnostics;
using Nightclash.Mod.Globals;
using Nightclash.Mod.Utils;

namespace Nightclash.Mod.Systems;
public class LoadoutSystem
{
    // Flags shared with the Sparring Grounds dialogue. FirstSaveRequestFlag, FirstLoadRequestFlag, and FirstOccupiedSlotFlag each use ten consecutive flags.
    private const uint FirstSaveRequestFlag = 10007800, FirstLoadRequestFlag = 10007810, FirstOccupiedSlotFlag = 10007820;
    private const uint MenuReadyFlag = 10007830, RequestSucceededFlag = 10007831, RequestFailedFlag = 10007832, MenuRefreshRequestedFlag = 10007834;
    private readonly string loadoutFilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NightreignPvP", "loadouts.toml");
    private SavedEquipment?[]? loadoutSlots;
    private nint roundtableWorldAddress;
    private bool menuFlagsPublished;
    private PendingLoad? pendingLoad;

    private const int LoadQueued = 0, LoadRunning = 1, LoadSucceeded = 2, LoadFailed = 3, LoadCancelled = 4;

    private sealed class PendingLoad
    {
        // The polling thread and the game-thread callback share this status.
        public int Status;
        public readonly long QueuedAtTimestamp = Stopwatch.GetTimestamp();
    }

    // The game renders the Sparring Grounds menu. tools/loadouts/patch_talk.py generates its dialogue script.
    // This update sends slot occupancy and availability through event flags and reads back the selected action.
    public void Update()
    {
        // Pump the game thread to execute any queued loadout jobs.
        GameThread.UpdateThreadExecutionBreakpoints();


        if (!GameUtils.IsPlayerInRoundTable())
        {
            // Cancel any load that has not started before clearing the menu flags.
            if (pendingLoad is not null && Interlocked.CompareExchange(ref pendingLoad.Status, LoadCancelled, LoadQueued) == LoadQueued)
                GameThread.CancelQueued();
            bool wasInRoundtable = roundtableWorldAddress != 0;
            roundtableWorldAddress = 0;
            menuFlagsPublished = false;
            if (!wasInRoundtable || GameGlobals.CurrentWorldAddress == 0) return;
            try
            {
                EventFlags.Set(GameGlobals.BaseAddress, MenuReadyFlag, false);
                for (uint flagNumber = FirstSaveRequestFlag; flagNumber < FirstOccupiedSlotFlag; flagNumber++) EventFlags.Set(GameGlobals.BaseAddress, flagNumber, false);
            }
            catch (InvalidOperationException) { }
            return;
        }

        // Clear stale requests when entering a different Roundtable world.
        nint worldAddress = GameGlobals.CurrentWorldAddress;
       
        if (worldAddress != roundtableWorldAddress)
        {
            for (uint flagNumber = FirstSaveRequestFlag; flagNumber < FirstOccupiedSlotFlag; flagNumber++) EventFlags.Set(GameGlobals.BaseAddress, flagNumber, false);
            for (uint flagNumber = MenuReadyFlag; flagNumber <= MenuRefreshRequestedFlag; flagNumber++) EventFlags.Set(GameGlobals.BaseAddress, flagNumber, false);
            roundtableWorldAddress = worldAddress;
            menuFlagsPublished = false;
            Log.Info("Saved loadouts: Roundtable session detected.");
        }
        if (loadoutSlots is null)
        {
            try { loadoutSlots = ReadLoadoutsFromFile(); }
            catch
            {
                EventFlags.Set(GameGlobals.BaseAddress, MenuReadyFlag, false);
                throw;
            }
        }
        // Menu display. The dialogue uses these flags to show Save and Load and label each slot.
        if (!menuFlagsPublished || EventFlags.Get(GameGlobals.BaseAddress, MenuRefreshRequestedFlag))
        {
            for (int slotIndex = 0; slotIndex < 10; slotIndex++) EventFlags.Set(GameGlobals.BaseAddress, FirstOccupiedSlotFlag + (uint)slotIndex, loadoutSlots[slotIndex] is not null);
            EventFlags.Set(GameGlobals.BaseAddress, MenuRefreshRequestedFlag, false);
            EventFlags.Set(GameGlobals.BaseAddress, MenuReadyFlag, true);
            menuFlagsPublished = true;
        }
        // Menu feedback. The dialogue waits for success, failure, or its own timeout.
        if (pendingLoad is not null)
        {
            int loadStatus = Volatile.Read(ref pendingLoad.Status);
            if (loadStatus == LoadQueued && Stopwatch.GetElapsedTime(pendingLoad.QueuedAtTimestamp) > TimeSpan.FromSeconds(12))
            {
                if (Interlocked.CompareExchange(ref pendingLoad.Status, LoadCancelled, LoadQueued) == LoadQueued)
                {
                    GameThread.CancelQueued();
                    loadStatus = LoadCancelled;
                }
                else loadStatus = Volatile.Read(ref pendingLoad.Status);
            }
            if (loadStatus >= LoadSucceeded)
            {
                EventFlags.Set(GameGlobals.BaseAddress, loadStatus == LoadSucceeded ? RequestSucceededFlag : RequestFailedFlag, true);
                pendingLoad = null;
            }
        }
        // Consume one menu request per update. Inventory changes run on the game thread.
        for (uint flagNumber = FirstSaveRequestFlag; flagNumber < FirstOccupiedSlotFlag; flagNumber++)
        {
            if (!EventFlags.Get(GameGlobals.BaseAddress, flagNumber)) continue;
            EventFlags.Set(GameGlobals.BaseAddress, flagNumber, false);
            try
            {
                if (pendingLoad is not null) throw new InvalidOperationException("A load is already in progress.");
                bool isSaveRequest = flagNumber < FirstLoadRequestFlag;
                int slotIndex = (int)(flagNumber - (isSaveRequest ? FirstSaveRequestFlag : FirstLoadRequestFlag));
                nint playerGameDataAddress = GameUtils.FindLocalPlayerGameDataAddress(GameGlobals.BaseAddress);
                if (isSaveRequest)
                {
                    WriteLoadoutSlotToFile(loadoutSlots, slotIndex, CaptureEquippedLoadout(GameGlobals.BaseAddress, playerGameDataAddress));
                    menuFlagsPublished = false;
                    Log.Info($"Saved loadouts: saved slot {slotIndex + 1}.");
                    EventFlags.Set(GameGlobals.BaseAddress, RequestSucceededFlag, true);
                }
                else
                {
                    var requestedEquipment = loadoutSlots[slotIndex] ?? throw new InvalidOperationException("Loadout slot is empty.");
                    foreach (var weapon in requestedEquipment.Weapons)
                        if (!GameUtils.HasParameterRow(GameGlobals.BaseAddress, 0, weapon.ItemIdentifier) &&
                            !GameUtils.HasParameterRow(GameGlobals.BaseAddress, 0x9e, weapon.ItemIdentifier))
                            throw new InvalidOperationException("A saved weapon is unavailable in this game build.");
                    var loadRequest = new PendingLoad();
                    pendingLoad = loadRequest;
                    GameThread.Enqueue(() => ApplyLoadOnGameThread(loadRequest, worldAddress, playerGameDataAddress, requestedEquipment));
                }
            }
            catch (Exception error)
            {
                Log.Error($"Saved loadout request failed: {error}");
                EventFlags.Set(GameGlobals.BaseAddress, RequestFailedFlag, true);
            }
            break;
        }
    }

    private void ApplyLoadOnGameThread(PendingLoad loadRequest, nint worldAddress, nint playerGameDataAddress, SavedEquipment requestedEquipment)
    {
        if (Interlocked.CompareExchange(ref loadRequest.Status, LoadRunning, LoadQueued) != LoadQueued) return;
        try
        {
            // The callback can run after the player has changed areas.
            if (!GameUtils.IsPlayerInRoundTable() ||
                !EventFlags.TryRead(GameGlobals.BaseAddress + 0x3c0f0a8, out nint currentWorldAddress) ||
                currentWorldAddress != worldAddress || GameUtils.FindLocalPlayerGameDataAddress(GameGlobals.BaseAddress) != playerGameDataAddress)
                throw new InvalidOperationException("Player left the Roundtable.");
            var previousEquipment = CaptureEquippedLoadout(GameGlobals.BaseAddress, playerGameDataAddress);
            try
            {
                RestoreEquippedLoadout(GameGlobals.BaseAddress, playerGameDataAddress, requestedEquipment);
                var restoredEquipment = CaptureEquippedLoadout(GameGlobals.BaseAddress, playerGameDataAddress);
                if (!restoredEquipment.Weapons.OrderBy(weapon => weapon.WeaponSlotIndex).SequenceEqual(requestedEquipment.Weapons.OrderBy(weapon => weapon.WeaponSlotIndex)) ||
                    !restoredEquipment.QuickItems.SequenceEqual(requestedEquipment.QuickItems))
                    throw new InvalidOperationException("Restored equipment differs from the saved loadout.");
            }
            catch
            {
                try { RestoreEquippedLoadout(GameGlobals.BaseAddress, playerGameDataAddress, previousEquipment); }
                catch (Exception rollback) { Log.Error($"Loadout rollback failed: {rollback}"); }
                throw;
            }
            Volatile.Write(ref loadRequest.Status, LoadSucceeded);
            Log.Info("Saved loadouts: load completed.");
        }
        catch (Exception error)
        {
            Log.Error($"Loadout restore failed: {error}");
            Volatile.Write(ref loadRequest.Status, LoadFailed);
        }
    }

    private static T ReadMemory<T>(nint address) where T : unmanaged => EventFlags.Read<T>(address);

    // Read the equipped weapon instances and the quick items in pouch order.
    private static SavedEquipment CaptureEquippedLoadout(nint gameExecutableAddress, nint playerGameDataAddress)
    {
        var weapons = new List<SavedWeapon>();
        nint itemManagerAddress = ReadMemory<nint>(gameExecutableAddress + 0x3c131c8);
        for (uint weaponSlotIndex = 0; weaponSlotIndex < 6; weaponSlotIndex++)
        {
            uint weaponIdentifier = ReadMemory<uint>(playerGameDataAddress + 0x30c + (int)weaponSlotIndex * 4);
            if (weaponIdentifier is 0 or 110000 or uint.MaxValue) continue;
            uint itemHandle = ReadMemory<uint>(playerGameDataAddress + 0x28c + (int)weaponSlotIndex * 4);
            uint customWeaponRow = uint.MaxValue, skillIdentifier = uint.MaxValue;
            bool foundWeaponInstance = false;
            for (int itemPointerOffset = 8; itemPointerOffset < 0x19020; itemPointerOffset += 8)
            {
                nint weaponInstanceAddress = ReadMemory<nint>(itemManagerAddress + itemPointerOffset);
                if (weaponInstanceAddress == 0) continue;
                try
                {
                    if (ReadMemory<uint>(weaponInstanceAddress + 8) != itemHandle) continue;
                    customWeaponRow = ReadMemory<uint>(weaponInstanceAddress + 0x18);
                    skillIdentifier = ReadMemory<uint>(weaponInstanceAddress + 0x1c);
                    foundWeaponInstance = true;
                    break;
                }
                catch (InvalidOperationException) { }
            }
            if (!foundWeaponInstance) throw new InvalidOperationException("Equipped weapon instance unavailable.");
            weapons.Add(new(weaponSlotIndex, weaponIdentifier, customWeaponRow, skillIdentifier));
        }
        uint inventoryEntryCount = ReadMemory<uint>(playerGameDataAddress + 0x3b8);
        if (inventoryEntryCount > 0x1000 || ReadMemory<uint>(playerGameDataAddress + 0x3bc) != 0x180)
            throw new InvalidOperationException("Invalid inventory size.");
        nint inventoryAddress = ReadMemory<nint>(playerGameDataAddress + 0x3d0);
        var inventoryByHandle = new Dictionary<uint, (uint ItemIdentifier, uint Quantity)>();
        for (int inventoryEntryIndex = 0; inventoryEntryIndex < inventoryEntryCount; inventoryEntryIndex++)
        {
            nint inventoryEntryAddress = inventoryAddress + inventoryEntryIndex * 0x14;
            inventoryByHandle[ReadMemory<uint>(inventoryEntryAddress)] = (ReadMemory<uint>(inventoryEntryAddress + 4), ReadMemory<uint>(inventoryEntryAddress + 8));
        }
        var quickItems = new List<SavedQuickItem>();
        var capturedItemIdentifiers = new HashSet<uint>();
        for (int pouchSlotIndex = 0; pouchSlotIndex < 18; pouchSlotIndex++)
        {
            uint itemHandle = ReadMemory<uint>(playerGameDataAddress + 0x428 + pouchSlotIndex * 8);
            if (itemHandle is 0 or uint.MaxValue) continue;
            if (!inventoryByHandle.TryGetValue(itemHandle, out var inventoryItem)) throw new InvalidOperationException("Pouch item unavailable.");
            uint itemRowNumber = inventoryItem.ItemIdentifier & 0x0fffffff;
            if (inventoryItem.Quantity > 999) throw new InvalidOperationException("Invalid item quantity.");
            if (inventoryItem.ItemIdentifier >> 28 == 4 && inventoryItem.Quantity > 0 && itemRowNumber is not (>= 1000 and <= 1025) && capturedItemIdentifiers.Add(inventoryItem.ItemIdentifier))
                quickItems.Add(new(inventoryItem.ItemIdentifier, inventoryItem.Quantity));
        }
        var equipment = new SavedEquipment(weapons, quickItems);
        equipment.ValidateEquipment();
        return equipment;
    }

    // Replace the loadout on the game thread. The starting flask stays in the pouch.
    private static unsafe void RestoreEquippedLoadout(nint gameExecutableAddress, nint playerGameDataAddress, SavedEquipment requestedEquipment)
    {
        requestedEquipment.ValidateEquipment();
        byte[] expectedRemoveItemBytes = [0x48, 0x89, 0x5c, 0x24, 0x18, 0x55, 0x56, 0x57, 0x41, 0x54];
        for (int byteIndex = 0; byteIndex < expectedRemoveItemBytes.Length; byteIndex++)
            if (ReadMemory<byte>(gameExecutableAddress + 0x1f3e90 + byteIndex) != expectedRemoveItemBytes[byteIndex])
                throw new InvalidOperationException("Item removal signature does not match this game build.");
        var previousEquipment = CaptureEquippedLoadout(gameExecutableAddress, playerGameDataAddress);
        var quantitiesToRemove = new SortedDictionary<uint, uint>();
        foreach (var weapon in previousEquipment.Weapons)
            quantitiesToRemove[ReadMemory<uint>(playerGameDataAddress + 0x1e0 + (int)weapon.WeaponSlotIndex * 4)] = 1;
        uint inventoryEntryCount = ReadMemory<uint>(playerGameDataAddress + 0x3b8);
        nint inventoryAddress = ReadMemory<nint>(playerGameDataAddress + 0x3d0);
        var itemIdentifiersByHandle = new Dictionary<uint, uint>();
        for (int inventoryEntryIndex = 0; inventoryEntryIndex < inventoryEntryCount; inventoryEntryIndex++)
        {
            nint inventoryEntryAddress = inventoryAddress + inventoryEntryIndex * 0x14;
            itemIdentifiersByHandle[ReadMemory<uint>(inventoryEntryAddress)] = ReadMemory<uint>(inventoryEntryAddress + 4);
        }
        var quickItemQuantitiesByIdentifier = previousEquipment.QuickItems.ToDictionary(g => g.ItemIdentifier, g => g.Quantity);
        int retainedPouchSlots = 0;
        for (int pouchSlotIndex = 0; pouchSlotIndex < 18; pouchSlotIndex++)
        {
            nint pouchEntryAddress = playerGameDataAddress + 0x428 + pouchSlotIndex * 8;
            uint itemHandle = ReadMemory<uint>(pouchEntryAddress), inventoryIndex = ReadMemory<uint>(pouchEntryAddress + 4);
            if (inventoryIndex != uint.MaxValue && itemIdentifiersByHandle.TryGetValue(itemHandle, out uint itemIdentifier) && quickItemQuantitiesByIdentifier.TryGetValue(itemIdentifier, out uint quantity))
                quantitiesToRemove[inventoryIndex] = quantity;
            else if (inventoryIndex != uint.MaxValue)
                retainedPouchSlots++;
        }
        if (retainedPouchSlots + requestedEquipment.QuickItems.Count > 18)
            throw new InvalidOperationException("The saved quick items do not fit in the pouch.");
        if (quantitiesToRemove.Any(pair => pair.Key == uint.MaxValue || pair.Value > 999))
            throw new InvalidOperationException("Invalid inventory removal.");
        nint equipmentAddress = playerGameDataAddress + 0x1d8;
        var removeInventoryItem = (delegate* unmanaged<nint, uint, int, byte, int>)(gameExecutableAddress + 0x1f3e90);
        var equipWeapon = (delegate* unmanaged<nint, int, int, byte, ulong>)(gameExecutableAddress + 0x1f3430);
        var addInventoryItem = (delegate* unmanaged<nint, uint*, uint, byte, byte, byte, uint>)(gameExecutableAddress + 0x1f05f0);
        var findFreePouchSlot = (delegate* unmanaged<nint, int>)(gameExecutableAddress + 0x1f2540);
        var assignPouchItem = (delegate* unmanaged<nint, int, uint, ulong>)(gameExecutableAddress + 0x1f3960);
        // Inventory mutation starts here, after the signature and pouch capacity checks.
        foreach (var pair in quantitiesToRemove) removeInventoryItem(equipmentAddress, pair.Key, -(int)pair.Value, 1);
        for (int weaponSlotIndex = 0; weaponSlotIndex < 6; weaponSlotIndex++)
            equipWeapon(equipmentAddress, weaponSlotIndex, -1, 0);
        uint* itemDefinition = stackalloc uint[20];
        foreach (var weapon in requestedEquipment.Weapons)
        {
            new Span<uint>(itemDefinition, 20).Clear();
            itemDefinition[0] = weapon.ItemIdentifier;
            uint inventoryCountBeforeAdding = ReadMemory<uint>(playerGameDataAddress + 0x3b8);
            uint inventoryIndex = addInventoryItem(equipmentAddress, itemDefinition, 1, 0, 0, 0);
            if (ReadMemory<uint>(playerGameDataAddress + 0x3b8) <= inventoryCountBeforeAdding) throw new InvalidOperationException("Cannot add weapon.");
            equipWeapon(equipmentAddress, (int)weapon.WeaponSlotIndex, (int)inventoryIndex, 0);
            if (ReadMemory<uint>(playerGameDataAddress + 0x30c + (int)weapon.WeaponSlotIndex * 4) != weapon.ItemIdentifier) throw new InvalidOperationException("Cannot equip weapon.");
            uint itemHandle = ReadMemory<uint>(playerGameDataAddress + 0x28c + (int)weapon.WeaponSlotIndex * 4);
            nint itemManagerAddress = ReadMemory<nint>(gameExecutableAddress + 0x3c131c8);
            nint weaponInstanceAddress = 0;
            for (int itemPointerOffset = 8; itemPointerOffset < 0x19020; itemPointerOffset += 8)
            {
                nint candidateItemAddress = ReadMemory<nint>(itemManagerAddress + itemPointerOffset);
                if (candidateItemAddress == 0) continue;
                try { if (ReadMemory<uint>(candidateItemAddress + 8) == itemHandle) { weaponInstanceAddress = candidateItemAddress; break; } }
                catch (InvalidOperationException) { }
            }
            if (weaponInstanceAddress == 0) throw new InvalidOperationException("Weapon instance unavailable.");
            EventFlags.Write(weaponInstanceAddress + 0x18, weapon.CustomWeaponRow);
            EventFlags.Write(weaponInstanceAddress + 0x1c, weapon.SkillIdentifier);
        }
        foreach (var quickItem in requestedEquipment.QuickItems)
        {
            new Span<uint>(itemDefinition, 20).Clear();
            itemDefinition[0] = quickItem.ItemIdentifier;
            uint inventoryIndex = addInventoryItem(equipmentAddress, itemDefinition, quickItem.Quantity, 0, 0, 0);
            int availablePouchSlot = findFreePouchSlot(equipmentAddress);
            if (availablePouchSlot is < 32 or >= 50) throw new InvalidOperationException("Pouch is full.");
            assignPouchItem(equipmentAddress, availablePouchSlot, inventoryIndex);
        }
    }

    // Stage the new TOML beside the existing file, then replace it after the write succeeds.
    private void WriteLoadoutSlotToFile(SavedEquipment?[] loadoutSlots, int slotIndex, SavedEquipment equipment)
    {
        if (slotIndex is < 0 or >= 10) throw new ArgumentOutOfRangeException(nameof(slotIndex));
        equipment.ValidateEquipment();
        var loadoutFileContents = new System.Text.StringBuilder("version = 1\n\n[slots]\n");
        for (int index = 0; index < loadoutSlots.Length; index++)
        {
            var equipmentToWrite = index == slotIndex ? equipment : loadoutSlots[index];
            if (equipmentToWrite is null) continue;
            loadoutFileContents.Append("\n[slots.").Append(index + 1).Append(".equipment]\nweapons = [\n");
            foreach (var weapon in equipmentToWrite.Weapons)
                loadoutFileContents.Append("  { slot = ").Append(weapon.WeaponSlotIndex).Append(", id = ").Append(weapon.ItemIdentifier)
                    .Append(", custom = ").Append(weapon.CustomWeaponRow).Append(", skill = ").Append(weapon.SkillIdentifier).Append(" },\n");
            loadoutFileContents.Append("]\ngoods = [");
            foreach (var quickItem in equipmentToWrite.QuickItems)
                loadoutFileContents.Append('[').Append(quickItem.ItemIdentifier).Append(", ").Append(quickItem.Quantity).Append("], ");
            loadoutFileContents.Append("]\n");
        }
        string absoluteLoadoutFilePath = Path.GetFullPath(loadoutFilePath);
        Directory.CreateDirectory(Path.GetDirectoryName(absoluteLoadoutFilePath)!);
        string temporaryFilePath = absoluteLoadoutFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporaryFilePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(file, new System.Text.UTF8Encoding(false)))
            {
                writer.Write(loadoutFileContents.ToString());
                writer.Flush();
                file.Flush(true);
            }
            File.Move(temporaryFilePath, absoluteLoadoutFilePath, true);
            loadoutSlots[slotIndex] = equipment;
        }
        finally
        {
            if (File.Exists(temporaryFilePath)) File.Delete(temporaryFilePath);
        }
    }

    // Read and validate every slot before enabling the menu. Older files may include a hero field.
    private SavedEquipment?[] ReadLoadoutsFromFile()
    {
        var loadedSlots = new SavedEquipment?[10];
        string loadoutFileContents;
        try
        {
            using var file = new FileStream(loadoutFilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (file.Length > 128 * 1024) throw new InvalidDataException("Loadout file is too large.");
            using var reader = new StreamReader(file, new System.Text.UTF8Encoding(false, true));
            loadoutFileContents = reader.ReadToEnd();
            if (file.Position > 128 * 1024) throw new InvalidDataException("Loadout file is too large.");
        }
        catch (FileNotFoundException) { return loadedSlots; }
        catch (DirectoryNotFoundException) { return loadedSlots; }
        var loadoutFileTable = TomlSerializer.Deserialize(loadoutFileContents, LoadoutTomlContext.Default.TomlTable) ?? throw new InvalidDataException("Invalid loadout file.");
        RejectUnknownFields(loadoutFileTable, "version", "slots");
        if (ReadUnsignedInteger(loadoutFileTable["version"]) != 1) throw new InvalidDataException("Unsupported loadout file version.");
        var savedSlotTables = (TomlTable)loadoutFileTable["slots"]!;
        foreach (var savedSlot in savedSlotTables)
        {
            if (!int.TryParse(savedSlot.Key, out int slotNumber) || slotNumber is < 1 or > 10 || savedSlot.Key != slotNumber.ToString())
                throw new InvalidDataException("Invalid loadout slot.");
            var savedSlotTable = (TomlTable)savedSlot.Value!;
            RejectUnknownFields(savedSlotTable, "equipment", "hero");
            if (savedSlotTable.TryGetValue("hero", out object? legacyCharacter) && ReadUnsignedInteger(legacyCharacter) > byte.MaxValue)
                throw new InvalidDataException("Invalid legacy character metadata.");
            var equipmentTable = (TomlTable)savedSlotTable["equipment"]!;
            RejectUnknownFields(equipmentTable, "weapons", "goods");
            var weapons = new List<SavedWeapon>();
            var weaponEntries = equipmentTable["weapons"];
            if (weaponEntries is TomlTableArray weaponTables)
            {
                foreach (TomlTable weapon in weaponTables)
                {
                    RejectUnknownFields(weapon, "slot", "id", "custom", "skill");
                    weapons.Add(new(ReadUnsignedInteger(weapon["slot"]), ReadUnsignedInteger(weapon["id"]), ReadUnsignedInteger(weapon["custom"]), ReadUnsignedInteger(weapon["skill"])));
                }
            }
            else if (weaponEntries is TomlArray weaponArray)
            {
                foreach (var entry in weaponArray)
                {
                    if (entry is not TomlTable weapon) throw new InvalidDataException("Invalid weapon.");
                    RejectUnknownFields(weapon, "slot", "id", "custom", "skill");
                    weapons.Add(new(ReadUnsignedInteger(weapon["slot"]), ReadUnsignedInteger(weapon["id"]), ReadUnsignedInteger(weapon["custom"]), ReadUnsignedInteger(weapon["skill"])));
                }
            }
            else throw new InvalidDataException("Invalid weapon list.");
            var quickItems = new List<SavedQuickItem>();
            foreach (object? entry in (TomlArray)equipmentTable["goods"]!)
            {
                if (entry is not TomlArray quickItemArray || quickItemArray.Count != 2) throw new InvalidDataException("Invalid quick item.");
                quickItems.Add(new(ReadUnsignedInteger(quickItemArray[0]), ReadUnsignedInteger(quickItemArray[1])));
            }
            var validatedEquipment = new SavedEquipment(weapons, quickItems);
            validatedEquipment.ValidateEquipment();
            loadedSlots[slotNumber - 1] = validatedEquipment;
        }
        return loadedSlots;
    }

    private static uint ReadUnsignedInteger(object? value) => checked((uint)(long)(value ?? throw new InvalidDataException("Missing number.")));

    private static void RejectUnknownFields(TomlTable table, params string[] allowedFieldNames)
    {
        foreach (string fieldName in table.Keys)
            if (!allowedFieldNames.Contains(fieldName, StringComparer.Ordinal))
                throw new InvalidDataException($"Unknown loadout field: {fieldName}.");
    }

    private readonly record struct SavedWeapon(uint WeaponSlotIndex, uint ItemIdentifier, uint CustomWeaponRow, uint SkillIdentifier);
    private readonly record struct SavedQuickItem(uint ItemIdentifier, uint Quantity);
    private sealed record SavedEquipment(List<SavedWeapon> Weapons, List<SavedQuickItem> QuickItems)
    {
        public void ValidateEquipment()
        {
            var usedWeaponSlots = new HashSet<uint>();
            foreach (var weapon in Weapons)
            {
                if (weapon.WeaponSlotIndex >= 6 || weapon.ItemIdentifier is 0 or 110000 or uint.MaxValue || weapon.ItemIdentifier >> 28 != 0 || !usedWeaponSlots.Add(weapon.WeaponSlotIndex))
                    throw new InvalidDataException("Invalid or duplicate weapon slot.");
            }
            var usedQuickItemIdentifiers = new HashSet<uint>();
            if (QuickItems.Count > 18) throw new InvalidDataException("Too many quick items.");
            foreach (var item in QuickItems)
            {
                uint itemRowNumber = item.ItemIdentifier & 0x0fffffff;
                if (item.ItemIdentifier >> 28 != 4 || item.Quantity is 0 or > 999 || itemRowNumber is >= 1000 and <= 1025 || !usedQuickItemIdentifiers.Add(item.ItemIdentifier))
                    throw new InvalidDataException("Invalid quick item.");
            }
        }
    }

}

[TomlSerializable(typeof(TomlTable))]
internal partial class LoadoutTomlContext : TomlSerializerContext;
