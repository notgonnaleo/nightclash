using Nightclash.GameApi.UI;
using System.Diagnostics;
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

    static Loadout?[]? slots; // read from the file once, then kept in step with it
    static long roundtableWorld; // the GameSnapshot.WorldId we published the menu in, 0 = not in the Roundtable
    static bool menuPublished;
    static PendingLoad? pendingLoad;
    static PendingName? pendingName;
    static int equippedSlot = -1;
    static long nextEquipmentCheck;
    static int arenaSlot = -1; // the slot the Arena gives: picked at Commence or put on last (-1 = none). Changing the weapons afterwards keeps it.
    static bool arenaLocked; // a match was found: the Arena loadout of this match is lockedArenaLoadout, whatever happens until it ends
    static Loadout? lockedArenaLoadout;
    static int lockedArenaSlot = -1;
    static string? publishedTableRow; // the text last written into the table's "Loadouts" row

    /// <summary>
    /// The slot an Arena match gives (1 to 10), null when none (the starting weapons).
    /// </summary>
    public static int? ArenaSlot
    {
        get
        {
            int slot = arenaLocked ? lockedArenaSlot : arenaSlot;
            return slot >= 0 ? slot + 1 : null;
        }
    }

    /// <summary>
    /// Any thread: the player has at least one saved loadout (so Commence on an Arena card asks which one).
    /// </summary>
    public static bool HasSavedLoadouts
    {
        get
        {
            Loadout?[]? saved = slots;
            return saved != null && saved.Any(slot => slot != null);
        }
    }

    /// <summary>
    /// The saved loadout an Arena match gives, as loadouts.json holds it. Once a match is found it is the one of that moment until
    /// the match ends. Null when none (the starting weapons).
    /// </summary>
    public static Loadout? GetArenaLoadout()
    {
        return arenaLocked ? lockedArenaLoadout : GetSelectedLoadout();
    }

    /// <summary>
    /// The saved loadout selected for the next Arena or Free-for-All match, null for the starting weapons.
    /// </summary>
    static Loadout? GetSelectedLoadout()
    {
        Loadout?[]? saved = slots;
        if (arenaSlot < 0 || saved == null)
        {
            return null;
        }
        return saved[arenaSlot];
    }

    /// <summary>
    /// The selected loadout in words: "2. Bleed build", or "Starting weapons".
    /// </summary>
    public static string GetSelectedLoadoutText()
    {
        return GetArenaChoiceText(arenaSlot, GetSelectedLoadout());
    }

    /// <summary>
    /// The list Commence on an Arena card opens before the search, and the "Loadout" row of a room: every saved loadout, then the
    /// starting weapons. A row sets the Arena slot and runs `picked`; backing out runs `cancelled`.
    /// </summary>
    public static Menu GetArenaLoadoutMenu(Action picked, Action cancelled)
    {
        const string CurrentMark = "  ·  current";
        var menu = new Menu("CHOOSE YOUR ARENA LOADOUT") { Cancelled = cancelled };
        Loadout?[] saved = slots ?? [];
        for (int slot = 0; slot < saved.Length; slot++)
        {
            Loadout? loadout = saved[slot];
            if (loadout == null)
            {
                continue;
            }
            int chosen = slot;
            string name = string.IsNullOrWhiteSpace(loadout.Name) ? $"Loadout {slot + 1}" : loadout.Name;
            menu.Add(new Button($"{slot + 1}. {name}{(slot == arenaSlot ? CurrentMark : "")}", () =>
            {
                UpdateArenaSlot(chosen);
                picked();
            }));
        }
        menu.Add(new Button($"Starting weapons{(arenaSlot < 0 ? CurrentMark : "")}", () =>
        {
            UpdateArenaSlot(-1);
            picked();
        }));
        return menu;
    }

    /// <summary>
    /// The Arena choice in words: "2. Bleed build", or "Starting weapons".
    /// </summary>
    internal static string GetArenaChoiceText(int slot, Loadout? loadout)
    {
        if (slot < 0 || loadout == null)
        {
            return LoadoutMenuText.StartingWeaponsName;
        }
        string name = string.IsNullOrWhiteSpace(loadout.Name) ? LoadoutMenuText.DefaultName : loadout.Name.Trim();
        return $"{slot + 1}. {name}";
    }

    /// <summary>
    /// Writes the selected loadout into the table's "Loadouts" row, when it changed.
    /// </summary>
    static void PublishTableRow()
    {
        string label = LoadoutMenuText.TableRowLabel(GetSelectedLoadoutText());
        if (label == publishedTableRow)
        {
            return;
        }
        if (TextRepository.UpdateText(TalkTextCategory, LoadoutMenuText.TableRowId, LoadoutMenuText.TableRowPrefix, label))
        {
            publishedTableRow = label;
        }
    }

    static void UpdateArenaSlot(int slot)
    {
        arenaSlot = slot;
        menuPublished = false; // the loadout menu marks the selected one
        Log.Info($"[LOADOUT] Arena loadout: {(slot < 0 ? "the starting weapons" : $"slot {slot + 1}")}");
    }

    /// <summary>
    /// Every tick: a found match locks the Arena loadout until the match ends (the expedition start swaps the weapons, and nothing
    /// done during the departure changes this match's loadout). A room's match locks it when it departs: until then its players are
    /// at the Roundtable getting ready, and may still change it.
    /// </summary>
    static void UpdateArenaLock()
    {
        var activity = MatchmakingModule.Activity;
        bool matched = activity != null && activity.Value.Matched && !MatchmakingModule.WaitsForReady;
        if (matched == arenaLocked)
        {
            return;
        }
        lockedArenaLoadout = matched ? GetArenaLoadout() : null;
        lockedArenaSlot = matched && lockedArenaLoadout != null ? arenaSlot : -1;
        arenaLocked = matched;
        if (matched)
        {
            Log.Info($"[LOADOUT] match found: Arena loadout locked ({(lockedArenaSlot < 0 ? "the starting weapons" : $"slot {lockedArenaSlot + 1}")})");
            if (activity != null && activity.Value.Mode != MatchMode.BattleRoyale)
            {
                ToastRepository.ShowToast($"Your loadout: {GetArenaChoiceText(lockedArenaSlot, lockedArenaLoadout)}");
            }
        }
    }

    /// <summary>
    /// What a loadout put on now is for: an Arena or Free-for-All match this player searches for, or the one of their room.
    /// </summary>
    static bool HasArenaMatchAhead()
    {
        if (arenaLocked)
        {
            return false;
        }
        CustomRoom? room = CustomRoomModule.Current;
        if (room != null)
        {
            return room.Mode.Match != MatchMode.BattleRoyale;
        }
        var activity = MatchmakingModule.Activity;
        return activity != null && activity.Value.Mode != MatchMode.BattleRoyale;
    }

    /// <summary>
    /// "Loadout created.", or "Loadout created: your match uses it." with a match ahead that gives it.
    /// </summary>
    internal static string GetSelectedToast(string done, bool hasMatchAhead)
    {
        return hasMatchAhead ? $"{done}: your match uses it." : $"{done}.";
    }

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

    public static void Update(GameSnapshot session)
    {
        UpdateArenaLock();
        Player? local = session.Local;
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
                EventFlagRepository.UpdateFlag(flag, false);

            roundtableWorld = world;
            equippedSlot = -1;
            menuPublished = false;
            publishedTableRow = null;
            Log.Info("[LOADOUT] Roundtable detected");
        }

        if (slots is null)
        {
            try
            {
                slots = LoadoutRepository.ReadAll(SlotCount);
                LoadoutBackupModule.UpdateBackup(slots);
            }
            catch
            {
                EventFlagRepository.UpdateFlag(GameFlags.Loadout.MenuReady, false); // a broken file hides Save and Load
                throw;
            }
        }

        CheckEquipped(local, slots);
        PublishMenu(slots);
        PublishTableRow();
        ReplyWhenLoadDone();
        ReplyWhenNameDone(local);
        HandleOneRequest(local, world, slots!);
    }

    /// <summary>
    /// Publishes the current labels and occupancy before the dialogue can open the library.
    /// </summary>
    static void PublishMenu(Loadout?[] slots)
    {
        if (menuPublished)
            return;

        long started = Stopwatch.GetTimestamp();
        for (int slot = 0; slot < SlotCount; slot++)
        {
            string name = slots[slot] is { } saved ? saved.Name?.Trim() ?? LoadoutMenuText.DefaultName : LoadoutMenuText.EmptyName;
            PublishSlotName(slot, name, slot == arenaSlot);
            EventFlagRepository.UpdateFlag(GameFlags.Loadout.FirstEquippedSlot + (uint)slot, slot == equippedSlot && slot == arenaSlot);

            EventFlagRepository.UpdateFlag(GameFlags.Loadout.FirstOccupiedSlot + (uint)slot, slots[slot] is not null);
        }

        TextRepository.UpdateText(TalkTextCategory, LoadoutMenuText.StartingWeaponsRowId,
            prefix: LoadoutMenuText.StartingWeaponsName, newText: LoadoutMenuText.StartingWeaponsLabel(selected: arenaSlot < 0));

        PublishMenuTitles(slots);
        EventFlagRepository.UpdateFlag(GameFlags.Loadout.MenuReady, true);
        menuPublished = true;
        Log.Info($"[LOADOUT] menu published in {Stopwatch.GetElapsedTime(started).TotalMilliseconds:F1} ms");
    }

    static void PublishSlotName(int slot, string name, bool selected)
    {
        // Only a label of this slot reserved by the current game-data build; identical labels are left alone.
        TextRepository.UpdateText(TalkTextCategory, LoadoutMenuText.FirstSavedSlotId + slot,
            prefix: LoadoutMenuText.SlotPrefix(slot + 1), newText: LoadoutMenuText.SavedLabel(slot + 1, name, selected));
    }

    /// <summary>
    /// The texts at the top of the loadout menus: in a loadout's menu its name and "2 weapons · 3 pouch slots" (with
    /// "Selected" in front for the one the next match gives), and in the slot list "3 of 10 saved".
    /// </summary>
    static void PublishMenuTitles(Loadout?[] slots)
    {
        var headers = new LoadoutMenuHeader?[slots.Length];
        int saved = 0;
        for (int slot = 0; slot < slots.Length; slot++)
        {
            if (slots[slot] is not { } loadout)
            {
                continue; // an empty slot
            }

            saved++;
            headers[slot] = GetMenuHeader(loadout, slot == arenaSlot);
        }

        SideMenuTitleService.UpdateLoadoutHeaders(headers, $"{saved} of {slots.Length} saved");
    }

    /// <summary>
    /// The name and the summary line of a loadout's menu.
    /// </summary>
    internal static LoadoutMenuHeader GetMenuHeader(Loadout loadout, bool isSelected)
    {
        string name = loadout.Name?.Trim() ?? LoadoutMenuText.DefaultName;
        string weapons = loadout.Weapons.Count == 1 ? "1 weapon" : $"{loadout.Weapons.Count} weapons";
        string pouch = loadout.QuickItems.Count == 1 ? "1 pouch slot" : $"{loadout.QuickItems.Count} pouch slots";
        string summary = isSelected ? $"Selected  ·  {weapons}  ·  {pouch}" : $"{weapons}  ·  {pouch}";
        return new LoadoutMenuHeader { Title = name, Summary = summary };
    }

    /// <summary>
    /// The line shown while the player reviews their edits to a saved loadout: "1 weapon slot changed · Pouch unchanged".
    /// </summary>
    internal static string GetReviewSummary(Loadout saved, Loadout draft)
    {
        const int HandSlotCount = 6;
        int changedHands = 0;
        for (uint handSlot = 0; handSlot < HandSlotCount; handSlot++)
        {
            // Records: two weapons with the same values are equal, and an empty hand on both sides is equal too.
            LoadoutWeapon? before = saved.Weapons.Find(weapon => weapon.HandSlot == handSlot);
            LoadoutWeapon? after = draft.Weapons.Find(weapon => weapon.HandSlot == handSlot);
            if (before != after)
            {
                changedHands++;
            }
        }

        string weapons = changedHands switch
        {
            0 => "Weapons unchanged",
            1 => "1 weapon slot changed",
            _ => $"{changedHands} weapon slots changed",
        };
        string pouch = saved.QuickItems.SequenceEqual(draft.QuickItems) ? "Pouch unchanged" : "Pouch changed";
        return $"{weapons}  ·  {pouch}";
    }

    /// <summary>
    /// Answers the dialogue once the game thread finished the load, or cancels it when it waited too long.
    /// </summary>
    static void ReplyWhenLoadDone()
    {
        if (pendingLoad is null)
            return;

        int status = Volatile.Read(ref pendingLoad.Status);
        if (status == LoadQueued && Stopwatch.GetElapsedTime(pendingLoad.QueuedAt) > LoadTimeout)
        {
            if (Interlocked.CompareExchange(ref pendingLoad.Status, LoadCancelled, LoadQueued) == LoadQueued)
            {
                GameThread.CancelQueued();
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
            ToastRepository.ShowToast(GetSelectedToast("Loadout equipped", HasArenaMatchAhead()));
        }
        EventFlagRepository.UpdateFlag(status == LoadSucceeded ? GameFlags.Loadout.RequestSucceeded : GameFlags.Loadout.RequestFailed, true);
        pendingLoad = null;
    }

    static void CheckEquipped(Player local, Loadout?[] currentSlots)
    {
        if (equippedSlot < 0 || pendingLoad is not null || Environment.TickCount64 < nextEquipmentCheck)
            return;

        nextEquipmentCheck = Environment.TickCount64 + 400;
        Loadout? current = GetCurrentLoadout(local);
        if (current is null)
            return; // the inventory is changing right now: check again next time

        if (currentSlots[equippedSlot] is not { } saved || !LoadoutService.IsSameLoadout(current, saved))
            SetEquipped(-1);
    }

    static void SetEquipped(int slot)
    {
        if (slot >= 0 && slot != arenaSlot)
        {
            menuPublished = false; // the menu marks the selected one
            arenaSlot = slot; // put on: the Arena's slot from now on (taking it off by a change of weapons does not undo this)
        }
        if (equippedSlot != slot)
        {
            equippedSlot = slot;
            menuPublished = false;
        }
        PublishMenu(slots!);
    }

    static void HandleOneRequest(Player local, long world, Loadout?[] slots)
    {
        if (pendingLoad is not null || pendingName is not null)
            return;

        if (EventFlagRepository.IsFlagOn(GameFlags.Loadout.StartingWeaponsRequest) == true)
        {
            EventFlagRepository.UpdateFlag(GameFlags.Loadout.StartingWeaponsRequest, false);
            UpdateArenaSlot(-1);
            PublishMenu(slots); // before the answer: the menu opens again at once
            EventFlagRepository.UpdateFlag(GameFlags.Loadout.RequestSucceeded, true);
            ToastRepository.ShowToast(GetSelectedToast("Starting weapons selected", HasArenaMatchAhead()));
            return;
        }

        foreach (var (action, firstFlag) in Requests)
        {
            for (int slot = 0; slot < SlotCount; slot++)
            {
                uint flag = firstFlag + (uint)slot;
                if (EventFlagRepository.IsFlagOn(flag) != true)
                    continue;

                EventFlagRepository.UpdateFlag(flag, false);
                try
                {
                    Loadout? existing = slots[slot];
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
                            Loadout current = RequireCurrentLoadout(local);
                            SaveSlot(slot, new Loadout { Name = existing!.Name, Weapons = current.Weapons, QuickItems = current.QuickItems },
                                "Changes saved", equipped: true);
                            break;
                        case Operation.Delete:
                            SaveSlot(slot, null, "Loadout deleted");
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

    static void OpenNameDialog(int slot, Operation action, Loadout? existing)
    {
        if (EventFlagRepository.IsFlagOn(GameFlags.Loadout.NameRequestActive) != true)
            return;

        string? initialName = action == Operation.Rename ? existing?.Name ?? LoadoutMenuText.DefaultName : null;
        pendingName = new PendingName(slot, action, new LoadoutNameDialog(initialName));
    }

    static void ReplyWhenNameDone(Player local)
    {
        if (pendingName is not { } request)
            return;

        if (EventFlagRepository.IsFlagOn(GameFlags.Loadout.NameRequestActive) == false) // unreadable: the dialog stays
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
                EventFlagRepository.UpdateFlag(GameFlags.Loadout.RequestCancelled, true);
                return;
            }

            bool create = request.Action == Operation.Create;
            Loadout loadout = create
                ? RequireCurrentLoadout(local)
                : slots![request.Slot] ?? throw new InvalidOperationException("The loadout has been removed.");
            SaveSlot(request.Slot, new Loadout { Name = name, Weapons = loadout.Weapons, QuickItems = loadout.QuickItems },
                create ? "Loadout created" : "Loadout renamed", equipped: create);
        }
        catch (Exception error)
        {
            FailRequest(request.Slot, request.Action, error);
        }
    }

    /// <summary>
    /// What the player wears right now as a loadout, or null when the inventory is changing right now.
    /// </summary>
    static Loadout? GetCurrentLoadout(Player player)
    {
        Inventory? inventory = InventoryRepository.GetPlayerInventory(player);
        return inventory is null ? null : LoadoutService.GetLoadout(inventory);
    }

    /// <summary>
    /// For a menu request that cannot wait for the next tick: a read caught mid-change fails the request (the player
    /// sees "failed" and can try again).
    /// </summary>
    static Loadout RequireCurrentLoadout(Player player) =>
        GetCurrentLoadout(player) ?? throw new InvalidOperationException("the inventory is changing right now");

    static void ReviewEdits(Player local, Loadout saved)
    {
        Loadout draft = RequireCurrentLoadout(local);
        bool changed = !LoadoutService.IsSameLoadout(draft, saved);
        SideMenuTitleService.UpdateReviewSummary(GetReviewSummary(saved, draft));
        EventFlagRepository.UpdateFlag(GameFlags.Loadout.EditHasChanges, changed);
        EventFlagRepository.UpdateFlag(GameFlags.Loadout.RequestSucceeded, true);
    }

    static void SaveSlot(int slot, Loadout? loadout, string done, bool equipped = false)
    {
        var updated = (Loadout?[])slots!.Clone();
        updated[slot] = loadout;
        Loadout? previous = slots[slot];
        if (loadout is null || previous is null || loadout.Name != previous.Name || !LoadoutService.IsSameLoadout(loadout, previous))
        {
            LoadoutRepository.WriteAll(updated);
            slots = updated;
            LoadoutBackupModule.UpdateBackup(updated);
        }
        if (equipped)
        {
            equippedSlot = slot;
            arenaSlot = slot;
        }
        else if (loadout is null)
        {
            equippedSlot = GetSlotAfterDelete(equippedSlot, slot);
            arenaSlot = GetSlotAfterDelete(arenaSlot, slot);
        }
        menuPublished = false;
        PublishMenu(updated);
        EventFlagRepository.UpdateFlag(GameFlags.Loadout.RequestSucceeded, true);
        ToastRepository.ShowToast(GetSelectedToast(done, equipped && HasArenaMatchAhead()));
    }

    /// <summary>
    /// The equipped slot, or the Arena's, once `deletedSlot` is empty: -1 (none) when it was that one.
    /// </summary>
    internal static int GetSlotAfterDelete(int slot, int deletedSlot)
    {
        return slot == deletedSlot ? -1 : slot;
    }

    static void FailRequest(int slot, Operation action, Exception error)
    {
        Log.Error($"[LOADOUT] slot {slot + 1} {action} failed: {error}");
        EventFlagRepository.UpdateFlag(GameFlags.Loadout.RequestFailed, true);
    }

    static void QueueLoad(Player local, long world, int slot, Loadout?[] slots)
    {
        Loadout loadout = slots[slot] ?? throw new InvalidOperationException("the slot is empty");

        if (GetCurrentLoadout(local) is { } current && LoadoutService.IsSameLoadout(current, loadout))
        {
            bool isNewChoice = slot != arenaSlot;
            SetEquipped(slot);
            EventFlagRepository.UpdateFlag(GameFlags.Loadout.RequestSucceeded, true);
            if (isNewChoice)
            {
                ToastRepository.ShowToast(GetSelectedToast("Loadout equipped", HasArenaMatchAhead()));
            }
            return;
        }

        // A file saved on another game build may name a weapon this build does not have.
        foreach (LoadoutWeapon weapon in loadout.Weapons)
            if (!ParamRepository.WeaponExists(weapon.ItemId))
                throw new InvalidOperationException($"weapon {weapon.ItemId} does not exist in this game build");

        var request = new PendingLoad(slot);
        pendingLoad = request;
        GameThread.Enqueue(() => ApplyLoad(request, world, local, loadout));
        Log.Info($"[LOADOUT] load slot {slot + 1} queued for the game thread");
    }

    /// <summary>
    /// GAME THREAD. Replaces the loadout; if the result does not match the save, puts the old loadout back.
    /// </summary>
    static void ApplyLoad(PendingLoad request, long world, Player queuedFor, Loadout requested)
    {
        if (Interlocked.CompareExchange(ref request.Status, LoadRunning, LoadQueued) != LoadQueued)
            return; // cancelled before the game thread got to it

        try
        {
            // The job can run a while after it was queued: it must still be the same character (same Handle) in the
            // same Roundtable visit.
            GameSnapshot session = GameSnapshotRepository.GetGameSnapshot();
            Player? local = session.Local;
            if (local is null || !local.IsPlayerAtRoundtable || local.Handle != queuedFor.Handle || session.WorldId != world)
                throw new InvalidOperationException("the player left the Roundtable");

            Loadout previous = RequireCurrentLoadout(local);
            bool loaded = LoadoutService.EquipLoadout(local, requested) &&
                GetCurrentLoadout(local) is { } result && LoadoutService.IsSameLoadout(result, requested);
            if (!loaded)
            {
                // Put the old loadout back, so a half-done load never leaves the player without their weapons.
                if (!LoadoutService.EquipLoadout(local, previous))
                    Log.Error("[LOADOUT] rollback failed: the old loadout could not be put back");
                throw new InvalidOperationException("the loadout after the load differs from the save");
            }

            Volatile.Write(ref request.Status, LoadSucceeded);
            Log.Info("[LOADOUT] load done");
            PlayerEventsModule.AddPlayerEvent(PlayerEventType.LoadoutLoaded, slot: request.Slot + 1);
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
            EventFlagRepository.UpdateFlag(GameFlags.Loadout.MenuReady, false);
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
            GameThread.CancelQueued();
        pendingLoad = null;
    }

    static void ClearRequests()
    {
        foreach (var (_, firstFlag) in Requests)
            for (uint slot = 0; slot < SlotCount; slot++)
                EventFlagRepository.UpdateFlag(firstFlag + slot, false);
        EventFlagRepository.UpdateFlag(GameFlags.Loadout.StartingWeaponsRequest, false);
    }
}
