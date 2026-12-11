using System.Diagnostics;
using Nightclash.Mod.Game;
using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Battle Royale loot from a death by another player (re/PROJECT_SCOPE.md §3, Rust build RW-3, MEMORY_MAP §24). When the local
/// player dies and a rival hit them in the last RivalWindowSeconds, their equipped weapons, talismans and pouch goods (not
/// the starting flask, not the game's system goods) are dropped where they fell, with the game's own drop function on the game
/// thread; anyone picks them up. A weapon keeps its upgrade level (it is part of the id). Before the deathmatch the victim then
/// respawns (BattleRoyaleRespawnModule) and, once standing, gets the Nightfarer's starting kit back (what they held when the
/// match began: the class weapons at +0 and the starting pouch) and loses the dropped talismans and goods; the level stays
/// (Leonardo 2026-12-10). A death by a mob, a fall or the tide drops nothing.
/// [HYPOTHESIS] a drop asked on a client's game is forwarded by the game to the host (MEMORY_MAP §24: the client path exists,
/// not seen live; the Rust build sent it to the host through its own channel). The two-game test shows it.
/// </summary>
public static unsafe class BattleRoyaleLootModule
{
    const double RivalWindowSeconds = 30;
    const double DeathSettleSeconds = 0.8;
    const int MaxDropItems = 21;
    /// <summary>Per kind, as the game's own record holds them: 6 weapons, 5 talismans, 10 consumables.</summary>
    const int MaxTalismans = 5;
    const int MaxConsumables = 10;

    static bool active;
    static SavedEquipment? startingKit;
    static long? deadSince;
    static bool deathHandled;
    static bool kitOwed;
    static bool defeatDropped;
    static List<(uint ItemId, uint Handle)> droppedStacks = [];
    static int drops;

    public static void Update(nint exeBase, List<Player> players)
    {
        Player? local = players.Find(p => p.IsLocalPlayer);
        bool inMatch = MatchModeModule.Current == MatchMode.BattleRoyale && local is { IsPlayerAtRoundtable: false };
        if (!inMatch)
        {
            if (active)
                Reset();
            return;
        }
        active = true;

        CaptureStartingKit(exeBase, local!);
        WatchDeath(exeBase, local!);
        GiveKitBack(exeBase, local!);
    }

    /// <summary>
    /// Once a match: what the player holds when it begins is the Nightfarer's starting kit.
    /// </summary>
    static void CaptureStartingKit(nint exeBase, Player local)
    {
        if (startingKit is not null || local.HealthPoints == 0)
            return;
        try
        {
            nint gameData = PlayerRepository.GetGameData(exeBase, local);
            SavedEquipment kit = EquipmentService.Capture(exeBase, gameData);
            if (kit.Weapons.Count == 0)
                return; // not loaded yet
            startingKit = kit;
            Log.Info($"[BR] starting kit kept: {kit.Weapons.Count} weapon(s), {kit.QuickItems.Count} pouch item(s)");
        }
        catch (Exception)
        {
            // the player is still loading
        }
    }

    static void WatchDeath(nint exeBase, Player local)
    {
        if (!local.IsDead || BattleRoyaleCombatModule.RedowningLocal)
        {
            deadSince = null;
            deathHandled = false;
            return;
        }

        deadSince ??= Stopwatch.GetTimestamp();
        if (deathHandled || Stopwatch.GetElapsedTime(deadSince.Value).TotalSeconds < DeathSettleSeconds)
            return;
        deathHandled = true;

        // A deathmatch defeat drops once: the held-dead body can read alive for a moment and die again (2026-12-10 log:
        // the same 8 items dropped twice, 8 s apart).
        if (defeatDropped)
            return;

        double? sinceRivalHit = BattleRoyaleCombatModule.SecondsSinceRivalHit;
        if (sinceRivalHit is not { } seconds || seconds > RivalWindowSeconds)
        {
            Log.Info("[BR] died to an enemy, a fall or the tide: nothing drops");
            return;
        }

        drops++;
        kitOwed = !BattleRoyaleModule.IsDeathmatch;
        defeatDropped = !kitOwed;
        Log.Info($"[BR] killed by a rival (hit {seconds:F0} s before): dropping the gear{(kitOwed ? ", starting kit after the respawn" : "")}");
        nint address = local.Address;
        GameThreadService.Enqueue(() => DropGear(exeBase, address));
    }

