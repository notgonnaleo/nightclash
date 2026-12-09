using Nightclash.Mod.Game;
using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;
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
    public const int ArenaLevel = 15;

    const long CaptureEveryMs = 1000;

    static SavedEquipment? kit; // the newest stable Sparring capture of this Roundtable, null = none (the starting kit is used)
    static SavedEquipment? startingKit; // the first stable capture of this Roundtable: what the Roundtable and the wipe hand out
    static SavedEquipment? lastCapture;
    static long lastCaptureMs;
    static nint roundtableWorld; // the WorldChrMan of the Roundtable we capture in, 0 = not in the Roundtable
    static long applyQueuedAtMs; // when the last apply was queued, 0 = it ran (written by both threads, always Volatile)

    /// <summary>
    /// An apply waits this long at most for the game thread before nobody waits for it any more.
    /// </summary>
    const long ApplyWaitMs = 5000;

    /// <summary>
    /// The level hold sets the level again at most this often.
    /// </summary>
    const long HoldLevelEveryMs = 3000;
    static uint heldMaxHp; // the max HP the last SetLevel left, 0 = no SetLevel in this match yet (written by both threads)
    static long lastHoldMs;

    /// <summary>
    /// Main loop, while the rounds are played: when the level slipped (not ArenaLevel, or the max HP below what the last
    /// SetLevel left) it is set again on the game thread, at most every HoldLevelEveryMs, with no heal (a fight may be on).
    /// </summary>
    public static void HoldLevel(nint exeBase, Player local)
    {
        uint held = Volatile.Read(ref heldMaxHp);
        long now = Environment.TickCount64;
        if (held == 0 || now - lastHoldMs < HoldLevelEveryMs)
            return;

        nint gameData = PlayerRepository.GetGameData(exeBase, local);
        uint level = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.Level);
        uint maxHp = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.MaxHp);
        if (level == ArenaLevel && maxHp >= held)
            return;

        lastHoldMs = now;
        Log.Info($"[ARENA-KIT] level slipped (level {level}, max HP {maxHp}, held {held}): level {ArenaLevel} again");
        GameThreadService.Enqueue(() =>
        {
            try
            {
                PlayerRepository.SetLevel(exeBase, gameData, ArenaLevel);
                PlayerRepository.SendPlayerData(exeBase);
            }
            catch (Exception error)
            {
                Log.Error($"[ARENA-KIT] level hold failed: {error}");
            }
        });
    }

    /// <summary>
    /// Out of the rounds: no level hold until the next SetLevel.
    /// </summary>
    public static void ForgetLevelHold() => Volatile.Write(ref heldMaxHp, 0);

    /// <summary>
    /// An apply is queued and has not run yet (a round should not start before it: the level and the heal come with it).
    /// </summary>
    public static bool ApplyPending
    {
        get
        {
            long queuedAt = Volatile.Read(ref applyQueuedAtMs);
            return queuedAt != 0 && Environment.TickCount64 - queuedAt < ApplyWaitMs;
        }
    }

    /// <summary>
    /// Main loop, every tick. At the Roundtable: capture the equipment every second and keep it as the kit when it is not the
    /// starting kit and did not change since the last capture. Elsewhere the kit stays for the arena.
    /// </summary>
    public static void Update(nint exeBase, List<Player> players)
    {
        Player? local = players.FirstOrDefault(p => p.IsLocalPlayer);
        if (local is null || !local.IsPlayerAtRoundtable)
        {
            roundtableWorld = 0;
            return;
        }

        // A new Roundtable (the game started, or back from an expedition): build the next kit from scratch.
        nint world = GameMemory.Read<nint>(exeBase + Offsets.Executable.WorldChrManSlot);
        if (world != roundtableWorld)
        {
            roundtableWorld = world;
            kit = null;
            startingKit = null;
            lastCapture = null;
            lastCaptureMs = 0;
        }

        long now = Environment.TickCount64;
        if (now - lastCaptureMs < CaptureEveryMs)
            return;
        lastCaptureMs = now;

        SavedEquipment equipment;
        try
        {
            equipment = EquipmentService.Capture(exeBase, PlayerRepository.GetGameData(exeBase, local));
        }
        catch (Exception error) when (error is InvalidOperationException or InvalidDataException)
        {
            lastCapture = null; // an item between two places (the Sparring menu is changing it): read it again next second
            return;
        }

        bool stable = lastCapture is not null && lastCapture.SameAs(equipment);
        lastCapture = equipment;
        if (!stable || (kit is not null && kit.SameAs(equipment)))
            return;

        if (startingKit is null)
        {
            startingKit = equipment;
            Log.Info($"[ARENA-KIT] starting kit of this Roundtable: {startingKit}");
            return;
        }
        if (startingKit.SameAs(equipment))
            return; // the starting kit again (also what the Commence wipe leaves): it never replaces a Sparring kit

        kit = equipment;
        Log.Info($"[ARENA-KIT] kit captured: {kit}");
    }

    /// <summary>
    /// The player stands in the arena: on the game thread, level 15, the kit at max upgrade, the new equipment sent to the
    /// other games, then HP / FP and the flasks refilled. With no kit, the weapons the player holds now (the starting kit) are
    /// upgraded. Also between Arena rounds: it gives back the used consumables and undoes any level change.
    /// </summary>
    public static void QueueApply(nint exeBase, Player local)
    {
        Volatile.Write(ref applyQueuedAtMs, Environment.TickCount64);
        nint gameData = PlayerRepository.GetGameData(exeBase, local);
        SavedEquipment? chosenKit = kit;
        nint playerAddress = local.Address;
        GameThreadService.Enqueue(() => Apply(exeBase, playerAddress, gameData, chosenKit));
        Log.Info($"[ARENA-KIT] apply queued for the game thread ({(chosenKit is null ? "no Sparring kit: the starting weapons" : "the Sparring kit")})");
    }

    /// <summary>
    /// GAME THREAD.
    /// </summary>
    static void Apply(nint exeBase, nint playerAddress, nint gameData, SavedEquipment? kit)
    {
        try
        {
            // The job can run a little after it was queued: it must still be the same player.
            Player? local = PlayerRepository.GetPlayers(exeBase, 0).FirstOrDefault(p => p.IsLocalPlayer);
            if (local is null || local.Address != playerAddress || PlayerRepository.GetGameData(exeBase, local) != gameData)
                throw new InvalidOperationException("the local player changed before the kit was applied");

            PlayerRepository.SetLevel(exeBase, gameData, ArenaLevel);
            Volatile.Write(ref heldMaxHp, GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.MaxHp));

            SavedEquipment chosen = kit ?? EquipmentService.Capture(exeBase, gameData);
            SavedEquipment upgraded = chosen with
            {
                Weapons = chosen.Weapons
                    .Select(weapon => weapon with { ItemId = ParamRepository.GetMaxUpgradeWeaponId(exeBase, weapon.ItemId) })
                    .ToList(),
            };

            EquipmentService.Apply(exeBase, gameData, upgraded);
            SavedEquipment result = EquipmentService.Capture(exeBase, gameData);
            if (!result.SameAs(upgraded))
                Log.Error($"[ARENA-KIT] the equipment after the apply differs from the kit: {result}");

            PlayerRepository.SendPlayerData(exeBase);

            uint level = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.Level);
            uint maxHp = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.MaxHp);
            Log.Info($"[ARENA-KIT] applied: level {level}, max HP {maxHp}, {upgraded}");
        }
        catch (Exception error)
        {
            Log.Error($"[ARENA-KIT] apply failed: {error}");
        }
        finally
        {
            // Even after a failed apply: a round must never start with the HP the last one left.
            EventFlagRepository.Set(exeBase, GameFlags.Arena.HealFlag, true);
            EventFlagRepository.Set(exeBase, GameFlags.Arena.RefillFlasksFlag, true);
            Volatile.Write(ref applyQueuedAtMs, 0);
        }
    }
}
