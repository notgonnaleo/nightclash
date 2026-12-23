using System.Diagnostics;
using System.Numerics;
using Nightclash.Mod.Models;
using Nightclash.Mod.Services;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Battle Royale respawn on a hawk (re/PROJECT_SCOPE.md §1, §6): before the deathmatch every death is the vanilla death and
/// the game respawns the player at its own point, near their runes. The mod asks for a hawk ride at once and cuts the game's
/// waits (RespawnRepository.SkipLoadingWaits), which would keep the respawned character still for seconds; the ride starts in the first frame
/// the game lets them go, and the mod lifts them RespawnLift metres. The screen is black from the respawn until the hawk
/// carries them: the player never sees the respawn, only their flight (Leonardo 2026-12-12). The hawk drops them after
/// RideHoldSeconds (the vanilla tree-hawk buttons drop them earlier). A downed player revived by an ally never died: no hawk.
/// Each game acts on its own player only. During the deathmatch a death is a defeat (BattleRoyaleEndModule).
/// From the respawn until the screen is back on the hawk the player takes no damage (our InvincibleFlag, the Arena's
/// between-rounds protection): they cannot move either.
///
/// The respawn never carries anyone off the island or out of the circle by itself (the game's respawn point is always inside
/// the circle, but does not face anywhere useful):
/// - no circle: the player faces the middle of the island's walkable ground (IslandMapService). From every walkable cell that
///   heading still has land under it where a ride nobody steers ends (checked on the navmesh grid, MEMORY_MAP §32);
/// - a circle: they face the point it closes to (its centre moves there while it closes). When it closes to a small circle, or
///   there is no land past that point, the hawk drops them so that they land there instead of after RideHoldSeconds. A player
///   who respawns inside the small circle it closes to is let go as soon as the screen is back: even the glide would leave it.
/// A player who steers out to sea or into the tide dies there (Leonardo 2026-12-12).
/// No hawk (nothing to aim at is known, or the hawk did not carry them): the player stays at the game's point and is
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

    /// <summary>
    /// A ride nobody steers ends this far (m) from where it started, and counts as ending on land with walkable ground this near.
    /// </summary>
    const int RideEndFrom = 160, RideEndTo = 360, RideEndStep = 20;
    const float LandNearMetres = 48f;

    /// <summary>
    /// A circle that closes to less than this (m) ends the ride where it closes: the rest of the ride could leave it.
    /// </summary>
    const float SmallCircleRadius = 300f;

    /// <summary>A dropped player falls about 7 s and glides on about this far (m) (logs of 2026-12-12).</summary>
    const float DropGlideMetres = 50f;

    /// <summary>
    /// The player sees their flight at least this long before the circle ends it with a glide, which they still steer.
    /// </summary>
    const double MinFlightSeconds = 1;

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
    static TideCircle? circleWhileDead; // the last read before the respawn's teleport (NightTideRepository.GetCircle)
    static string aim = ""; // what the hawk faces, for the log
    static Vector2? dropPoint; // the hawk drops the player so that they land here (null = the whole ride)
    static bool reachedDropPoint;
    static bool letGoAtOnce; // respawned inside the small circle the tide closes to
    static int moveTries;
    static long lastMove;
    static int ridesSeen;
    static bool caught;
    static int respawns;

    public static void Update(GameSnapshot snapshot)
    {
        Player? local = snapshot.Local;
        bool inMatch = MatchModeModule.Current == MatchMode.BattleRoyale && local is { IsPlayerAtRoundtable: false };
        HawkRideRepository.UpdateHawkRides(local, crossingWanted: inMatch);

        if (!inMatch || (BattleRoyaleModule.IsDeathmatch && step is Step.None or Step.Dead or Step.Riding))
        {
            if (active)
                Reset();
            return;
        }
        active = true;

        if (safeSince is { } since && Seconds(since) >= NoHawkSafeSeconds)
            EndSafeTime();

        switch (step)
        {
            case Step.None:
                WatchForDeath(local!);
                break;
            case Step.Dead:
                // Standing again, not getting up from a revive (state 2 follows a revive, never a respawn).
                if (local!.HealthPoints > 0 && local.CombatState == 0)
                    StartRespawn(local);
                else
                    circleWhileDead = NightTideRepository.GetCircle(local);
                break;
            case Step.Waking:
                UpdateWaking(local!);
                break;
            case Step.Lifted:
                UpdateLifted(local!);
                break;
            case Step.Riding:
                UpdateRiding(local!);
                WatchForDeath(local!);
                break;
        }
    }

    private static void WatchForDeath(Player local)
    {
        if (!local.IsDead || ReviveGuardService.IsPuttingPlayerDownAgain)
        {
            deadSince = null;
            return;
        }

        deadSince ??= Stopwatch.GetTimestamp();
        if (Seconds(deadSince.Value) < DeathSettleSeconds)
            return;

        deadSince = null;
        circleWhileDead = null;
        Log.Info($"[BR] local player died at ({local.Position.X:F0}, {local.Position.Y:F0}, {local.Position.Z:F0}): respawn on a hawk follows");
        Enter(Step.Dead);
    }

    /// <summary>
    /// The game respawned the player: black screen, face where the circle closes (or the island's middle) and ask for the hawk.
    /// </summary>
    private static void StartRespawn(Player local)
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
        var circle = circleWhileDead;
        if ((circle?.EndCentre ?? IslandMapService.Centre) is not { } target)
        {
            // With nothing to aim at the hawk could fly anywhere, off the island too.
            Log.Error($"[BR] respawn {respawns}: no hawk, no circle and the island's frame is unknown");
            StayOnGround();
            return;
        }

        // Turned before the ride starts (the hawk may keep the heading it starts with), and again with the lift.
        liftYaw = YawToward(groundTarget, target);
        bool landAhead = HasLandAhead(groundTarget, target);
        dropPoint = IsRideCutShort(circle, landAhead) ? target : null;
        reachedDropPoint = false;
        letGoAtOnce = IsInsideLastCircle(groundTarget, circle);
        aim = circle is null
            ? "the island's middle"
            : $"where the circle closes ({target.X:F0}, {target.Y:F0}) to {circle.EndRadius:F0} m, {HorizontalDistance(groundTarget, target):F0} m away{(landAhead ? "" : ", no land past it")}; " +
              $"circle now ({circle.Centre.X:F0}, {circle.Centre.Y:F0}), radius {circle.Radius:F0}, {HorizontalDistance(groundTarget, circle.Centre):F0} m away";
        PlayerRepository.UpdateFacingAngle(local, liftYaw);
        ridesSeen = HawkRideRepository.RidesStarted;
        if (!HawkRideRepository.StartHawkRide(local, RideHoldSeconds))
        {
            StayOnGround();
            return;
        }
        RespawnRepository.SkipLoadingWaits();
        EventFlagRepository.UpdateFlag(GameFlags.Arena.InvincibleFlag, true);
        ScreenBlack();
        Enter(Step.Waking);
    }

    /// <summary>
    /// Until the game lets the character go: the script then starts the ride in its first frame, and the player is lifted.
    /// </summary>
    private static void UpdateWaking(Player local)
    {
        if (HawkRideRepository.RidesStarted == ridesSeen)
        {
            if (Seconds(stepSince) < NoRideSeconds)
                return;
            Log.Error($"[BR] respawn {respawns}: no ride after {NoRideSeconds:F0} s ({RespawnRepository.DescribeSkippedWaits()})");
            RespawnRepository.WaitForLoadingAgain();
            HawkRideRepository.CancelHawkRide();
            ScreenBack(local, "no hawk");
            StayOnGround();
            return;
        }

        RespawnRepository.WaitForLoadingAgain();
        Log.Info($"[BR] respawn {respawns}: the game let the player go after {Seconds(stepSince):F1} s ({RespawnRepository.DescribeSkippedWaits()}), lifting {RespawnLift:F0} m up to ({liftTarget.X:F0}, {liftTarget.Y:F0}, {liftTarget.Z:F0}), facing {aim} (yaw {liftYaw:F0})");
        moveTries = 0;
        caught = false;
        Move(local);
        Enter(Step.Lifted);
    }

    /// <summary>
    /// After the lift: move again if the game undid it, and fade back in once the hawk carries the player (or at the limit).
    /// </summary>
    private static void UpdateLifted(Player local)
    {
        WatchDropPoint(local);
        bool up = local.Position.Y > liftTarget.Y - RespawnLift / 2;
        if (!up && Seconds(lastMove) >= 1 && moveTries < MoveTries)
        {
            Log.Info($"[BR] respawn {respawns}: player at y {local.Position.Y:F0}, not {liftTarget.Y:F0}: lifting again");
            Move(local);
        }

        caught = up && Seconds(stepSince) >= GameFadeSeconds && SidewaysFromLift(local) > CaughtMetres;
        if (!caught && Seconds(stepSince) < SwoopBlackSeconds)
            return;

        ScreenBack(local, caught ? "on the hawk" : "the hawk does not carry them yet");
        EventFlagRepository.UpdateFlag(GameFlags.Arena.InvincibleFlag, false);
        Enter(Step.Riding);
    }

    /// <summary>
    /// The screen is back on the hawk: a player it never carried goes back to the ground; the log says where the ride ended.
    /// </summary>
    private static void UpdateRiding(Player local)
    {
        Vector3 position = local.Position;
        WatchDropPoint(local);
        caught |= SidewaysFromLift(local) > CaughtMetres;
        if (!caught && Seconds(stepSince) >= HangingSeconds && MathF.Abs(position.Y - liftTarget.Y) < CaughtMetres)
        {
            Log.Error($"[BR] respawn {respawns}: still hanging at ({position.X:F0}, {position.Y:F0}, {position.Z:F0}): back to the ground");
            PlayerRepository.UpdatePosition(local, groundTarget + new Vector3(0, 1, 0));
            PlayerRepository.UpdateFacingAngle(local, liftYaw);
            HawkRideRepository.DropFromHawk("the hawk never carried the player");
            StayOnGround();
            return;
        }

        bool landed = Seconds(stepSince) > 2 && !HawkRideRepository.RideHeld && IslandMapService.IsOnWalkableGround(position, GroundSlack);
        if (!landed && Seconds(stepSince) < RidingLimitSeconds && local.HealthPoints > 0)
            return;

        Log.Info($"[BR] respawn {respawns}: ride over after {Seconds(stepSince):F0} s, {SidewaysFromLift(local):F0} m away at ({position.X:F0}, {position.Y:F0}, {position.Z:F0}){(landed ? ", on walkable ground" : "")}");
        Enter(Step.None);
    }

    /// <summary>
    /// Ends the ride where the circle closes, when going on could carry the player out of the circle or off the island.
    /// </summary>
    private static void WatchDropPoint(Player local)
    {
        if (dropPoint is not { } point || !HawkRideRepository.RideHeld)
            return;

        if (letGoAtOnce)
        {
            if (step == Step.Riding)
                HawkRideRepository.DropFromHawk($"respawned inside the last circle, {HorizontalDistance(local.Position, point):F0} m from its centre", letGo: true);
            return;
        }

        reachedDropPoint |= HorizontalDistance(local.Position, point) <= DropGlideMetres;
        if (reachedDropPoint && step == Step.Riding && Seconds(stepSince) >= MinFlightSeconds)
            HawkRideRepository.DropFromHawk($"{HorizontalDistance(local.Position, point):F0} m from where the circle closes");
    }

    /// <summary>
    /// The hawk drops the player where the circle closes instead of flying the whole ride: the circle closes to a small one, or
    /// there is no land past that point.
    /// </summary>
    internal static bool IsRideCutShort(TideCircle? circle, bool landAhead)
    {
        return circle != null && (circle.EndRadius < SmallCircleRadius || !landAhead);
    }

    /// <summary>
    /// The player respawned inside the small circle the tide closes to.
    /// </summary>
    internal static bool IsInsideLastCircle(Vector3 position, TideCircle? circle)
    {
        return circle != null && circle.EndRadius < SmallCircleRadius && HorizontalDistance(position, circle.EndCentre) <= circle.EndRadius;
    }

    /// <summary>
    /// A ride from `from` towards `to` that nobody steers ends on land, wherever in its usual range it ends. False when the
    /// island's frame is unknown.
    /// </summary>
    internal static bool HasLandAhead(Vector3 from, Vector2 to)
    {
        Vector2 start = new(from.X, from.Z);
        Vector2 heading = to - start;
        if (heading.LengthSquared() < 1)
            return false;
        heading = Vector2.Normalize(heading);
        for (int metres = RideEndFrom; metres <= RideEndTo; metres += RideEndStep)
        {
            Vector2 at = start + heading * metres;
            if (!IslandMapService.IsNearWalkable(new Vector3(at.X, from.Y, at.Y), LandNearMetres))
                return false;
        }
        return true;
    }

    private static float SidewaysFromLift(Player local) => HorizontalDistance(local.Position, new Vector2(liftTarget.X, liftTarget.Z));

    static float HorizontalDistance(Vector3 from, Vector2 to) => Vector2.Distance(new Vector2(from.X, from.Z), to);

    static void ScreenBlack()
    {
        EventFlagRepository.UpdateFlag(GameFlags.Arena.BlackScreenFlag, true);
        blackSince = Stopwatch.GetTimestamp();
        dark = true;
    }

    private static void ScreenBack(Player local, string how)
    {
        dark = false;
        EventFlagRepository.UpdateFlag(GameFlags.Arena.FadeInFlag, true);
        Log.Info($"[BR] respawn {respawns}: screen back after {Seconds(blackSince):F1} s of black, player at y {local.Position.Y:F0}, {how}");
    }

    /// <summary>
    /// No hawk this time: the player plays on from the game's respawn point, protected for a moment.
    /// </summary>
    static void StayOnGround()
    {
        EventFlagRepository.UpdateFlag(GameFlags.Arena.InvincibleFlag, true);
        safeSince = Stopwatch.GetTimestamp();
        Log.Info($"[BR] respawn {respawns}: on the ground, invincible for {NoHawkSafeSeconds:F0} s");
        Enter(Step.None);
    }

    static void EndSafeTime()
    {
        safeSince = null;
        EventFlagRepository.UpdateFlag(GameFlags.Arena.InvincibleFlag, false);
    }

    private static void Move(Player local)
    {
        moveTries++;
        lastMove = Stopwatch.GetTimestamp();
        PlayerRepository.UpdatePosition(local, liftTarget);
        PlayerRepository.UpdateFacingAngle(local, liftYaw);
    }

    /// <summary>
    /// The yaw (degrees) that faces from `from` to `to` on the ground plane. Yaw 0 faces -z and +90 faces -x (the Arena's spawns
    /// face each other with yaw 0 at z +19 and yaw 180 at z -15.8), so forward = (-sin yaw, -cos yaw).
    /// </summary>
    internal static float YawToward(Vector3 from, Vector2 to) =>
        MathF.Atan2(-(to.X - from.X), -(to.Y - from.Z)) * 180f / MathF.PI;

    static void Enter(Step next)
    {
        step = next;
        stepSince = Stopwatch.GetTimestamp();
    }

    static double Seconds(long since) => Stopwatch.GetElapsedTime(since).TotalSeconds;

    static void Reset()
    {
        // Never leave the screen black, the player invincible or a hawk waiting for the next match.
        if (dark)
            EventFlagRepository.UpdateFlag(GameFlags.Arena.FadeInFlag, true);
        dark = false;
        if (step is Step.Waking or Step.Lifted)
            EventFlagRepository.UpdateFlag(GameFlags.Arena.InvincibleFlag, false);
        HawkRideRepository.CancelHawkRide();
        RespawnRepository.WaitForLoadingAgain();
        if (safeSince is not null)
            EndSafeTime();
        active = false;
        step = Step.None;
        deadSince = null;
    }

    /// <summary>
    /// Console `br`: the respawn state in a few words.
    /// </summary>
    public static string Describe() => $"respawns {respawns} (hawk hold {RideHoldSeconds} s, {step})";
}
