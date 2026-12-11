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
/// From the moment the respawned player stands until the screen is back on the hawk they take no damage (our InvincibleFlag,
/// the Arena's between-rounds protection): a rival waiting at the respawn point cannot hit them (Leonardo 2026-12-10).
/// Respawn far (the Rust build's RW-7, respawn_far.rs, 1:1; Leonardo 2026-12-10): while no tide circle exists the local player's
/// ground positions are kept (standing or walking, at least PlaceMinApart apart, the newest PlacePool). A respawn closer than
/// FarEnough to another player starts the hawk above the kept place farthest from every other player instead of above the
/// game's respawn point. Once a circle closes a kept place may lie outside it: the game's point (inside the circle) stays.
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
    /// Behind the black screen: the lift waits this long (the respawn's get-up; 1 s until 2026-12-10, shortened so the player
    /// spends less time at the respawn point; a lift the game undoes is tried again). The script starts the ride about 2-2.5 s
    /// after the lift, then the hawk swoops in and grabs the player: the screen comes back HawkCatchSeconds after the ride
    /// started (Leonardo's 2026-12-10 run: back at the ride start showed the player falling under the hawk), at the latest
    /// FadeInAfterLiftSeconds after the lift.
    /// </summary>
    const double LiftAfterBlackSeconds = 0.3;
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

    /// <summary>
    /// The middle of the expedition map (world x, z): the initial 700 m tide circle of PlayAreaCreateCommonParam row 0 (area 60,
    /// grid 44 38, local (-128, -128); MEMORY_MAP §16). World = (tile x - 42) * 256 + local x, (tile z - 37) * 256 + local z
    /// (checked on the 2026-12-10 drops: m60_44_36 local (-31, -2) = world (481, -258)).
    /// A respawn ride with no route flies straight ahead for RideHoldSeconds (~17 m/s, ~250 m): the lifted player faces this
    /// point so the ride never carries them off the island (2026-12-11, a player dropped outside the map) [HYPOTHESIS until that
    /// player's log is read].
    /// </summary>
    static readonly Vector2 MapCentre = new(384f, 128f);

    // Respawn far (values of the Rust build's respawn_far.rs).
    /// <summary>No move when the respawn point is already this far (m) from every other player.</summary>
    const float FarEnough = 300f;
    /// <summary>A place is kept at most this often.</summary>
    const double PlaceEverySeconds = 5;
    /// <summary>A place counts only after the player moved slower than PlaceMaxSpeed this long: a hawk ride flies at ~17 m/s
    /// with the ground byte set, so ride positions in the air never enter the pool.</summary>
    const double PlaceSettleSeconds = 2;
    /// <summary>Horizontal metres per second between two ticks; a sprint is about 7.</summary>
    const float PlaceMaxSpeed = 9f;
    /// <summary>A place is kept only this far (m) from every kept one.</summary>
    const float PlaceMinApart = 100f;
    /// <summary>The pool keeps this many places (the oldest goes first).</summary>
    const int PlacePool = 64;

    static readonly List<Vector3> places = [];
    static long? lastPlaceAt;
    static (long At, Vector3 Position)? placePrevious;
    static long? slowSince;

    enum Step { None, Dead, Black, Lifted }

    static bool active;
    static Step step;
    static long? deadSince;
    static long stepSince;
    static Vector3 liftTarget;
    static float liftYaw;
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
                RecordPlace(exeBase, local!);
                WatchForDeath(local!);
                break;
            case Step.Dead:
                // Standing again, not getting up from a revive (state 2 follows a revive, never a respawn).
                if (local!.HealthPoints > 0 && local.CombatState == 0)
                {
                    EventFlagRepository.Set(exeBase, GameFlags.Arena.BlackScreenFlag, true);
                    EventFlagRepository.Set(exeBase, GameFlags.Arena.InvincibleFlag, true);
                    Enter(Step.Black);
                }
                break;
            case Step.Black:
                if (Seconds(stepSince) < LiftAfterBlackSeconds)
                    break;
                respawns++;
                Log.Info($"[BR] respawn {respawns}: the game put the player at ({local!.Position.X:F0}, {local.Position.Y:F0}, {local.Position.Z:F0})");
                liftTarget = ChooseRespawnPlace(exeBase, local, players) + new Vector3(0, RespawnLift, 0);
                liftYaw = YawToward(liftTarget, MapCentre);
                moveTries = 0;
                Log.Info($"[BR] respawn {respawns}: lifting to ({liftTarget.X:F0}, {liftTarget.Y:F0}, {liftTarget.Z:F0}), {RespawnLift:F0} m up, facing the map centre (yaw {liftYaw:F0}), onto a hawk behind a black screen");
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

    /// <summary>
    /// Keeps the local player's ground positions while no circle exists (the Rust build's record_place).
    /// </summary>
    static void RecordPlace(nint exeBase, Player local)
    {
        long now = Stopwatch.GetTimestamp();
        if (BattleRoyaleModule.IsDayTwo(exeBase) || local.CombatState != 0 || local.HealthPoints == 0 || !PlayerRepository.IsOnGround(exeBase, local))
        {
            placePrevious = null;
            slowSince = null;
            return;
        }

        Vector3 position = local.Position;
        bool slow = false;
        if (placePrevious is { } previous)
        {
            double seconds = Stopwatch.GetElapsedTime(previous.At, now).TotalSeconds;
            float horizontal = Vector2.Distance(new Vector2(position.X, position.Z), new Vector2(previous.Position.X, previous.Position.Z));
            slow = seconds > 0 && horizontal / seconds <= PlaceMaxSpeed;
        }
        placePrevious = (now, position);
        if (!slow)
        {
            slowSince = null;
            return;
        }

        slowSince ??= now;
        if (Stopwatch.GetElapsedTime(slowSince.Value, now).TotalSeconds < PlaceSettleSeconds)
            return;
        if (lastPlaceAt is { } last && Stopwatch.GetElapsedTime(last, now).TotalSeconds < PlaceEverySeconds)
            return;
        lastPlaceAt = now;
        if (places.Any(place => Vector3.Distance(place, position) < PlaceMinApart))
            return;
        places.Add(position);
        if (places.Count > PlacePool)
            places.RemoveAt(0);
    }

    /// <summary>
    /// Where the respawn's hawk starts (the Rust build's respawn_far step): the game's point when a circle is closing, when it is
    /// already FarEnough from every other player, or when no kept place is farther; else the kept place whose nearest other
    /// player is the farthest.
    /// </summary>
    static Vector3 ChooseRespawnPlace(nint exeBase, Player local, List<Player> players)
    {
        Vector3 here = local.Position;
        if (!BattleRoyaleModule.NoCircleClosing(exeBase))
        {
            Log.Info($"[BR] respawn {respawns}: a circle is closing: the game's respawn point stays");
            return here;
        }

        List<Vector3> others = players.Where(p => !p.IsLocalPlayer).Select(p => p.Position).ToList();
        float Nearest(Vector3 point) => others.Count == 0 ? float.PositiveInfinity : others.Min(other => Vector3.Distance(point, other));

        float hereNearest = Nearest(here);
        if (hereNearest >= FarEnough)
        {
            Log.Info($"[BR] respawn {respawns}: {(others.Count == 0 ? "no other player" : $"{hereNearest:F0} m from the nearest player")}: the game's respawn point stays");
            return here;
        }

        (Vector3 Place, float Nearest)? best = null;
        foreach (Vector3 place in places)
        {
            float nearest = Nearest(place);
            if (best is null || nearest > best.Value.Nearest)
                best = (place, nearest);
        }
        if (best is { } chosen && chosen.Nearest > hereNearest)
        {
            Log.Info($"[BR] respawn {respawns}: moved to ({chosen.Place.X:F0}, {chosen.Place.Y:F0}, {chosen.Place.Z:F0}), {chosen.Nearest:F0} m from the nearest player (the game's point was {hereNearest:F0} m; {places.Count} place(s) kept)");
            return chosen.Place;
        }
        Log.Info($"[BR] respawn {respawns}: no kept place is farther ({places.Count} kept): the game's respawn point stays, {hereNearest:F0} m from the nearest player");
        return here;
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
            EventFlagRepository.Set(exeBase, GameFlags.Arena.InvincibleFlag, false);
            Log.Info($"[BR] respawn {respawns}: screen back, player at y {local.Position.Y:F0}, {(riding ? "on the hawk" : "the ride has not started")}, no longer invincible");
            Enter(Step.None);
        }
    }

    static void Move(nint exeBase, Player local, Vector3 target)
    {
        moveTries++;
        lastMove = Stopwatch.GetTimestamp();
        PlayerRepository.SetLocalPosition(exeBase, local, target, liftYaw);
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
        // Never leave the screen black or the player invincible.
        if (step is Step.Black or Step.Lifted)
        {
            EventFlagRepository.Set(exeBase, GameFlags.Arena.FadeInFlag, true);
            EventFlagRepository.Set(exeBase, GameFlags.Arena.InvincibleFlag, false);
        }
        active = false;
        step = Step.None;
        deadSince = null;
        places.Clear();
        lastPlaceAt = null;
        placePrevious = null;
        slowSince = null;
    }

    /// <summary>
    /// Console `br`: the respawn state in a few words.
    /// </summary>
    public static string Describe() => $"respawns {respawns} (hawk hold {RideHoldSeconds} s, {step}, {places.Count} respawn place(s) kept)";
}
