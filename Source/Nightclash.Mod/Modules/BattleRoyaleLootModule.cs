using System.Diagnostics;
using System.Numerics;
using Nightclash.Mod.Models;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Battle Royale loot from a death by another player (re/PROJECT_SCOPE.md §3, Rust build RW-3, MEMORY_MAP §24). When the local
/// player dies and a rival hit them in the last RivalWindowSeconds, their equipped weapons, talismans and pouch goods (not
/// the starting flask, not the game's system goods) are dropped where they fell, with the game's own drop function on the game
/// thread; anyone picks them up. A weapon keeps its upgrade level (it is part of the id). Before the deathmatch the victim then
/// respawns (BattleRoyaleRespawnModule) and, once standing, gets the Nightfarer's starting loadout back (what they held when the
/// match began: the class weapons at +0 and the starting pouch) and loses the dropped talismans and goods; the level stays
/// (Leonardo 2026-12-10). A death by a mob, a fall or the tide drops nothing.
/// [HYPOTHESIS] a drop asked on a client's game is forwarded by the game to the host (MEMORY_MAP §24: the client path exists,
/// not seen live; the Rust build sent it to the host through its own channel). The two-game test shows it.
/// </summary>
public static class BattleRoyaleLootModule
{
    const double RivalWindowSeconds = 30;
    const double DeathSettleSeconds = 0.8;
    const int MaxDropItems = 21;
    /// <summary>Per type, as the game's own record holds them: 6 weapons, 5 talismans, 10 consumables.</summary>
    const int MaxTalismans = 5;
    const int MaxConsumables = 10;

    static bool active;
    static Loadout? startingLoadout;
    static long? deadSince;
    static bool deathHandled;
    static bool loadoutOwed;
    static bool defeatDropped;
    static List<(uint ItemId, uint Handle)> droppedStacks = [];
    static int drops;

    public static void Update(GameSnapshot snapshot)
    {
        Player? local = snapshot.Local;
        bool inMatch = MatchModeModule.Current == MatchMode.BattleRoyale && local is { IsPlayerAtRoundtable: false };
        if (!inMatch)
        {
            if (active)
                Reset();
            return;
        }
        active = true;

        CaptureStartingLoadout(local!);
        WatchDeath(local!);
        GiveStartingLoadoutBack(local!);
    }

    /// <summary>
    /// Once a match: what the player holds when it begins is the Nightfarer's starting loadout.
    /// </summary>
    private static void CaptureStartingLoadout(Player local)
    {
        if (startingLoadout is not null || local.HealthPoints == 0)
            return;

        // Null while the player is still loading or an item is moving right now: asked again next tick.
        if (InventoryRepository.GetPlayerInventory(local) is not { } inventory || LoadoutService.GetLoadout(inventory) is not { } loadout)
            return;
        if (loadout.Weapons.Count == 0)
            return; // not loaded yet
        startingLoadout = loadout;
        Log.Info($"[BR] starting loadout kept: {loadout.Weapons.Count} weapon(s), {loadout.QuickItems.Count} pouch item(s)");
    }

    private static void WatchDeath(Player local)
    {
        if (!local.IsDead || ReviveGuardService.IsPuttingPlayerDownAgain)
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
        if (!IsKilledByRival(sinceRivalHit))
        {
            Log.Info("[BR] died to an enemy, a fall or the tide: nothing drops");
            return;
        }

        drops++;
        loadoutOwed = !BattleRoyaleModule.IsDeathmatch;
        defeatDropped = !loadoutOwed;
        Log.Info($"[BR] killed by a rival (hit {sinceRivalHit:F0} s before): dropping the gear{(loadoutOwed ? ", starting loadout after the respawn" : "")}");
        GameThread.Enqueue(() => DropGear(local));
    }

    /// <summary>
    /// A rival's hit in the last RivalWindowSeconds makes a death that rival's kill (null = no rival hit in this match).
    /// </summary>
    internal static bool IsKilledByRival(double? sinceRivalHit)
    {
        return sinceRivalHit != null && sinceRivalHit.Value <= RivalWindowSeconds;
    }

