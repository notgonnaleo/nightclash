using System.Diagnostics;
using System.Numerics;
using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;
using Nightclash.Mod.Services;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Battle Royale respawn on a hawk (re/PROJECT_SCOPE.md §1, §6): before the deathmatch every death is the vanilla death and
/// the game respawns the player. Once they stand again the screen goes black, the mod lifts them RespawnLift metres and
/// starts a hawk ride that holds for RideHoldSeconds, then the screen fades back in on the hawk: the player picks where to
/// drop (the vanilla tree-hawk buttons drop them earlier). A downed player revived by an ally never died: no hawk. Each game
/// acts on its own player only. During the deathmatch a death is a defeat (BattleRoyaleEndModule).
/// </summary>
public static class BattleRoyaleRespawnModule
{
    /// <summary>
    /// Lifted this high, a tree-hawk ride with no route holds its height and flies on, showing the game's own "Descend /
    /// Disembark" buttons (Rust lab 2026-11-08, MEMORY_MAP §14).
    /// </summary>
    const float RespawnLift = 150f;

    /// <summary>
    /// HP 0 outside the downed state this long = a death (the downed state comes up to 100 ms after HP 0; Rust build).
    /// </summary>
    const double DeathSettleSeconds = 0.8;

    /// <summary>
    /// Behind the black screen: the lift waits this long (the respawn's get-up). The script starts the ride about 2-2.5 s
    /// after the lift, then the hawk swoops in and grabs the player: the screen comes back HawkCatchSeconds after the ride
    /// started (Leonardo's 2026-12-10 run: back at the ride start showed the player falling under the hawk), at the latest
    /// FadeInAfterLiftSeconds after the lift.
    /// </summary>
    const double LiftAfterBlackSeconds = 1.0;
    const double HawkCatchSeconds = 2.5;
    const double FadeInAfterLiftSeconds = 8.0;

    /// <summary>
    /// A move the game undid is tried again this many times (TRAPS: a written move can be undone).
    /// </summary>
    const int MoveTries = 3;

    /// <summary>
    /// Real seconds the hawk holds the player before the vanilla loop drops them (console br_hawk_secs).
    /// </summary>
    public static int RideHoldSeconds { get; set; } = 15;

    enum Step { None, Dead, Black, Lifted }

    static bool active;
    static Step step;
    static long? deadSince;
    static long stepSince;
    static Vector3 liftTarget;
    static int moveTries;
    static long lastMove;
    static int ridesSeen;
    static long? rideStartedAt;
    static int respawns;

    public static void Update(nint exeBase, List<Player> players)
    {
        Player? local = players.Find(p => p.IsLocalPlayer);
        bool inMatch = MatchModeModule.Current == MatchMode.BattleRoyale && local is { IsPlayerAtRoundtable: false };
        HawkRideService.Update(exeBase, local?.Address ?? 0, crossingWanted: inMatch);

        if (!inMatch || (BattleRoyaleModule.IsDeathmatch && step is Step.None or Step.Dead))
        {
            if (active)
                Reset(exeBase);
            return;
        }
        active = true;

        switch (step)
        {
            case Step.None:
                WatchForDeath(local!);
                break;
            case Step.Dead:
                // Standing again, not getting up from a revive (state 2 follows a revive, never a respawn).
                if (local!.HealthPoints > 0 && local.CombatState == 0)
                {
                    EventFlagRepository.Set(exeBase, GameFlags.Arena.BlackScreenFlag, true);
                    Enter(Step.Black);
                }
                break;
            case Step.Black:
                if (Seconds(stepSince) < LiftAfterBlackSeconds)
                    break;
                respawns++;
                liftTarget = local!.Position + new Vector3(0, RespawnLift, 0);
                moveTries = 0;
                Log.Info($"[BR] respawn {respawns}: the game put the player at ({local.Position.X:F0}, {local.Position.Y:F0}, {local.Position.Z:F0}); lifting {RespawnLift:F0} m onto a hawk behind a black screen");
                Move(exeBase, local, liftTarget);
                ridesSeen = HawkRideService.RidesStarted;
                rideStartedAt = null;
                HawkRideService.RequestRide(exeBase, local.Address, RideHoldSeconds);
                Enter(Step.Lifted);
                break;
            case Step.Lifted:
                UpdateLifted(exeBase, local!);
                break;
        }
    }

    static void WatchForDeath(Player local)
    {
        if (!local.IsDead || BattleRoyaleCombatModule.RedowningLocal)
        {
            deadSince = null;
            return;
        }

        deadSince ??= Stopwatch.GetTimestamp();
        if (Seconds(deadSince.Value) < DeathSettleSeconds)
            return;

        deadSince = null;
        Log.Info($"[BR] local player died at ({local.Position.X:F0}, {local.Position.Y:F0}, {local.Position.Z:F0}): respawn on a hawk follows");
        Enter(Step.Dead);
    }

    /// <summary>
    /// After the lift: move again if the game undid it, and fade back in once the ride has started (or after a limit).
    /// </summary>
    static void UpdateLifted(nint exeBase, Player local)
    {
        bool up = local.Position.Y > liftTarget.Y - RespawnLift / 2;
        if (!up && Seconds(lastMove) >= 1)
        {
            if (moveTries < MoveTries)
            {
                Log.Info($"[BR] respawn {respawns}: player at y {local.Position.Y:F0}, not {liftTarget.Y:F0}: lifting again");
                Move(exeBase, local, liftTarget);
                return;
            }
            Log.Error($"[BR] respawn {respawns}: the game undid the lift {MoveTries} times (y {local.Position.Y:F0}): left where it is");
            up = true;
        }

        bool riding = HawkRideService.RidesStarted != ridesSeen;
        if (riding)
            rideStartedAt ??= Stopwatch.GetTimestamp();
        bool caught = rideStartedAt is { } started && Seconds(started) >= HawkCatchSeconds;
        if ((up && caught) || Seconds(stepSince) >= FadeInAfterLiftSeconds)
        {
            EventFlagRepository.Set(exeBase, GameFlags.Arena.FadeInFlag, true);
            Log.Info($"[BR] respawn {respawns}: screen back, player at y {local.Position.Y:F0}, {(riding ? "on the hawk" : "the ride has not started")}");
            Enter(Step.None);
        }
    }

    static void Move(nint exeBase, Player local, Vector3 target)
    {
        moveTries++;
        lastMove = Stopwatch.GetTimestamp();
        PlayerRepository.SetLocalPosition(exeBase, local, target, null);
    }

    static void Enter(Step next)
    {
        step = next;
        stepSince = Stopwatch.GetTimestamp();
    }

    static double Seconds(long since) => Stopwatch.GetElapsedTime(since).TotalSeconds;

    static void Reset(nint exeBase)
    {
        // Never leave the screen black.
        if (step is Step.Black or Step.Lifted)
            EventFlagRepository.Set(exeBase, GameFlags.Arena.FadeInFlag, true);
        active = false;
        step = Step.None;
        deadSince = null;
    }

    /// <summary>
    /// Console `br`: the respawn state in a few words.
    /// </summary>
    public static string Describe() => $"respawns {respawns} (hawk hold {RideHoldSeconds} s, {step})";
}
