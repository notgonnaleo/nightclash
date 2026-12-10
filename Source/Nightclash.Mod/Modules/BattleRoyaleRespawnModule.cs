using System.Diagnostics;
using System.Numerics;
using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Battle Royale respawn on a hawk (re/PROJECT_SCOPE.md §1, §6): before the deathmatch every death is the vanilla death and
/// the game respawns the player; once they stand again, the mod lifts them RespawnLift metres and starts a hawk ride that
/// holds for RideHoldSeconds, so they pick where to drop (the vanilla tree-hawk buttons drop them earlier). Each game acts on
/// its own player only. During the deathmatch a death is a defeat (not handled here).
/// </summary>
public static class BattleRoyaleRespawnModule
{
    /// <summary>
    /// Lifted this high, a tree-hawk ride with no route holds its height and flies on, showing the game's own "Descend /
    /// Disembark" buttons (Rust lab 2026-11-08, MEMORY_MAP §14).
    /// </summary>
    const float RespawnLift = 150f;

    /// <summary>
    /// The game's respawn animation: the lift waits until the player has stood this long.
    /// </summary>
    const double StandSeconds = 3;

    /// <summary>
    /// A move the game undid is tried again this many times (TRAPS: a written move can be undone).
    /// </summary>
    const int MoveTries = 3;

    /// <summary>
    /// Real seconds the hawk holds the player before the vanilla loop drops them (console br_hawk_secs).
    /// </summary>
    public static int RideHoldSeconds { get; set; } = 15;

    static bool active;
    static bool deathSeen;
    static long? standingSince;
    static Vector3? liftTarget;
    static int moveTries;
    static long lastMove;
    static int respawns;

    public static void Update(nint exeBase, List<Player> players)
    {
        Player? local = players.Find(p => p.IsLocalPlayer);
        HawkRideService.Update(local?.Address ?? 0);

        bool inMatch = MatchModeModule.Current == MatchMode.BattleRoyale && local is { IsPlayerAtRoundtable: false };
        if (!inMatch || BattleRoyaleModule.IsDeathmatch)
        {
            if (active)
                Reset();
            return;
        }
        active = true;

        if (local!.HealthPoints == 0)
        {
            if (!deathSeen)
                Log.Info($"[BR] local player died at ({local.Position.X:F0}, {local.Position.Y:F0}, {local.Position.Z:F0}): respawn on a hawk follows");
            deathSeen = true;
            standingSince = null;
            liftTarget = null;
            return;
        }

        if (liftTarget is { } target)
        {
            CheckLift(exeBase, local, target);
            return;
        }

        if (!deathSeen)
            return;

        standingSince ??= Stopwatch.GetTimestamp();
        if (Stopwatch.GetElapsedTime(standingSince.Value).TotalSeconds < StandSeconds)
            return;

        deathSeen = false;
        standingSince = null;
        respawns++;
        liftTarget = local.Position + new Vector3(0, RespawnLift, 0);
        moveTries = 0;
        Log.Info($"[BR] respawn {respawns}: the game put the player at ({local.Position.X:F0}, {local.Position.Y:F0}, {local.Position.Z:F0}); lifting {RespawnLift:F0} m onto a hawk");
        Move(exeBase, local, liftTarget.Value);
        HawkRideService.RequestRide(exeBase, local.Address, RideHoldSeconds);
    }

    /// <summary>
    /// One second after each move: the player must be near the lift height, or the game undid the move and it is made again.
    /// </summary>
    static void CheckLift(nint exeBase, Player local, Vector3 target)
    {
        if (Stopwatch.GetElapsedTime(lastMove).TotalSeconds < 1)
            return;

        if (local.Position.Y > target.Y - RespawnLift / 2)
        {
            Log.Info($"[BR] respawn {respawns}: player is up at y {local.Position.Y:F0}");
            liftTarget = null;
            return;
        }

        if (moveTries >= MoveTries)
        {
            Log.Error($"[BR] respawn {respawns}: the game undid the lift {MoveTries} times (y {local.Position.Y:F0}, wanted {target.Y:F0}): left where it is");
            liftTarget = null;
            return;
        }

        Log.Info($"[BR] respawn {respawns}: player at y {local.Position.Y:F0}, not {target.Y:F0}: lifting again");
        Move(exeBase, local, target);
    }

    static void Move(nint exeBase, Player local, Vector3 target)
    {
        moveTries++;
        lastMove = Stopwatch.GetTimestamp();
        PlayerRepository.SetLocalPosition(exeBase, local, target, null);
    }

    static void Reset()
    {
        active = false;
        deathSeen = false;
        standingSince = null;
        liftTarget = null;
    }

    /// <summary>
    /// Console `br`: the respawn state in a few words.
    /// </summary>
    public static string Describe() =>
        $"respawns {respawns} (hawk hold {RideHoldSeconds} s){(deathSeen ? ", waiting for the respawn" : "")}";
}
