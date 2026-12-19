using Nightclash.Mod.Models;
using Nightclash.Mod.Services;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The Arena loadout: what the player holds at the Roundtable (hand weapons with their skills and spells, pouch goods) is given back
/// in the arena, every weapon at the highest upgrade its rarity allows, at level 15 with HP / FP full.
/// The expedition start wipes the Sparring items while the player still stands at the Roundtable and hands out the Nightfarer's
/// starting loadout again, the same one the Roundtable gave on arrival. So the first capture of each Roundtable is the starting loadout,
/// and the Sparring loadout is the newest capture that differs from it and stayed the same for two captures in a row (so a capture in the
/// middle of a change never counts).
/// </summary>
public static class ArenaLoadoutModule
{
    static Loadout? sparringLoadout; // the newest stable Sparring capture of this Roundtable, null = none (the starting loadout is used)
    static Loadout? startingLoadout; // the first stable capture of this Roundtable: what the Roundtable and the wipe hand out
    static Loadout? lastCapture;
    static long lastCaptureMs;
    static long roundtableWorld; // the GameSnapshot.WorldId of the Roundtable we capture in, 0 = not in the Roundtable
    static long loadoutQueuedAtMs; // when the last loadout was queued, 0 = it was given (written by both threads, always Volatile)
    static uint heldMaxHp; // the max HP level 15 gave in this match, 0 = not given yet (written by both threads)
    static long lastHoldMs;

    /// <summary>
    /// Main loop, while the rounds are played: when the level slipped (not 15, or the max HP below what level 15 gave)
    /// it is set again on the game thread, at most every 3 seconds, with no heal (a fight may be on).
    /// </summary>
    public static void KeepArenaLevel(Player local)
    {
        const int ArenaLevel = 15;
        const long HoldLevelEveryMs = 3000;
        uint held = Volatile.Read(ref heldMaxHp);
        long now = Environment.TickCount64;
        if (held == 0 || now - lastHoldMs < HoldLevelEveryMs)
            return;

        if (local.Stats is not { } stats)
            return;

        uint level = stats.Level;
        uint maxHp = stats.MaxHealthPoints;
        if (level == ArenaLevel && maxHp >= held)
            return;

        lastHoldMs = now;
        Log.Info($"[ARENA-LOADOUT] level slipped (level {level}, max HP {maxHp}, held {held}): level {ArenaLevel} again");
        GameThread.Enqueue(() =>
        {
            try
            {
                if (!PlayerRepository.UpdateLevel(local, ArenaLevel) || !PlayerRepository.BroadcastLocalPlayerData())
                    Log.Error("[ARENA-LOADOUT] level hold failed");
            }
            catch (Exception error)
            {
                Log.Error($"[ARENA-LOADOUT] level hold failed: {error}");
            }
        });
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
    /// Main loop, every tick. At the Roundtable: capture the equipment every second and keep it as the Sparring loadout when it is not the
    /// starting loadout and did not change since the last capture. Elsewhere the loadout stays for the arena.
    /// </summary>
    public static void Update(GameSnapshot session)
    {
        Player? local = session.Local;
        if (local is null || !local.IsPlayerAtRoundtable)
        {
            roundtableWorld = 0;
            return;
        }

        // A new Roundtable (the game started, or back from an expedition): build the next loadout from scratch.
        long world = session.WorldId;
        if (world != roundtableWorld)
        {
            roundtableWorld = world;
            sparringLoadout = null;
            startingLoadout = null;
            lastCapture = null;
            lastCaptureMs = 0;
        }

        const long CaptureEveryMs = 1000;
        long now = Environment.TickCount64;
        if (now - lastCaptureMs < CaptureEveryMs)
            return;
        lastCaptureMs = now;

        Loadout? current = GetCurrentLoadout(local);
        if (current is null)
        {
            lastCapture = null; // an item between two places (the Sparring menu is changing it): read it again next second
            return;
        }

        bool stable = lastCapture is not null && LoadoutService.IsSameLoadout(lastCapture, current);
        lastCapture = current;
        if (!stable || (sparringLoadout is not null && LoadoutService.IsSameLoadout(sparringLoadout, current)))
            return;

        if (startingLoadout is null)
        {
            startingLoadout = current;
            Log.Info($"[ARENA-LOADOUT] starting loadout of this Roundtable: {LoadoutService.Describe(startingLoadout)}");
            return;
        }
        if (LoadoutService.IsSameLoadout(startingLoadout, current))
            return; // the starting loadout again (also what the Commence wipe leaves): it never replaces a Sparring loadout

        sparringLoadout = current;
        Log.Info($"[ARENA-LOADOUT] Sparring loadout captured: {LoadoutService.Describe(sparringLoadout)}");
    }

    /// <summary>
    /// The player stands in the arena: on the game thread, level 15, the loadout at max upgrade, the new equipment sent to the
    /// other games, then HP / FP and the flasks refilled. With no Sparring loadout, the weapons the player holds now (the starting loadout) are
    /// upgraded. Also between Arena rounds: it gives back the used consumables and undoes any level change.
    /// </summary>
    public static void GiveArenaLoadout(Player local)
    {
        Volatile.Write(ref loadoutQueuedAtMs, Environment.TickCount64);
        Loadout? chosenLoadout = sparringLoadout;
        GameThread.Enqueue(() => GiveArenaLoadoutOnGameThread(local, chosenLoadout));
        Log.Info($"[ARENA-LOADOUT] loadout queued for the game thread ({(chosenLoadout is null ? "no Sparring loadout: the starting weapons" : "the Sparring loadout")})");
    }

    /// <summary>
    /// GAME THREAD. Gives the loadout: level 15, the weapons at max upgrade, sent to the other games, then HP / FP and flasks refilled.
    /// </summary>
    static void GiveArenaLoadoutOnGameThread(Player queuedFor, Loadout? queuedLoadout)
    {
        const int ArenaLevel = 15;
        try
        {
            // The job can run a little after it was queued: it must still be the same character (same Handle).
            Player? local = GameSnapshotRepository.GetGameSnapshot().Local;
            if (local is null || local.Handle != queuedFor.Handle)
                throw new InvalidOperationException("the local player changed before the loadout was applied");

            if (!PlayerRepository.UpdateLevel(local, ArenaLevel))
                throw new InvalidOperationException("the level could not be set");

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
