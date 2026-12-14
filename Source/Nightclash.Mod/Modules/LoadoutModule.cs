using System.Diagnostics;
using System.Runtime.InteropServices;
using Nightclash.Mod.Game;
using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;
using Nightclash.Mod.Services;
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
    static nint roundtableWorld; // the WorldChrMan we published the menu in, 0 = not in the Roundtable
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
            CancelPending();
            ClearRequests(exeBase);
            for (uint flag = GameFlags.Loadout.MenuReady; flag <= GameFlags.Loadout.RequestCancelled; flag++)
                EventFlagRepository.Set(exeBase, flag, false);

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
                EventFlagRepository.Set(exeBase, GameFlags.Loadout.MenuReady, false); // a broken file hides Save and Load
                throw;
            }
        }

        CheckEquipped(exeBase, local, slots);
        PublishMenu(exeBase, slots);
        AnswerFinishedLoad(exeBase);
        AnswerFinishedName(exeBase, local);
        HandleOneRequest(exeBase, local, world, slots!);
    }

    /// <summary>
    /// Publishes the current labels and occupancy before the dialogue can open the library.
    /// </summary>
    static void PublishMenu(nint exeBase, SavedEquipment?[] slots)
    {
        if (menuPublished)
            return;

        long started = Stopwatch.GetTimestamp();
        for (int slot = 0; slot < SlotCount; slot++)
        {
            string name = slots[slot] is { } saved ? saved.Name?.Trim() ?? LoadoutMenuText.DefaultName : LoadoutMenuText.EmptyName;
            PublishSlotName(exeBase, slot, name, slot == equippedSlot);
            EventFlagRepository.Set(exeBase, GameFlags.Loadout.FirstEquippedSlot + (uint)slot, slot == equippedSlot);

            EventFlagRepository.Set(exeBase, GameFlags.Loadout.FirstOccupiedSlot + (uint)slot, slots[slot] is not null);
        }

        RoundtableMenuTitleService.PublishLoadouts(slots, equippedSlot);
        EventFlagRepository.Set(exeBase, GameFlags.Loadout.MenuReady, true);
        menuPublished = true;
        Log.Info($"[LOADOUT] menu published in {Stopwatch.GetElapsedTime(started).TotalMilliseconds:F1} ms");
    }

    static void PublishSlotName(nint exeBase, int slot, string name, bool equipped)
    {
        var (table, offsetSlot) = TextRepository.FindOffsetSlot(
            exeBase, TalkTextCategory, LoadoutMenuText.FirstSavedSlotId + slot);
        if (offsetSlot == 0)
            return;

        long offset = GameMemory.Read<long>(offsetSlot);
        if (offset <= 0)
            return;

        nint text = table + (nint)offset;
        Span<char> current = stackalloc char[LoadoutMenuText.SavedLabelLength + 1];
        if (!GameMemory.TryReadBytes(text, MemoryMarshal.AsBytes(current)) || current[^1] != '\0')
            return;

        // Verify the current FMG buffer before touching it. Leave identical labels alone.
        if (!current[..^1].StartsWith(LoadoutMenuText.SlotPrefix(slot + 1), StringComparison.Ordinal))
            return;

        string label = LoadoutMenuText.SavedLabel(slot + 1, name, equipped);
        if (!current[..^1].SequenceEqual(label))
            GameMemory.TryWriteBytes(text, MemoryMarshal.AsBytes(label.AsSpan()));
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

        if (status == LoadSucceeded)
        {
            SetEquipped(exeBase, pendingLoad.Slot);
            ToastService.Show("Loadout equipped.");
        }
        EventFlagRepository.Set(exeBase, status == LoadSucceeded ? GameFlags.Loadout.RequestSucceeded : GameFlags.Loadout.RequestFailed, true);
        pendingLoad = null;
    }

    static void CheckEquipped(nint exeBase, Player local, SavedEquipment?[] currentSlots)
    {
        if (equippedSlot < 0 || pendingLoad is not null || Environment.TickCount64 < nextEquipmentCheck)
            return;

        nextEquipmentCheck = Environment.TickCount64 + 400;
        if (currentSlots[equippedSlot] is not { } saved || !Capture(exeBase, local).SameAs(saved))
            SetEquipped(exeBase, -1);
    }

    static void SetEquipped(nint exeBase, int slot)
    {
        if (equippedSlot == slot)
            return;

        equippedSlot = slot;
        menuPublished = false;
        PublishMenu(exeBase, slots!);
    }

    static void HandleOneRequest(nint exeBase, Player local, nint world, SavedEquipment?[] slots)
    {
        if (pendingLoad is not null || pendingName is not null)
            return;

        foreach (var (action, firstFlag) in Requests)
        {
            for (int slot = 0; slot < SlotCount; slot++)
            {
                uint flag = firstFlag + (uint)slot;
                if (!EventFlagRepository.IsOn(exeBase, flag))
                    continue;

                EventFlagRepository.Set(exeBase, flag, false);
                try
                {
                    SavedEquipment? existing = slots[slot];
                    if ((action == Operation.Create) != (existing is null))
                        throw new InvalidOperationException("The slot changed before the request was handled.");

                    switch (action)
                    {
                        case Operation.Create:
                        case Operation.Rename:
                            OpenNameDialog(exeBase, slot, action, existing);
                            break;
                        case Operation.Equip:
                            QueueLoad(exeBase, local, world, slot, slots);
                            break;
                        case Operation.Update:
                            SaveSlot(exeBase, slot, Capture(exeBase, local) with { Name = existing!.Name }, "Changes saved.", equipped: true);
                            break;
                        case Operation.Delete:
                            SaveSlot(exeBase, slot, null, "Loadout deleted.");
                            break;
                        case Operation.Review:
                            ReviewEdits(exeBase, local, existing!);
                            break;
                    }
                }
                catch (Exception error)
                {
                    FailRequest(exeBase, slot, action, error);
                }
                return;
            }
        }
    }

    static void OpenNameDialog(nint exeBase, int slot, Operation action, SavedEquipment? existing)
    {
        if (!EventFlagRepository.IsOn(exeBase, GameFlags.Loadout.NameRequestActive))
            return;

        string? initialName = action == Operation.Rename ? existing?.Name ?? LoadoutMenuText.DefaultName : null;
        pendingName = new PendingName(slot, action, new LoadoutNameDialog(exeBase, initialName));
    }

    static void AnswerFinishedName(nint exeBase, Player local)
    {
        if (pendingName is not { } request)
            return;

        if (!EventFlagRepository.IsOn(exeBase, GameFlags.Loadout.NameRequestActive))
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
                EventFlagRepository.Set(exeBase, GameFlags.Loadout.RequestCancelled, true);
                return;
            }

            bool create = request.Action == Operation.Create;
            SavedEquipment equipment = create
                ? Capture(exeBase, local)
                : slots![request.Slot] ?? throw new InvalidOperationException("The loadout has been removed.");
            SaveSlot(exeBase, request.Slot, equipment with { Name = name },
                create ? "Loadout created." : "Loadout renamed.", equipped: create);
        }
        catch (Exception error)
        {
            FailRequest(exeBase, request.Slot, request.Action, error);
        }
    }

    static SavedEquipment Capture(nint exeBase, Player local) =>
        EquipmentService.Capture(exeBase, PlayerRepository.GetGameData(exeBase, local));

    static void ReviewEdits(nint exeBase, Player local, SavedEquipment saved)
    {
        SavedEquipment draft = Capture(exeBase, local);
        bool changed = !draft.SameAs(saved);
        RoundtableMenuTitleService.PublishReview(saved, draft);
        EventFlagRepository.Set(exeBase, GameFlags.Loadout.EditHasChanges, changed);
        EventFlagRepository.Set(exeBase, GameFlags.Loadout.RequestSucceeded, true);
    }

    static void SaveSlot(nint exeBase, int slot, SavedEquipment? equipment, string message, bool equipped = false)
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
        PublishMenu(exeBase, updated);
        EventFlagRepository.Set(exeBase, GameFlags.Loadout.RequestSucceeded, true);
        ToastService.Show(message);
    }

    static void FailRequest(nint exeBase, int slot, Operation action, Exception error)
    {
        Log.Error($"[LOADOUT] slot {slot + 1} {action} failed: {error}");
        EventFlagRepository.Set(exeBase, GameFlags.Loadout.RequestFailed, true);
    }

    static void QueueLoad(nint exeBase, Player local, nint world, int slot, SavedEquipment?[] slots)
    {
        SavedEquipment equipment = slots[slot] ?? throw new InvalidOperationException("the slot is empty");

        if (Capture(exeBase, local).SameAs(equipment))
        {
            SetEquipped(exeBase, slot);
            EventFlagRepository.Set(exeBase, GameFlags.Loadout.RequestSucceeded, true);
            return;
        }

        // A file saved on another game build may name a weapon this build does not have.
        foreach (SavedWeapon weapon in equipment.Weapons)
            if (!ParamRepository.HasRow(exeBase, Offsets.ParamRepository.EquipParamWeapon, weapon.ItemId) &&
                !ParamRepository.HasRow(exeBase, Offsets.ParamRepository.EquipParamCustomWeapon, weapon.ItemId))
                throw new InvalidOperationException($"weapon {weapon.ItemId} does not exist in this game build");

        nint gameData = PlayerRepository.GetGameData(exeBase, local);
        var request = new PendingLoad(slot);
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

            SavedEquipment previous = EquipmentService.Capture(exeBase, gameData);
            try
            {
                EquipmentService.Apply(exeBase, gameData, requested);
                if (!EquipmentService.Capture(exeBase, gameData).SameAs(requested))
                    throw new InvalidOperationException("the equipment after the load differs from the save");
            }
            catch
            {
                try { EquipmentService.Apply(exeBase, gameData, previous); }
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
    static void LeaveRoundtable(nint exeBase)
    {
        CancelPending();

        if (roundtableWorld == 0)
            return; // already out

        roundtableWorld = 0;
        equippedSlot = -1;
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

    static void CancelPending()
    {
        pendingName?.Dialog.Cancel();
        pendingName = null;
        if (pendingLoad is not null && Interlocked.CompareExchange(ref pendingLoad.Status, LoadCancelled, LoadQueued) == LoadQueued)
            GameThreadService.CancelQueued();
        pendingLoad = null;
    }

    static void ClearRequests(nint exeBase)
    {
        foreach (var (_, firstFlag) in Requests)
            for (uint slot = 0; slot < SlotCount; slot++)
                EventFlagRepository.Set(exeBase, firstFlag + slot, false);
    }
}
