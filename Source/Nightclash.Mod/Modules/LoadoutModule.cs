using System.Diagnostics;
using Nightclash.Mod.Repositories;
using Nightclash.Shared;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>Handles the Roundtable loadout library's requests. Inventory changes run on the game thread.</summary>
public static class LoadoutModule
{
    const int SlotCount = GameFlags.Loadout.SlotCount;
    const int TalkTextCategory = 507; // EventTextForTalk_dlc01 in Nightreign 1.03.3.

    /// <summary>
    /// A load still waiting for the game thread after this long is cancelled and answered as failed.
    /// </summary>
    static readonly TimeSpan LoadTimeout = TimeSpan.FromSeconds(12);

    static SavedEquipment?[]? slots; // read from the file once, then kept in step with it
    static long roundtableWorld; // the Session.WorldId we published the menu in, 0 = not in the Roundtable
    static bool menuPublished;
    static PendingLoad? pendingLoad;
    static PendingName? pendingName;
    static int equippedSlot = -1;
    static long nextEquipmentCheck;

    enum Operation { Create, Equip, Rename, Update, Delete, Review }

    static readonly (Operation Action, uint FirstFlag)[] Requests =
    [
        (Operation.Create, GameFlags.Loadout.FirstCreateRequest),
        (Operation.Equip, GameFlags.Loadout.FirstLoadRequest),
        (Operation.Rename, GameFlags.Loadout.FirstRenameRequest),
        (Operation.Update, GameFlags.Loadout.FirstSaveRequest),
        (Operation.Delete, GameFlags.Loadout.FirstDeleteRequest),
        (Operation.Review, GameFlags.Loadout.FirstReviewRequest),
    ];

    sealed record PendingName(int Slot, Operation Action, LoadoutNameDialog Dialog);

    internal static string DebugStatus => menuPublished
        ? $"Ready  |  Saved slots {slots?.Count(slot => slot is not null) ?? 0}/{SlotCount}  |  Load pending: {pendingLoad is not null}"
        : "Menu unavailable";

    // Status values of a load. ints, not an enum, because Interlocked works on int.
    const int LoadQueued = 0, LoadRunning = 1, LoadSucceeded = 2, LoadFailed = 3, LoadCancelled = 4;

    /// <summary>
    /// A load handed to the game thread. ModThread and the game thread both change Status, always with Interlocked.
    /// </summary>
    sealed class PendingLoad(int slot)
    {
        public readonly int Slot = slot;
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
            CancelPending();
            ClearRequests();
            for (uint flag = GameFlags.Loadout.MenuReady; flag <= GameFlags.Loadout.RequestCancelled; flag++)
                EventFlagRepository.Set(flag, false);

            roundtableWorld = world;
            equippedSlot = -1;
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

        CheckEquipped(local, slots);
        PublishMenu(slots);
        AnswerFinishedLoad();
        AnswerFinishedName(local);
        HandleOneRequest(local, world, slots!);
    }

    /// <summary>
    /// Publishes the current labels and occupancy before the dialogue can open the library.
    /// </summary>
    static void PublishMenu(SavedEquipment?[] slots)
    {
        if (menuPublished)
            return;

        long started = Stopwatch.GetTimestamp();
        for (int slot = 0; slot < SlotCount; slot++)
        {
            string name = slots[slot] is { } saved ? saved.Name?.Trim() ?? LoadoutMenuText.DefaultName : LoadoutMenuText.EmptyName;
            PublishSlotName(slot, name, slot == equippedSlot);
            EventFlagRepository.Set(GameFlags.Loadout.FirstEquippedSlot + (uint)slot, slot == equippedSlot);

            EventFlagRepository.Set(GameFlags.Loadout.FirstOccupiedSlot + (uint)slot, slots[slot] is not null);
        }

        RoundtableMenuTitleService.PublishLoadouts(slots, equippedSlot);
        EventFlagRepository.Set(GameFlags.Loadout.MenuReady, true);
        menuPublished = true;
        Log.Info($"[LOADOUT] menu published in {Stopwatch.GetElapsedTime(started).TotalMilliseconds:F1} ms");
    }

    static void PublishSlotName(int slot, string name, bool equipped)
    {
        // Only a label of this slot reserved by the current game-data build; identical labels are left alone.
        TextRepository.TryRewrite(TalkTextCategory, LoadoutMenuText.FirstSavedSlotId + slot,
            prefix: LoadoutMenuText.SlotPrefix(slot + 1), replacement: LoadoutMenuText.SavedLabel(slot + 1, name, equipped));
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

        if (status == LoadSucceeded)
        {
            SetEquipped(pendingLoad.Slot);
            ToastService.Show("Loadout equipped.");
        }
        EventFlagRepository.Set(status == LoadSucceeded ? GameFlags.Loadout.RequestSucceeded : GameFlags.Loadout.RequestFailed, true);
        pendingLoad = null;
    }

    static void CheckEquipped(LocalPlayer local, SavedEquipment?[] currentSlots)
    {
        if (equippedSlot < 0 || pendingLoad is not null || Environment.TickCount64 < nextEquipmentCheck)
            return;

        nextEquipmentCheck = Environment.TickCount64 + 400;
        if (currentSlots[equippedSlot] is not { } saved || !Capture(local).SameAs(saved))
            SetEquipped(-1);
    }

    static void SetEquipped(int slot)
    {
        if (equippedSlot == slot)
            return;

        equippedSlot = slot;
        menuPublished = false;
        PublishMenu(slots!);
    }

