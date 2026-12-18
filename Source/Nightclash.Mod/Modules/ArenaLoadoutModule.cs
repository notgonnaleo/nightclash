using Nightclash.Mod.Models;
using Nightclash.Mod.Services;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The Arena kit: what the player holds at the Roundtable (hand weapons with their skills and spells, pouch goods) is given back
/// in the arena, every weapon at the highest upgrade its rarity allows, at level 15 with HP / FP full.
/// The expedition start wipes the Sparring items while the player still stands at the Roundtable and hands out the Nightfarer's
/// starting kit again, the same one the Roundtable gave on arrival. So the first capture of each Roundtable is the starting kit,
/// and the kit is the newest capture that differs from it and stayed the same for two captures in a row (so a capture in the
/// middle of a change never counts).
/// </summary>
public static class ArenaLoadoutModule
{
    static Loadout? kit; // the newest stable Sparring capture of this Roundtable, null = none (the starting kit is used)
    static Loadout? startingKit; // the first stable capture of this Roundtable: what the Roundtable and the wipe hand out
    static Loadout? lastCapture;
    static long lastCaptureMs;
    static long roundtableWorld; // the GameSnapshot.WorldId of the Roundtable we capture in, 0 = not in the Roundtable
    static long kitQueuedAtMs; // when the last kit was queued, 0 = it was given (written by both threads, always Volatile)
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
        Log.Info($"[ARENA-KIT] level slipped (level {level}, max HP {maxHp}, held {held}): level {ArenaLevel} again");
        GameThread.Enqueue(() =>
        {
            try
            {
                if (!PlayerRepository.UpdateLevel(local, ArenaLevel) || !PlayerRepository.BroadcastLocalPlayerData())
                    Log.Error("[ARENA-KIT] level hold failed");
            }
            catch (Exception error)
            {
                Log.Error($"[ARENA-KIT] level hold failed: {error}");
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
    /// The kit is on its way and not given yet (a round should not start before it: the level and the heal come with it).
    /// After 5 seconds nobody waits for it any more.
    /// </summary>
    public static bool IsArenaKitPending
    {
        get
        {
            const long KitWaitMs = 5000;
            long queuedAt = Volatile.Read(ref kitQueuedAtMs);
            return queuedAt != 0 && Environment.TickCount64 - queuedAt < KitWaitMs;
        }
    }

    /// <summary>
    /// Main loop, every tick. At the Roundtable: capture the equipment every second and keep it as the kit when it is not the
    /// starting kit and did not change since the last capture. Elsewhere the kit stays for the arena.
    /// </summary>
    public static void Update(GameSnapshot session)
    {
        Player? local = session.Local;
        if (local is null || !local.IsPlayerAtRoundtable)
        {
            roundtableWorld = 0;
            return;
        }

        // A new Roundtable (the game started, or back from an expedition): build the next kit from scratch.
        long world = session.WorldId;
        if (world != roundtableWorld)
        {
            roundtableWorld = world;
            kit = null;
            startingKit = null;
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
        if (!stable || (kit is not null && LoadoutService.IsSameLoadout(kit, current)))
            return;

        if (startingKit is null)
        {
            startingKit = current;
            Log.Info($"[ARENA-KIT] starting kit of this Roundtable: {startingKit}");
            return;
        }
        if (LoadoutService.IsSameLoadout(startingKit, current))
            return; // the starting kit again (also what the Commence wipe leaves): it never replaces a Sparring kit

        kit = current;
        Log.Info($"[ARENA-KIT] kit captured: {kit}");
    }

    /// <summary>
    /// The player stands in the arena: on the game thread, level 15, the kit at max upgrade, the new equipment sent to the
    /// other games, then HP / FP and the flasks refilled. With no kit, the weapons the player holds now (the starting kit) are
    /// upgraded. Also between Arena rounds: it gives back the used consumables and undoes any level change.
    /// </summary>
    public static void GiveArenaKit(Player local)
    {
        Volatile.Write(ref kitQueuedAtMs, Environment.TickCount64);
        Loadout? chosenKit = kit;
        GameThread.Enqueue(() => GiveArenaKitOnGameThread(local, chosenKit));
        Log.Info($"[ARENA-KIT] kit queued for the game thread ({(chosenKit is null ? "no Sparring kit: the starting weapons" : "the Sparring kit")})");
    }

    /// <summary>
    /// GAME THREAD. Gives the kit: level 15, the weapons at max upgrade, sent to the other games, then HP / FP and flasks refilled.
    /// </summary>
    static void GiveArenaKitOnGameThread(Player queuedFor, Loadout? kit)
    {
        const int ArenaLevel = 15;
        try
        {
            // The job can run a little after it was queued: it must still be the same character (same Handle).
            Player? local = GameSnapshotRepository.GetGameSnapshot().Local;
            if (local is null || local.Handle != queuedFor.Handle)
                throw new InvalidOperationException("the local player changed before the kit was applied");

            if (!PlayerRepository.UpdateLevel(local, ArenaLevel))
                throw new InvalidOperationException("the level could not be set");

            // The new level changes the max HP: read the player again to hold the new value.
            uint maxHp = PlayerRepository.GetPlayer(0)?.Stats?.MaxHealthPoints
                ?? throw new InvalidOperationException("the player could not be read after the level change");
            Volatile.Write(ref heldMaxHp, maxHp);

            Loadout chosen = kit ?? GetCurrentLoadout(local) ?? throw new InvalidOperationException("the inventory is changing right now");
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
                Log.Error($"[ARENA-KIT] the kit after giving it differs from the kit asked for: {upgraded}");

            if (!PlayerRepository.BroadcastLocalPlayerData())
                Log.Error("[ARENA-KIT] the new kit could not be sent to the other games");

            Log.Info($"[ARENA-KIT] applied: level {ArenaLevel}, max HP {maxHp}, {upgraded}");
        }
        catch (Exception error)
        {
            Log.Error($"[ARENA-KIT] giving the kit failed: {error}");
        }
        finally
        {
            // Even when giving the kit failed: a round must never start with the HP the last one left.
            EventFlagRepository.UpdateFlag(GameFlags.Arena.HealFlag, true);
            EventFlagRepository.UpdateFlag(GameFlags.Arena.RefillFlasksFlag, true);
            Volatile.Write(ref kitQueuedAtMs, 0);
        }
    }
}
