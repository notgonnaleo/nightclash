using System.Diagnostics;
using Nightclash.Mod.Game;
using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;
using Nightclash.Mod.Services;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Saved loadouts at the Roundtable's Sparring Equipment. The dialogue (built by Nightclash.Tools) and this module
/// talk only through event flags (GameFlags.Loadout): we publish which slots are saved and MenuReady, the dialogue
/// turns a request flag ON, we answer with RequestSucceeded or RequestFailed.
/// Saving only reads memory, so it runs here. Loading changes the inventory, so it runs on the game thread.
/// </summary>
public static class LoadoutModule
{
    const int SlotCount = GameFlags.Loadout.SlotCount;

    /// <summary>
    /// A load still waiting for the game thread after this long is cancelled and answered as failed.
    /// </summary>
    static readonly TimeSpan LoadTimeout = TimeSpan.FromSeconds(12);

    static SavedEquipment?[]? slots; // read from the file once, then kept in step with it
    static nint roundtableWorld; // the WorldChrMan we published the menu in, 0 = not in the Roundtable
    static bool menuPublished;
    static PendingLoad? pendingLoad;

    // Status values of a load. ints, not an enum, because Interlocked works on int.
    const int LoadQueued = 0, LoadRunning = 1, LoadSucceeded = 2, LoadFailed = 3, LoadCancelled = 4;

    /// <summary>
    /// A load handed to the game thread. ModThread and the game thread both change Status, always with Interlocked.
    /// </summary>
    sealed class PendingLoad
    {
        public int Status = LoadQueued;
        public readonly long QueuedAt = Stopwatch.GetTimestamp();
    }

    public static void Update(nint exeBase, List<Player> players)
    {
        Player? local = players.FirstOrDefault(p => p.IsLocalPlayer);
        if (local is null || !local.IsPlayerAtRoundtable)
        {
            LeaveRoundtable(exeBase);
            return;
        }

        // A new Roundtable (after an expedition or a reload): requests left from the last visit are stale.
        nint world = GameMemory.Read<nint>(exeBase + Offsets.Executable.WorldChrManSlot);
        if (world != roundtableWorld)
        {
            ClearRequests(exeBase);
            for (uint flag = GameFlags.Loadout.MenuReady; flag <= GameFlags.Loadout.RefreshRequested; flag++)
                EventFlagRepository.Set(exeBase, flag, false);

            roundtableWorld = world;
            menuPublished = false;
            Log.Info("[LOADOUT] Roundtable detected");
        }

        if (slots is null)
        {
            try
            {
                slots = LoadoutRepository.ReadAll(SlotCount);
            }
            catch
            {
                EventFlagRepository.Set(exeBase, GameFlags.Loadout.MenuReady, false); // a broken file hides Save and Load
                throw;
            }
        }

        PublishMenu(exeBase, slots);
        AnswerFinishedLoad(exeBase);
        HandleOneRequest(exeBase, local, world, slots);
    }

    /// <summary>
    /// Tells the dialogue which slots are saved, then shows the menu. Again whenever the dialogue asks for a refresh.
    /// </summary>
    static void PublishMenu(nint exeBase, SavedEquipment?[] slots)
    {
        if (menuPublished && !EventFlagRepository.IsOn(exeBase, GameFlags.Loadout.RefreshRequested))
            return;

        for (int slot = 0; slot < SlotCount; slot++)
            EventFlagRepository.Set(exeBase, GameFlags.Loadout.FirstOccupiedSlot + (uint)slot, slots[slot] is not null);

        EventFlagRepository.Set(exeBase, GameFlags.Loadout.RefreshRequested, false);
        EventFlagRepository.Set(exeBase, GameFlags.Loadout.MenuReady, true);
        menuPublished = true;
    }

    /// <summary>
    /// Answers the dialogue once the game thread finished the load, or cancels it when it waited too long.
    /// </summary>
    static void AnswerFinishedLoad(nint exeBase)
    {
        if (pendingLoad is null)
            return;

        int status = Volatile.Read(ref pendingLoad.Status);
        if (status == LoadQueued && Stopwatch.GetElapsedTime(pendingLoad.QueuedAt) > LoadTimeout)
        {
            if (Interlocked.CompareExchange(ref pendingLoad.Status, LoadCancelled, LoadQueued) == LoadQueued)
            {
                GameThreadService.CancelQueued();
                status = LoadCancelled;
            }
            else
                status = Volatile.Read(ref pendingLoad.Status); // the game thread took it just now
        }

        if (status < LoadSucceeded)
            return; // still queued or running

        EventFlagRepository.Set(exeBase, status == LoadSucceeded ? GameFlags.Loadout.RequestSucceeded : GameFlags.Loadout.RequestFailed, true);
        pendingLoad = null;
    }

