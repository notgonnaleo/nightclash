using Nightclash.Mod.Models;
using Nightclash.Mod.Services;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The Arena loadout: the saved loadout the player put on last at the Roundtable (LoadoutModule.GetArenaLoadout, from loadouts.json)
/// is given in the arena, every weapon at the highest upgrade its rarity allows, at level 15 with HP / FP full. What the player wears
/// does not count (Leonardo 2026-12-21): weapons taken at the Sparring Grounds and never saved in a slot stay behind. With no slot put
/// on, the player keeps what the expedition start handed out (the Nightfarer's starting weapons), upgraded the same way, and is told.
/// </summary>
public static class ArenaLoadoutModule
{
    const int ArenaLevel = 15;

    static bool noLoadoutTold; // the "no loadout" line was shown this match
    static long loadoutQueuedAtMs; // when the last loadout was queued, 0 = it was given (written by both threads, always Volatile)
    static uint heldMaxHp; // the max HP level 15 gave in this match, 0 = not given yet (written by both threads)
    static long lastHoldMs;

    /// <summary>
    /// Main loop, while the rounds are played: when the level slipped (not 15, or the max HP below what level 15 gave)
    /// it is set again on the game thread, at most every 3 seconds, with no heal (a fight may be on).
    /// </summary>
    public static void KeepArenaLevel(Player local)
    {
        const long HoldLevelEveryMs = 3000;
        uint held = Volatile.Read(ref heldMaxHp);
        long now = Environment.TickCount64;
        if (held == 0 || now - lastHoldMs < HoldLevelEveryMs)
            return;

        if (local.Stats is not { } stats)
            return;

        if (!HasLevelSlipped(stats, held))
            return;

        lastHoldMs = now;
        Log.Info($"[ARENA-LOADOUT] level slipped (level {stats.Level}, max HP {stats.MaxHealthPoints}, held {held}): level {ArenaLevel} again");
        GameThread.Enqueue(() =>
        {
            try
            {
                if (!PlayerRepository.UpdateLevel(local, ArenaLevel) || !PlayerRepository.BroadcastLocalPlayerLevel(ArenaLevel) || !PlayerRepository.BroadcastLocalPlayerData())
                    Log.Error("[ARENA-LOADOUT] level hold failed");
            }
            catch (Exception error)
            {
                Log.Error($"[ARENA-LOADOUT] level hold failed: {error}");
            }
        });
    }