    /// <summary>
    /// What a player with this inventory drops: the weapons in the hands, the talismans and the consumables in the quick-item slots.
    /// `Talismans`: the stacks to take out of the inventory after the respawn.
    /// </summary>
    internal static (List<(uint ItemId, ushort Count)> Items, List<(uint ItemId, uint Handle)> Talismans) GetDroppedItems(Inventory inventory)
    {
        var items = new List<(uint ItemId, ushort Count)>();
        foreach (Weapon weapon in inventory.Weapons)
        {
            items.Add((weapon.ItemId, 1));
        }

        // Talismans from the inventory (they are removed after the respawn), at most MaxTalismans.
        var talismans = new List<(uint ItemId, uint Handle)>();
        foreach (InventoryItem item in inventory.Items)
        {
            if (talismans.Count >= MaxTalismans)
            {
                break;
            }
            if (item.IsTalisman && item.Quantity > 0)
            {
                items.Add((item.ItemId, 1));
                talismans.Add((item.ItemId, item.Handle));
            }
        }

        // Consumables only from the pouch: the inventory also holds goods the player never sees (the chalices, rows
        // under 10000), which a row filter lets through. A stack in several pouch slots drops once. At most MaxConsumables.
        var pouchHandles = new HashSet<uint>();
        foreach (PouchItem item in inventory.PouchItems)
        {
            if (pouchHandles.Count >= MaxConsumables)
            {
                break;
            }
            bool goods = item.IsGoods && !item.IsFlask && !item.IsSystemGoods;
            if (goods && item.Quantity > 0 && pouchHandles.Add(item.Handle))
            {
                items.Add((item.ItemId, (ushort)Math.Min(item.Quantity, ushort.MaxValue)));
            }
        }

        if (items.Count > MaxDropItems)
        {
            items = items.Take(MaxDropItems).ToList();
        }
        return (items, talismans);
    }

    /// <summary>
    /// GAME THREAD. The local player's weapons, talismans and goods on the ground where they fell.
    /// </summary>
    private static void DropGear(Player local)
    {
        try
        {
            // GetPlayerInventory also reads a dying player, which this drop needs.
            if (InventoryRepository.GetPlayerInventory(local) is not { } inventory)
            {
                Log.Error("[BR] gear drop failed: the player's items could not be read");
                return;
            }

            var drop = GetDroppedItems(inventory);
            List<(uint ItemId, ushort Count)> items = drop.Items;
            if (items.Count == 0)
            {
                Log.Info("[BR] nothing to drop");
                return;
            }

            if (InventoryRepository.DropItems(local, items) is not { } dropped)
            {
                Log.Error("[BR] gear drop failed: no MapItemMan");
                return;
            }
            droppedStacks = drop.Talismans;
            Log.Info($"[BR] dropped {items.Count} item(s) at map 0x{dropped.MapId:X} ({dropped.Position.X:F1}, {dropped.Position.Y:F1}, {dropped.Position.Z:F1}) -> {dropped.GameAnswer:X}: {string.Join(", ", items.Select(i => $"{i.ItemId:X}x{i.Count}"))}");
        }
        catch (Exception error)
        {
            Log.Error($"[BR] gear drop failed: {error.Message}");
        }
    }

    /// <summary>
    /// Once the victim stands again: the starting loadout back, the dropped talismans and goods out of the inventory.
    /// </summary>
    private static void GiveStartingLoadoutBack(Player local)
    {
        if (!loadoutOwed || local.HealthPoints == 0 || local.CombatState != 0)
            return;
        loadoutOwed = false;
        if (startingLoadout is not { } loadout)
        {
            Log.Error("[BR] no starting loadout kept: the player keeps no weapons");
            return;
        }

        List<(uint ItemId, uint Handle)> stacks = droppedStacks;
        GameThread.Enqueue(() =>
        {
            try
            {
                foreach ((uint itemId, uint handle) in stacks)
                {
                    // Read again before each removal: a removal may move the entries after it.
                    InventoryItem? stack = InventoryRepository.GetPlayerInventory(local)?.Items.Find(i => i.Handle == handle && i.ItemId == itemId);
                    if (stack is { Quantity: > 0 })
                        InventoryRepository.RemoveItem(local, stack, stack.Quantity);
                }
                if (!LoadoutService.EquipLoadout(local, loadout))
                    Log.Error("[BR] starting loadout only partly given back: the game refused a step");
                if (!PlayerRepository.BroadcastLocalPlayerData())
                    Log.Error("[BR] the starting loadout could not be sent to the other games");
                Log.Info($"[BR] starting loadout given back ({loadout.Weapons.Count} weapon(s)); {stacks.Count} dropped talisman(s) removed, pouch goods swapped for the loadout");
            }
            catch (Exception error)
            {
                Log.Error($"[BR] starting loadout not given back: {error.Message}");
            }
        });
    }

    static void Reset()
    {
        active = false;
        startingLoadout = null;
        deadSince = null;
        deathHandled = false;
        loadoutOwed = false;
        defeatDropped = false;
        droppedStacks = [];
    }

    /// <summary>
    /// Console `br`: the loot state.
    /// </summary>
    public static string Describe() => $"rival-kill drops {drops}, starting loadout {(startingLoadout is null ? "not kept" : "kept")}";
}