    /// <summary>
    /// Takes at most one request per tick: turns its flag OFF, then saves or queues the load.
    /// </summary>
    static void HandleOneRequest(nint exeBase, Player local, nint world, SavedEquipment?[] slots)
    {
        for (int slot = 0; slot < SlotCount; slot++)
        {
            bool save = TakeRequest(exeBase, GameFlags.Loadout.FirstSaveRequest + (uint)slot);
            if (!save && !TakeRequest(exeBase, GameFlags.Loadout.FirstLoadRequest + (uint)slot))
                continue;

            try
            {
                if (pendingLoad is not null)
                    throw new InvalidOperationException("a load is already in progress");

                if (save)
                    Save(exeBase, local, slot, slots);
                else
                    QueueLoad(exeBase, local, world, slot, slots);
            }
            catch (Exception error)
            {
                Log.Error($"[LOADOUT] slot {slot + 1} {(save ? "save" : "load")} failed: {error}");
                EventFlagRepository.Set(exeBase, GameFlags.Loadout.RequestFailed, true);
            }
            return;
        }
    }

    static bool TakeRequest(nint exeBase, uint flag)
    {
        if (!EventFlagRepository.IsOn(exeBase, flag))
            return false;

        EventFlagRepository.Set(exeBase, flag, false);
        return true;
    }

    static void Save(nint exeBase, Player local, int slot, SavedEquipment?[] slots)
    {
        SavedEquipment equipment = CaptureEquipment(exeBase, PlayerRepository.GetGameData(exeBase, local));

        // TEMPORARY (seal spells bug): what the weapon instances hold when saved.
        foreach (string line in InventoryRepository.DumpHandWeaponInstances(exeBase, PlayerRepository.GetGameData(exeBase, local)))
            Log.Info($"[LOADOUT] save dump {line}");

        // Change a copy and keep it only once the file is written, so a failed write changes nothing.
        var updated = (SavedEquipment?[])slots.Clone();
        updated[slot] = equipment;
        LoadoutRepository.WriteAll(updated);
        LoadoutModule.slots = updated;

        menuPublished = false; // the slot now reads "Saved"
        EventFlagRepository.Set(exeBase, GameFlags.Loadout.RequestSucceeded, true);
        Log.Info($"[LOADOUT] saved slot {slot + 1}: {equipment.Weapons.Count} weapons, {equipment.QuickItems.Count} quick items");
    }

    static void QueueLoad(nint exeBase, Player local, nint world, int slot, SavedEquipment?[] slots)
    {
        SavedEquipment equipment = slots[slot] ?? throw new InvalidOperationException("the slot is empty");

        // A file saved on another game build may name a weapon this build does not have.
        foreach (SavedWeapon weapon in equipment.Weapons)
            if (!ParamRepository.HasRow(exeBase, Offsets.ParamRepository.EquipParamWeapon, weapon.ItemId) &&
                !ParamRepository.HasRow(exeBase, Offsets.ParamRepository.EquipParamCustomWeapon, weapon.ItemId))
                throw new InvalidOperationException($"weapon {weapon.ItemId} does not exist in this game build");

        nint gameData = PlayerRepository.GetGameData(exeBase, local);
        var request = new PendingLoad();
        pendingLoad = request;
        GameThreadService.Enqueue(() => ApplyLoad(exeBase, request, world, local.Address, gameData, equipment));
        Log.Info($"[LOADOUT] load slot {slot + 1} queued for the game thread");
    }