    /// <summary>
    /// The player is not at the Arena's level any more, or has less max HP than it gave them (`heldMaxHp`).
    /// </summary>
    internal static bool HasLevelSlipped(Stats stats, uint heldMaxHp)
    {
        return stats.Level != ArenaLevel || stats.MaxHealthPoints < heldMaxHp;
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
    /// Out of the rounds: no level hold until the next SetLevel.
    /// </summary>
    public static void StopKeepingArenaLevel() => Volatile.Write(ref heldMaxHp, 0);

    /// <summary>
    /// The loadout is on its way and not given yet (a round should not start before it: the level and the heal come with it).
    /// After 5 seconds nobody waits for it any more.
    /// </summary>
    public static bool IsArenaLoadoutPending
    {
        get
        {
            const long LoadoutWaitMs = 5000;
            long queuedAt = Volatile.Read(ref loadoutQueuedAtMs);
            return queuedAt != 0 && Environment.TickCount64 - queuedAt < LoadoutWaitMs;
        }
    }

    /// <summary>
    /// Main loop, every tick: back at the Roundtable the next match tells again when no loadout was put on.
    /// </summary>
    public static void Update(GameSnapshot session)
    {
        Player? local = session.Local;
        if (local != null && local.IsPlayerAtRoundtable)
        {
            noLoadoutTold = false;
        }
    }

    /// <summary>
    /// The player stands in the arena: on the game thread, level 15, the loadout at max upgrade, the new equipment sent to the
    /// other games, then HP / FP and the flasks refilled. With no loadout put on, the weapons the player holds now (the starting
    /// weapons) are upgraded. Also between Arena rounds: it gives back the used consumables and undoes any level change.
    /// </summary>
    public static void GiveArenaLoadout(Player local)
    {
        Volatile.Write(ref loadoutQueuedAtMs, Environment.TickCount64);
        Loadout? chosenLoadout = LoadoutModule.GetArenaLoadout();
        GameThread.Enqueue(() => GiveArenaLoadoutOnGameThread(local, chosenLoadout));
        if (chosenLoadout != null)
        {
            Log.Info($"[ARENA-LOADOUT] loadout queued for the game thread (slot {LoadoutModule.ArenaSlot}: {LoadoutService.Describe(chosenLoadout)})");
            return;
        }

        Log.Info("[ARENA-LOADOUT] loadout queued for the game thread (no loadout put on: the starting weapons)");
        if (!noLoadoutTold)
        {
            ToastRepository.ShowToast("No loadout chosen: starting weapons. Load one at the Roundtable.");
            noLoadoutTold = true;
        }
    }

    /// <summary>
    /// GAME THREAD. Gives the loadout: level 15, the weapons at max upgrade, sent to the other games, then HP / FP and flasks refilled.
    /// </summary>
    static void GiveArenaLoadoutOnGameThread(Player queuedFor, Loadout? queuedLoadout)
    {
        try
        {
            // The job can run a little after it was queued: it must still be the same character (same Handle).
            Player? local = GameSnapshotRepository.GetGameSnapshot().Local;
            if (local is null || local.Handle != queuedFor.Handle)
                throw new InvalidOperationException("the local player changed before the loadout was applied");

            if (!PlayerRepository.UpdateLevel(local, ArenaLevel))
                throw new InvalidOperationException("the level could not be set");

            // Before the equipment: the other games set the player's starting weapon to the level's upgrade when they get it.
            if (!PlayerRepository.BroadcastLocalPlayerLevel(ArenaLevel))
                Log.Error("[ARENA-LOADOUT] the new level could not be sent to the other games");

            // The new level changes the max HP: read the player again to hold the new value.
            uint maxHp = PlayerRepository.GetPlayer(0)?.Stats?.MaxHealthPoints
                ?? throw new InvalidOperationException("the player could not be read after the level change");
            Volatile.Write(ref heldMaxHp, maxHp);

            Loadout chosen = queuedLoadout ?? GetCurrentLoadout(local) ?? throw new InvalidOperationException("the inventory is changing right now");
            Loadout upgraded = new Loadout
            {
                Name = chosen.Name,
                Weapons = chosen.Weapons
                    .Select(weapon => weapon with { ItemId = ParamRepository.GetMaxUpgradeWeaponId(weapon.ItemId) })
                    .ToList(),
                QuickItems = chosen.QuickItems,
            };

            bool equipped = LoadoutService.EquipLoadout(local, upgraded) &&
                GetCurrentLoadout(local) is { } result && LoadoutService.IsSameLoadout(result, upgraded);
            if (!equipped)
                Log.Error($"[ARENA-LOADOUT] the loadout after giving it differs from the loadout asked for: {LoadoutService.Describe(upgraded)}");

            if (!PlayerRepository.BroadcastLocalPlayerData())
                Log.Error("[ARENA-LOADOUT] the new loadout could not be sent to the other games");

            Log.Info($"[ARENA-LOADOUT] applied: level {ArenaLevel}, max HP {maxHp}, {LoadoutService.Describe(upgraded)}");
        }
        catch (Exception error)
        {
            Log.Error($"[ARENA-LOADOUT] giving the loadout failed: {error}");
        }
        finally
        {
            // Even when giving the loadout failed: a round must never start with the HP the last one left.
            EventFlagRepository.UpdateFlag(GameFlags.Arena.HealFlag, true);
            EventFlagRepository.UpdateFlag(GameFlags.Arena.RefillFlasksFlag, true);
            Volatile.Write(ref loadoutQueuedAtMs, 0);
        }
    }
}