    /// <summary>
    /// GAME THREAD. The local player's weapons, talismans and goods on the ground where they fell.
    /// </summary>
    static void DropGear(nint exeBase, nint localAddress)
    {
        try
        {
            nint gameData = GameMemory.Read<nint>(localAddress + Offsets.Character.GameData);
            var items = new List<(uint Id, ushort Count)>();
            foreach (HandWeapon weapon in InventoryRepository.GetHandWeapons(exeBase, gameData))
                items.Add((weapon.ItemId, 1));

            // Talismans from the inventory (they are removed after the respawn), at most MaxTalismans.
            var stacks = new List<(uint, uint)>();
            foreach (InventoryItem item in InventoryRepository.GetInventory(gameData))
            {
                if (stacks.Count >= MaxTalismans)
                    break;
                if (SavedEquipment.IsTalisman(item.ItemId) && item.Quantity > 0)
                {
                    items.Add((item.ItemId, 1));
                    stacks.Add((item.ItemId, item.Handle));
                }
            }

            // Consumables only from the pouch: the inventory also holds goods the player never sees (the chalices, rows
            // under 10000), which a row filter lets through. A stack in several pouch slots drops once. At most MaxConsumables.
            var pouchHandles = new HashSet<uint>();
            foreach (PouchItem item in InventoryRepository.GetPouchItems(gameData))
            {
                if (pouchHandles.Count >= MaxConsumables)
                    break;
                bool goods = SavedEquipment.IsGoods(item.ItemId) && !SavedEquipment.IsFlask(item.ItemId) && !SavedEquipment.IsSystemGoods(item.ItemId);
                if (goods && item.Quantity > 0 && pouchHandles.Add(item.Handle))
                    items.Add((item.ItemId, (ushort)Math.Min(item.Quantity, ushort.MaxValue)));
            }
            if (items.Count > MaxDropItems)
                items = items.Take(MaxDropItems).ToList();
            if (items.Count == 0)
            {
                Log.Info("[BR] nothing to drop");
                return;
            }

            nint mapItemManager = GameMemory.Read<nint>(exeBase + Offsets.Executable.MapItemManager);
            if (mapItemManager == 0)
                throw new InvalidOperationException("no MapItemMan");

            var getMap = (delegate* unmanaged<nint, uint*, uint*>)(exeBase + Offsets.GameFunctions.CharacterMapId);
            var getPosition = (delegate* unmanaged<nint, float*, float*>)(exeBase + Offsets.GameFunctions.CharacterBlockPosition);
            var makeEntry = (delegate* unmanaged<byte*, uint*, ushort, nint>)(exeBase + Offsets.GameFunctions.ItemDropEntry);
            var drop = (delegate* unmanaged<nint, ulong*, float*, uint*, float, ulong>)(exeBase + Offsets.GameFunctions.ItemDrop);

            uint mapOut = 0;
            float* positionOut = stackalloc float[3];
            uint map = *getMap(localAddress, &mapOut);
            float* position = getPosition(localAddress, positionOut);
            float* place = stackalloc float[3] { position[0], position[1], position[2] };

            byte* entries = stackalloc byte[items.Count * Offsets.ItemDropEntry.Size];
            new Span<byte>(entries, items.Count * Offsets.ItemDropEntry.Size).Clear();
            for (int index = 0; index < items.Count; index++)
            {
                uint id = items[index].Id;
                makeEntry(entries + index * Offsets.ItemDropEntry.Size, &id, items[index].Count);
            }

            // Vector header: [0] unused, [1] begin, [2] end, [3] capacity end. The function does not take ownership.
            ulong begin = (ulong)entries, end = begin + (ulong)(items.Count * Offsets.ItemDropEntry.Size);
            ulong* vector = stackalloc ulong[4] { 0, begin, end, end };
            ulong result = drop(mapItemManager, vector, place, &map, 0f);

            droppedStacks = stacks;
            Log.Info($"[BR] dropped {items.Count} item(s) at map 0x{map:X} ({place[0]:F1}, {place[1]:F1}, {place[2]:F1}) -> {result:X}: {string.Join(", ", items.Select(i => $"{i.Id:X}x{i.Count}"))}");
        }
        catch (Exception error)
        {
            Log.Error($"[BR] gear drop failed: {error.Message}");
        }
    }

    /// <summary>
    /// Once the victim stands again: the starting kit back, the dropped talismans and goods out of the inventory.
    /// </summary>
    static void GiveKitBack(nint exeBase, Player local)
    {
        if (!kitOwed || local.HealthPoints == 0 || local.CombatState != 0)
            return;
        kitOwed = false;
        if (startingKit is not { } kit)
        {
            Log.Error("[BR] no starting kit kept: the player keeps no weapons");
            return;
        }

        nint address = local.Address;
        List<(uint ItemId, uint Handle)> stacks = droppedStacks;
        GameThreadService.Enqueue(() =>
        {
            try
            {
                nint gameData = GameMemory.Read<nint>(address + Offsets.Character.GameData);
                InventoryRepository.EnsureGameFunctions(exeBase);
                foreach ((uint itemId, uint handle) in stacks)
                {
                    // Read again before each removal: a removal may move the entries after it.
                    List<InventoryItem> inventory = InventoryRepository.GetInventory(gameData);
                    int index = inventory.FindIndex(i => i.Handle == handle && i.ItemId == itemId);
                    if (index >= 0 && inventory[index].Quantity > 0)
                        InventoryRepository.RemoveItem(exeBase, gameData, (uint)index, inventory[index].Quantity);
                }
                EquipmentService.Apply(exeBase, gameData, kit);
                PlayerRepository.SendPlayerData(exeBase);
                Log.Info($"[BR] starting kit given back ({kit.Weapons.Count} weapon(s)); {stacks.Count} dropped talisman(s) removed, pouch goods swapped for the kit");
            }
            catch (Exception error)
            {
                Log.Error($"[BR] starting kit not given back: {error.Message}");
            }
        });
    }

    static void Reset()
    {
        active = false;
        startingKit = null;
        deadSince = null;
        deathHandled = false;
        kitOwed = false;
        defeatDropped = false;
        droppedStacks = [];
    }

    /// <summary>
    /// Console `br`: the loot state.
    /// </summary>
    public static string Describe() => $"rival-kill drops {drops}, starting kit {(startingKit is null ? "not kept" : "kept")}";
}