    /// <summary>
    /// GAME THREAD. Replaces the equipment; if the result does not match the save, puts the old equipment back.
    /// </summary>
    static void ApplyLoad(nint exeBase, PendingLoad request, nint world, nint playerAddress, nint gameData, SavedEquipment requested)
    {
        if (Interlocked.CompareExchange(ref request.Status, LoadRunning, LoadQueued) != LoadQueued)
            return; // cancelled before the game thread got to it

        try
        {
            // The job can run a while after it was queued: it must still be the same player in the same Roundtable.
            Player? local = PlayerRepository.GetPlayers(exeBase, 0).FirstOrDefault(p => p.IsLocalPlayer);
            if (local is null || !local.IsPlayerAtRoundtable || local.Address != playerAddress ||
                GameMemory.Read<nint>(exeBase + Offsets.Executable.WorldChrManSlot) != world ||
                PlayerRepository.GetGameData(exeBase, local) != gameData)
                throw new InvalidOperationException("the player left the Roundtable");

            SavedEquipment previous = CaptureEquipment(exeBase, gameData);
            try
            {
                ApplyEquipment(exeBase, gameData, requested);
                if (!CaptureEquipment(exeBase, gameData).SameAs(requested))
                    throw new InvalidOperationException("the equipment after the load differs from the save");
            }
            catch
            {
                try { ApplyEquipment(exeBase, gameData, previous); }
                catch (Exception rollback) { Log.Error($"[LOADOUT] rollback failed: {rollback}"); }
                throw;
            }

            Volatile.Write(ref request.Status, LoadSucceeded);
            Log.Info("[LOADOUT] load done");

            // TEMPORARY (seal spells bug): what the weapon instances hold after the load.
            foreach (string line in InventoryRepository.DumpHandWeaponInstances(exeBase, gameData))
                Log.Info($"[LOADOUT] load dump {line}");
        }
        catch (Exception error)
        {
            Log.Error($"[LOADOUT] load failed: {error}");
            Volatile.Write(ref request.Status, LoadFailed);
        }
    }

    /// <summary>
    /// What a loadout keeps of the player right now: the hand weapons and the pouch goods (not the flask, each item once).
    /// Only reads memory.
    /// </summary>
    static SavedEquipment CaptureEquipment(nint exeBase, nint gameData)
    {
        var weapons = InventoryRepository.GetHandWeapons(exeBase, gameData)
            .Select(weapon => new SavedWeapon((uint)weapon.HandSlot, weapon.ItemId, weapon.CustomWeaponRow, weapon.Skill, weapon.Spell1, weapon.Spell2))
            .ToList();

        var quickItems = new List<SavedQuickItem>();
        var seen = new HashSet<uint>();
        foreach (PouchItem item in InventoryRepository.GetPouchItems(gameData))
        {
            if (item.Quantity > SavedEquipment.MaxQuantity)
                throw new InvalidOperationException($"pouch slot {item.PouchSlot}: invalid quantity {item.Quantity}");

            if (IsLoadoutGoods(item) && seen.Add(item.ItemId))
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
    static void ApplyEquipment(nint exeBase, nint gameData, SavedEquipment requested)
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

        foreach (SavedQuickItem item in requested.QuickItems)
        {
            uint inventoryIndex = InventoryRepository.AddItem(exeBase, gameData, item.ItemId, item.Quantity);
            InventoryRepository.PutInPouch(exeBase, gameData, inventoryIndex);
        }
    }

    /// <summary>
    /// The pouch items a loadout saves and replaces: goods, not the flask.
    /// </summary>
    static bool IsLoadoutGoods(PouchItem item) =>
        SavedEquipment.IsGoods(item.ItemId) && item.Quantity > 0 && !SavedEquipment.IsFlask(item.ItemId);

    /// <summary>
    /// Out of the Roundtable: drop a load that has not started and hide the menu.
    /// </summary>
    static void LeaveRoundtable(nint exeBase)
    {
        if (pendingLoad is not null && Interlocked.CompareExchange(ref pendingLoad.Status, LoadCancelled, LoadQueued) == LoadQueued)
            GameThreadService.CancelQueued();
        pendingLoad = null; // nobody is left to answer: the dialogue closed with the Roundtable

        if (roundtableWorld == 0)
            return; // already out

        roundtableWorld = 0;
        menuPublished = false;
        try
        {
            EventFlagRepository.Set(exeBase, GameFlags.Loadout.MenuReady, false);
            ClearRequests(exeBase);
        }
        catch (InvalidOperationException)
        {
            // loading screen: the flags are not there, the next Roundtable clears them anyway
        }
    }

    static void ClearRequests(nint exeBase)
    {
        for (int slot = 0; slot < SlotCount; slot++)
        {
            EventFlagRepository.Set(exeBase, GameFlags.Loadout.FirstSaveRequest + (uint)slot, false);
            EventFlagRepository.Set(exeBase, GameFlags.Loadout.FirstLoadRequest + (uint)slot, false);
        }
    }
}
