using System.Diagnostics;
using Nightclash.Mod.Repositories;
using Nightclash.Shared;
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
    static long roundtableWorld; // the Session.WorldId we published the menu in, 0 = not in the Roundtable
    static bool menuPublished;
    static PendingLoad? pendingLoad;

    internal static string DebugStatus => menuPublished
        ? $"Ready  |  Saved slots {slots?.Count(slot => slot is not null) ?? 0}/{SlotCount}  |  Load pending: {pendingLoad is not null}"
        : "Menu unavailable";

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

    public static void Update(Session session)
    {
        LocalPlayer? local = session.Local;
        if (local is null || !local.IsPlayerAtRoundtable)
        {
            LeaveRoundtable();
            return;
        }

        // A new Roundtable (after an expedition or a reload): requests left from the last visit are stale.
        long world = session.WorldId;
        if (world != roundtableWorld)
        {
            ClearRequests();
            for (uint flag = GameFlags.Loadout.MenuReady; flag <= GameFlags.Loadout.RefreshRequested; flag++)
                EventFlagRepository.Set(flag, false);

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
                EventFlagRepository.Set(GameFlags.Loadout.MenuReady, false); // a broken file hides Save and Load
                throw;
            }
        }

        PublishMenu(slots);
        AnswerFinishedLoad();
        HandleOneRequest(local, world, slots);
    }

    /// <summary>
    /// Tells the dialogue which slots are saved, then shows the menu. Again whenever the dialogue asks for a refresh.
    /// </summary>
    static void PublishMenu(SavedEquipment?[] slots)
    {
        if (menuPublished && !EventFlagRepository.IsOn(GameFlags.Loadout.RefreshRequested))
            return;

        for (int slot = 0; slot < SlotCount; slot++)
        {
            if (slots[slot]?.Name is { } name)
                PublishSlotName(slot, name);

            EventFlagRepository.Set(GameFlags.Loadout.FirstOccupiedSlot + (uint)slot, slots[slot] is not null);
        }

        EventFlagRepository.Set(GameFlags.Loadout.RefreshRequested, false);
        EventFlagRepository.Set(GameFlags.Loadout.MenuReady, true);
        menuPublished = true;
    }

    static void PublishSlotName(int slot, string name)
    {
        // Only overwrites a full-width label reserved by the current game-data build; once written it no longer matches.
        TextRepository.TryReplace(LoadoutMenuText.FirstSavedSlotId + slot,
            expected: LoadoutMenuText.SavedLabel(slot + 1, "Saved"),
            replacement: LoadoutMenuText.SavedLabel(slot + 1, name.Trim()));
    }

    /// <summary>
    /// Answers the dialogue once the game thread finished the load, or cancels it when it waited too long.
    /// </summary>
    static void AnswerFinishedLoad()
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

        EventFlagRepository.Set(status == LoadSucceeded ? GameFlags.Loadout.RequestSucceeded : GameFlags.Loadout.RequestFailed, true);
        pendingLoad = null;
        if (status == LoadSucceeded)
            ToastService.Show("Loadout loaded.");
    }

    /// <summary>
    /// Takes at most one request per tick: turns its flag OFF, then saves or queues the load.
    /// </summary>
    static void HandleOneRequest(LocalPlayer local, long world, SavedEquipment?[] slots)
    {
        for (int slot = 0; slot < SlotCount; slot++)
        {
            bool save = TakeRequest(GameFlags.Loadout.FirstSaveRequest + (uint)slot);
            if (!save && !TakeRequest(GameFlags.Loadout.FirstLoadRequest + (uint)slot))
                continue;

            try
            {
                if (pendingLoad is not null)
                    throw new InvalidOperationException("a load is already in progress");

                if (save)
                    Save(local, slot, slots);
                else
                    QueueLoad(local, world, slot, slots);
            }
            catch (Exception error)
            {
                Log.Error($"[LOADOUT] slot {slot + 1} {(save ? "save" : "load")} failed: {error}");
                EventFlagRepository.Set(GameFlags.Loadout.RequestFailed, true);
            }
            return;
        }
    }

    static bool TakeRequest(uint flag)
    {
        if (!EventFlagRepository.IsOn(flag))
            return false;

        EventFlagRepository.Set(flag, false);
        return true;
    }

    static void Save(LocalPlayer local, int slot, SavedEquipment?[] slots)
    {
        SavedEquipment equipment = local.GetData().CaptureEquipment();

        // Change a copy and keep it only once the file is written, so a failed write changes nothing.
        var updated = (SavedEquipment?[])slots.Clone();
        updated[slot] = equipment with { Name = slots[slot]?.Name };
        LoadoutRepository.WriteAll(updated);
        LoadoutModule.slots = updated;

        menuPublished = false; // the slot now reads "Saved"
        EventFlagRepository.Set(GameFlags.Loadout.RequestSucceeded, true);
        ToastService.Show("Loadout saved.");
        Log.Info($"[LOADOUT] saved slot {slot + 1}: {equipment.Weapons.Count} weapons, {equipment.QuickItems.Count} quick items");
    }

    static void QueueLoad(LocalPlayer local, long world, int slot, SavedEquipment?[] slots)
    {
        SavedEquipment equipment = slots[slot] ?? throw new InvalidOperationException("the slot is empty");

        // A file saved on another game build may name a weapon this build does not have.
        foreach (SavedWeapon weapon in equipment.Weapons)
            if (!ParamRepository.WeaponExists(weapon.ItemId))
                throw new InvalidOperationException($"weapon {weapon.ItemId} does not exist in this game build");

        LocalPlayerData data = local.GetData();
        var request = new PendingLoad();
        pendingLoad = request;
        GameThreadService.Enqueue(() => ApplyLoad(request, world, local, data, equipment));
        Log.Info($"[LOADOUT] load slot {slot + 1} queued for the game thread");
    }

    /// <summary>
    /// GAME THREAD. Replaces the equipment; if the result does not match the save, puts the old equipment back.
    /// </summary>
    static void ApplyLoad(PendingLoad request, long world, LocalPlayer queuedFor, LocalPlayerData data, SavedEquipment requested)
    {
        if (Interlocked.CompareExchange(ref request.Status, LoadRunning, LoadQueued) != LoadQueued)
            return; // cancelled before the game thread got to it

        try
        {
            // The job can run a while after it was queued: it must still be the same player in the same Roundtable.
            Session session = SessionRepository.GetCurrent();
            LocalPlayer? local = session.Local;
            if (local is null || !local.IsPlayerAtRoundtable || !local.IsSame(queuedFor) ||
                session.WorldId != world || !local.GetData().IsSame(data))
                throw new InvalidOperationException("the player left the Roundtable");

            SavedEquipment previous = data.CaptureEquipment();
            try
            {
                data.ApplyEquipment(requested);
                if (!data.CaptureEquipment().SameAs(requested))
                    throw new InvalidOperationException("the equipment after the load differs from the save");
            }
            catch
            {
                try { data.ApplyEquipment(previous); }
                catch (Exception rollback) { Log.Error($"[LOADOUT] rollback failed: {rollback}"); }
                throw;
            }

            Volatile.Write(ref request.Status, LoadSucceeded);
            Log.Info("[LOADOUT] load done");
        }
        catch (Exception error)
        {
            Log.Error($"[LOADOUT] load failed: {error}");
            Volatile.Write(ref request.Status, LoadFailed);
        }
    }

    /// <summary>
    /// Out of the Roundtable: drop a load that has not started and hide the menu.
    /// </summary>
    static void LeaveRoundtable()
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
            EventFlagRepository.Set(GameFlags.Loadout.MenuReady, false);
            ClearRequests();
        }
        catch (InvalidOperationException)
        {
            // loading screen: the flags are not there, the next Roundtable clears them anyway
        }
    }

    static void ClearRequests()
    {
        for (int slot = 0; slot < SlotCount; slot++)
        {
            EventFlagRepository.Set(GameFlags.Loadout.FirstSaveRequest + (uint)slot, false);
            EventFlagRepository.Set(GameFlags.Loadout.FirstLoadRequest + (uint)slot, false);
        }
    }
}