    static void HandleOneRequest(LocalPlayer local, long world, SavedEquipment?[] slots)
    {
        if (pendingLoad is not null || pendingName is not null)
            return;

        foreach (var (action, firstFlag) in Requests)
        {
            for (int slot = 0; slot < SlotCount; slot++)
            {
                uint flag = firstFlag + (uint)slot;
                if (!EventFlagRepository.IsOn(flag))
                    continue;

                EventFlagRepository.Set(flag, false);
                try
                {
                    SavedEquipment? existing = slots[slot];
                    if ((action == Operation.Create) != (existing is null))
                        throw new InvalidOperationException("The slot changed before the request was handled.");

                    switch (action)
                    {
                        case Operation.Create:
                        case Operation.Rename:
                            OpenNameDialog(slot, action, existing);
                            break;
                        case Operation.Equip:
                            QueueLoad(local, world, slot, slots);
                            break;
                        case Operation.Update:
                            SaveSlot(slot, Capture(local) with { Name = existing!.Name }, "Changes saved.", equipped: true);
                            break;
                        case Operation.Delete:
                            SaveSlot(slot, null, "Loadout deleted.");
                            break;
                        case Operation.Review:
                            ReviewEdits(local, existing!);
                            break;
                    }
                }
                catch (Exception error)
                {
                    FailRequest(slot, action, error);
                }
                return;
            }
        }
    }

    static void OpenNameDialog(int slot, Operation action, SavedEquipment? existing)
    {
        if (!EventFlagRepository.IsOn(GameFlags.Loadout.NameRequestActive))
            return;

        string? initialName = action == Operation.Rename ? existing?.Name ?? LoadoutMenuText.DefaultName : null;
        pendingName = new PendingName(slot, action, new LoadoutNameDialog(initialName));
    }

    static void AnswerFinishedName(LocalPlayer local)
    {
        if (pendingName is not { } request)
            return;

        if (!EventFlagRepository.IsOn(GameFlags.Loadout.NameRequestActive))
        {
            request.Dialog.Cancel();
            pendingName = null;
            return;
        }

        if (!request.Dialog.Result.IsCompleted)
            return;

        pendingName = null;
        try
        {
            string? name = request.Dialog.Result.GetAwaiter().GetResult();
            if (name is null)
            {
                EventFlagRepository.Set(GameFlags.Loadout.RequestCancelled, true);
                return;
            }

            bool create = request.Action == Operation.Create;
            SavedEquipment equipment = create
                ? Capture(local)
                : slots![request.Slot] ?? throw new InvalidOperationException("The loadout has been removed.");
            SaveSlot(request.Slot, equipment with { Name = name },
                create ? "Loadout created." : "Loadout renamed.", equipped: create);
        }
        catch (Exception error)
        {
            FailRequest(request.Slot, request.Action, error);
        }
    }

    static SavedEquipment Capture(LocalPlayer local) => local.GetData().CaptureEquipment();

    static void ReviewEdits(LocalPlayer local, SavedEquipment saved)
    {
        SavedEquipment draft = Capture(local);
        bool changed = !draft.SameAs(saved);
        RoundtableMenuTitleService.PublishReview(saved, draft);
        EventFlagRepository.Set(GameFlags.Loadout.EditHasChanges, changed);
        EventFlagRepository.Set(GameFlags.Loadout.RequestSucceeded, true);
    }

    static void SaveSlot(int slot, SavedEquipment? equipment, string message, bool equipped = false)
    {
        var updated = (SavedEquipment?[])slots!.Clone();
        updated[slot] = equipment;
        SavedEquipment? previous = slots[slot];
        if (equipment is null || previous is null || equipment.Name != previous.Name || !equipment.SameAs(previous))
        {
            LoadoutRepository.WriteAll(updated);
            slots = updated;
        }
        if (equipped)
            equippedSlot = slot;
        else if (equipment is null && equippedSlot == slot)
            equippedSlot = -1;
        menuPublished = false;
        PublishMenu(updated);
        EventFlagRepository.Set(GameFlags.Loadout.RequestSucceeded, true);
        ToastService.Show(message);
    }

    static void FailRequest(int slot, Operation action, Exception error)
    {
        Log.Error($"[LOADOUT] slot {slot + 1} {action} failed: {error}");
        EventFlagRepository.Set(GameFlags.Loadout.RequestFailed, true);
    }

    static void QueueLoad(LocalPlayer local, long world, int slot, SavedEquipment?[] slots)
    {
        SavedEquipment equipment = slots[slot] ?? throw new InvalidOperationException("the slot is empty");

        if (Capture(local).SameAs(equipment))
        {
            SetEquipped(slot);
            EventFlagRepository.Set(GameFlags.Loadout.RequestSucceeded, true);
            return;
        }

        // A file saved on another game build may name a weapon this build does not have.
        foreach (SavedWeapon weapon in equipment.Weapons)
            if (!ParamRepository.WeaponExists(weapon.ItemId))
                throw new InvalidOperationException($"weapon {weapon.ItemId} does not exist in this game build");

        LocalPlayerData data = local.GetData();
        var request = new PendingLoad(slot);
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
        CancelPending();

        if (roundtableWorld == 0)
            return; // already out

        roundtableWorld = 0;
        equippedSlot = -1;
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

    static void CancelPending()
    {
        pendingName?.Dialog.Cancel();
        pendingName = null;
        if (pendingLoad is not null && Interlocked.CompareExchange(ref pendingLoad.Status, LoadCancelled, LoadQueued) == LoadQueued)
            GameThreadService.CancelQueued();
        pendingLoad = null;
    }

    static void ClearRequests()
    {
        foreach (var (_, firstFlag) in Requests)
            for (uint slot = 0; slot < SlotCount; slot++)
                EventFlagRepository.Set(firstFlag + slot, false);
    }
}
