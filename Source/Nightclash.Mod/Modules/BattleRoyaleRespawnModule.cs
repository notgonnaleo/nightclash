using System.Diagnostics;
using System.Numerics;
using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;
using Nightclash.Mod.Services;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Battle Royale respawn on a hawk (re/PROJECT_SCOPE.md §1, §6): before the deathmatch every death is the vanilla death and
/// the game respawns the player at its own point, near their runes. The mod asks for a hawk ride at once and cuts the game's
/// waits (RespawnWaitService), which would keep the respawned character still for seconds; the ride starts in the first frame
/// the game lets them go, and the mod lifts them RespawnLift metres. The screen is black from the respawn until the hawk
/// carries them: the player never sees the respawn, only their flight (Leonardo 2026-12-12). The hawk drops them after
/// RideHoldSeconds (the vanilla tree-hawk buttons drop them earlier). A downed player revived by an ally never died: no hawk.
/// Each game acts on its own player only. During the deathmatch a death is a defeat (BattleRoyaleEndModule).
/// From the respawn until the screen is back on the hawk the player takes no damage (our InvincibleFlag, the Arena's
/// between-rounds protection): they cannot move either.
///
/// The respawn never carries anyone off the island: the player faces the middle of its walkable ground (IslandMapService), and
/// from every walkable cell that heading still has land under it 160-360 m on, where a ride nobody steers ends (checked on the
/// navmesh grid, MEMORY_MAP §32). A player who steers out to sea dies there (Leonardo 2026-12-12).
/// No hawk (the island's frame is unknown, or the hawk did not carry them): the player stays at the game's point and is
/// protected for NoHawkSafeSeconds.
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
    /// With the game's waits cut the ride starts about 0.5 s after the respawn. Not started after this long = something broke:
    /// no hawk, the player goes on from the ground (a black screen must always end).
    /// </summary>
    const double NoRideSeconds = 5;

    /// <summary>
    /// The hawk's swoop takes about 1.5 s after the ride starts; the screen comes back this long after the lift at the latest.
    /// </summary>
    const double SwoopBlackSeconds = 2.5;

    /// <summary>
    /// The hawk has the player once they moved this far (m) sideways from the lift point: a player falling under the hawk only
    /// moves down (Leonardo 2026-12-10: the screen must not come back on that fall).
    /// </summary>
    const float CaughtMetres = 2f;

    /// <summary>
    /// The screen never comes back earlier than this after the lift: the game's own respawn turns the screen black once more 1 s
    /// after it lets the player go and fades it out in 0.5 s, so an earlier screen would flicker.
    /// </summary>
    const double GameFadeSeconds = 1.5;

    /// <summary>The screen is back but the player still hangs where the lift put them: after this long, back to the ground.</summary>
    const double HangingSeconds = 2;

    /// <summary>Respawned without a hawk, maybe next to the rival who killed them: no damage for this long.</summary>
    const double NoHawkSafeSeconds = 3;

    /// <summary>
    /// A move the game undid is tried again this many times (TRAPS: a written move can be undone).
    /// </summary>
    const int MoveTries = 3;

    /// <summary>
    /// Real seconds the hawk holds the player before it drops them (console br_hawk_secs; 0 = no hawk, the game's own respawn).
    /// </summary>
    public static int RideHoldSeconds { get; set; } = 15;

    /// <summary>For the log line that ends a ride: standing within this many metres of the cell's walkable heights.</summary>
    const float GroundSlack = 4f;
    const double RidingLimitSeconds = 40;

    enum Step { None, Dead, Waking, Lifted, Riding }

    static bool active;
    static Step step;
    static long? deadSince;
    static long stepSince;
    static long blackSince;
    static bool dark;
    static long? safeSince;
    static Vector3 groundTarget;
    static Vector3 liftTarget;
    static float liftYaw;
    static int moveTries;
    static long lastMove;
    static int ridesSeen;
    static bool caught;
    static int respawns;

    public static void Update(nint exeBase, List<Player> players)
    {
        Player? local = players.Find(p => p.IsLocalPlayer);
        bool inMatch = MatchModeModule.Current == MatchMode.BattleRoyale && local is { IsPlayerAtRoundtable: false };
        HawkRideService.Update(exeBase, local?.Address ?? 0, crossingWanted: inMatch);

        if (!inMatch || (BattleRoyaleModule.IsDeathmatch && step is Step.None or Step.Dead or Step.Riding))
        {
            if (active)
                Reset(exeBase);
            return;
        }
        active = true;

        if (safeSince is { } since && Seconds(since) >= NoHawkSafeSeconds)
            EndSafeTime(exeBase);

        switch (step)
        {
            case Step.None:
                WatchForDeath(local!);
                break;
            case Step.Dead:
                // Standing again, not getting up from a revive (state 2 follows a revive, never a respawn).
                if (local!.HealthPoints > 0 && local.CombatState == 0)
                    StartRespawn(exeBase, local);
                break;
            case Step.Waking:
                UpdateWaking(exeBase, local!);
                break;
            case Step.Lifted:
                UpdateLifted(exeBase, local!);
                break;
            case Step.Riding:
                UpdateRiding(exeBase, local!);
                WatchForDeath(local!);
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
    /// The game respawned the player: black screen, face the island's middle and ask for the hawk.
    /// </summary>
    static void StartRespawn(nint exeBase, Player local)
    {
        respawns++;
        groundTarget = local.Position;
        liftTarget = groundTarget + new Vector3(0, RespawnLift, 0);
        Log.Info($"[BR] respawn {respawns}: the game put the player at ({groundTarget.X:F0}, {groundTarget.Y:F0}, {groundTarget.Z:F0})");

        if (RideHoldSeconds == 0)
        {
            Enter(Step.None);
            return;
        }
        if (IslandMapService.Centre is not { } centre)
        {
            // Without the frame the hawk could fly anywhere, off the island too.
            Log.Error($"[BR] respawn {respawns}: no hawk, the island's frame is unknown");
            StayOnGround(exeBase);
            return;
        }

        // Turned before the ride starts (the hawk may keep the heading it starts with), and again with the lift.
        liftYaw = YawToward(groundTarget, centre);
        PlayerRepository.SetLocalYaw(exeBase, local, liftYaw);
        ridesSeen = HawkRideService.RidesStarted;
        if (!HawkRideService.RequestRide(exeBase, local.Address, RideHoldSeconds))
        {
            StayOnGround(exeBase);
            return;
        }
        RespawnWaitService.Cut();
        EventFlagRepository.Set(exeBase, GameFlags.Arena.InvincibleFlag, true);
        ScreenBlack(exeBase);
        Enter(Step.Waking);
    }

    /// <summary>
    /// Until the game lets the character go: the script then starts the ride in its first frame, and the player is lifted.
    /// </summary>
    static void UpdateWaking(nint exeBase, Player local)
    {
        if (HawkRideService.RidesStarted == ridesSeen)
        {
            if (Seconds(stepSince) < NoRideSeconds)
                return;
            Log.Error($"[BR] respawn {respawns}: no ride after {NoRideSeconds:F0} s ({RespawnWaitService.DescribeCut()})");
            RespawnWaitService.Restore();
            HawkRideService.CancelRequest();
            ScreenBack(exeBase, local, "no hawk");
            StayOnGround(exeBase);
            return;
        }

        RespawnWaitService.Restore();
        Log.Info($"[BR] respawn {respawns}: the game let the player go after {Seconds(stepSince):F1} s ({RespawnWaitService.DescribeCut()}), lifting {RespawnLift:F0} m up to ({liftTarget.X:F0}, {liftTarget.Y:F0}, {liftTarget.Z:F0}), facing the island's middle (yaw {liftYaw:F0})");
        moveTries = 0;
        caught = false;
        Move(exeBase, local);
        Enter(Step.Lifted);
    }

    /// <summary>
    /// After the lift: move again if the game undid it, and fade back in once the hawk carries the player (or at the limit).
    /// </summary>
    static void UpdateLifted(nint exeBase, Player local)
    {
        bool up = local.Position.Y > liftTarget.Y - RespawnLift / 2;
        if (!up && Seconds(lastMove) >= 1 && moveTries < MoveTries)
        {
            Log.Info($"[BR] respawn {respawns}: player at y {local.Position.Y:F0}, not {liftTarget.Y:F0}: lifting again");
            Move(exeBase, local);
        }

        caught = up && Seconds(stepSince) >= GameFadeSeconds && SidewaysFromLift(local) > CaughtMetres;
        if (!caught && Seconds(stepSince) < SwoopBlackSeconds)
            return;

        ScreenBack(exeBase, local, caught ? "on the hawk" : "the hawk does not carry them yet");
        EventFlagRepository.Set(exeBase, GameFlags.Arena.InvincibleFlag, false);
        Enter(Step.Riding);
    }

    /// <summary>
    /// The screen is back on the hawk: a player it never carried goes back to the ground; the log says where the ride ended.
    /// </summary>
    static void UpdateRiding(nint exeBase, Player local)
    {
        Vector3 position = local.Position;
        caught |= SidewaysFromLift(local) > CaughtMetres;
        if (!caught && Seconds(stepSince) >= HangingSeconds && MathF.Abs(position.Y - liftTarget.Y) < CaughtMetres)
        {
            Log.Error($"[BR] respawn {respawns}: still hanging at ({position.X:F0}, {position.Y:F0}, {position.Z:F0}): back to the ground");
            PlayerRepository.SetLocalPosition(exeBase, local, groundTarget + new Vector3(0, 1, 0), liftYaw);
            HawkRideService.DropNow("the hawk never carried the player");
            StayOnGround(exeBase);
            return;
        }

        bool landed = Seconds(stepSince) > 2 && !HawkRideService.RideHeld && IslandMapService.IsOnWalkableGround(position, GroundSlack);
        if (!landed && Seconds(stepSince) < RidingLimitSeconds && local.HealthPoints > 0)
            return;

        Log.Info($"[BR] respawn {respawns}: ride over after {Seconds(stepSince):F0} s, {SidewaysFromLift(local):F0} m away at ({position.X:F0}, {position.Y:F0}, {position.Z:F0}){(landed ? ", on walkable ground" : "")}");
        Enter(Step.None);
    }

    static float SidewaysFromLift(Player local) =>
        Vector2.Distance(new Vector2(local.Position.X, local.Position.Z), new Vector2(liftTarget.X, liftTarget.Z));

    static void ScreenBlack(nint exeBase)
    {
        EventFlagRepository.Set(exeBase, GameFlags.Arena.BlackScreenFlag, true);
        blackSince = Stopwatch.GetTimestamp();
        dark = true;
    }

    static void ScreenBack(nint exeBase, Player local, string how)
    {
        dark = false;
        EventFlagRepository.Set(exeBase, GameFlags.Arena.FadeInFlag, true);
        Log.Info($"[BR] respawn {respawns}: screen back after {Seconds(blackSince):F1} s of black, player at y {local.Position.Y:F0}, {how}");
    }

    /// <summary>
    /// No hawk this time: the player plays on from the game's respawn point, protected for a moment.
    /// </summary>
    static void StayOnGround(nint exeBase)
    {
        EventFlagRepository.Set(exeBase, GameFlags.Arena.InvincibleFlag, true);
        safeSince = Stopwatch.GetTimestamp();
        Log.Info($"[BR] respawn {respawns}: on the ground, invincible for {NoHawkSafeSeconds:F0} s");
        Enter(Step.None);
    }

    static void EndSafeTime(nint exeBase)
    {
        safeSince = null;
        EventFlagRepository.Set(exeBase, GameFlags.Arena.InvincibleFlag, false);
    }

    static void Move(nint exeBase, Player local)
    {
        moveTries++;
        lastMove = Stopwatch.GetTimestamp();
        PlayerRepository.SetLocalPosition(exeBase, local, liftTarget, liftYaw);
    }

    /// <summary>
    /// The yaw (degrees) that faces from `from` to `to` on the ground plane. Yaw 0 faces -z and +90 faces -x (the Arena's spawns
    /// face each other with yaw 0 at z +19 and yaw 180 at z -15.8), so forward = (-sin yaw, -cos yaw).
    /// </summary>
    static float YawToward(Vector3 from, Vector2 to) =>
        MathF.Atan2(-(to.X - from.X), -(to.Y - from.Z)) * 180f / MathF.PI;

    static void Enter(Step next)
    {
        step = next;
        stepSince = Stopwatch.GetTimestamp();
    }

    static double Seconds(long since) => Stopwatch.GetElapsedTime(since).TotalSeconds;

    static void Reset(nint exeBase)
    {
        // Never leave the screen black, the player invincible or a hawk waiting for the next match.
        if (dark)
            EventFlagRepository.Set(exeBase, GameFlags.Arena.FadeInFlag, true);
        dark = false;
        if (step is Step.Waking or Step.Lifted)
            EventFlagRepository.Set(exeBase, GameFlags.Arena.InvincibleFlag, false);
        HawkRideService.CancelRequest();
        RespawnWaitService.Restore();
        if (safeSince is not null)
            EndSafeTime(exeBase);
        active = false;
        step = Step.None;
        deadSince = null;
    }

    /// <summary>
    /// Console `br`: the respawn state in a few words.
    /// </summary>
    public static string Describe() => $"respawns {respawns} (hawk hold {RideHoldSeconds} s, {step})";
}
