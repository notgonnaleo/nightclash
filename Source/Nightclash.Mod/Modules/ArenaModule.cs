using System.Numerics;
using Nightclash.Mod.Models;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The Arena match entry, once per match: the screen goes black, the local player is warped into the Nightlord arena,
/// moved to its team's spawn facing the other team (in a Free-for-All to its spot on a circle, facing the centre), then the screen
/// comes back. Every game of the session does this for
/// its own player (the events and the position write touch only the local player).
/// </summary>
public static class ArenaModule
{
    /// <summary>
    /// How long the local player must stand in the expedition before the warp: right after the load the map's events
    /// may not run yet, and a flag set too early could be missed.
    /// </summary>
    const long WarpDelayMs = 3000;

    /// <summary>
    /// Where our warp lands in the Tourney arena, in map metres, and how near counts as arrived. Not the warp's point
    /// 13202100 (z 19): Warp Player 2003[93] puts the player on the map's own player part c0000_0000 at (0, 0, -24)
    /// (MEMORY_MAP §31, two-instance run 2026-12-09).
    /// </summary>
    static readonly Vector3 ArrivalPoint = new(0f, 0f, -24f);
    const float ArrivedWithinMeters = 15f;

    /// <summary>
    /// How long the player stands at the arrival point before the spawn move: a move right after a load is undone (TRAPS).
    /// </summary>
    const long SettleMs = 3000;

    /// <summary>
    /// The spawn move counts once the player stays this near the spawn this long (the game can undo a move, TRAPS).
    /// Until then the move is written again every RetryMoveMs.
    /// </summary>
    const float OnSpawnWithinMeters = 2f;
    const long OnSpawnHoldMs = 1000;
    const long RetryMoveMs = 1000;

    /// <summary>
    /// No arrival or no spawn within this long after the warp: the screen comes back wherever the player is.
    /// </summary>
    public const long EntryTimeoutMs = 60000;

    /// <summary>
    /// Spawns A and B: the Tourney's own player and opponent points, ~35 m apart on the arena's z axis, facing each other.
    /// Yaw 0 faces -z (the map's own start point, rotation 0, faces its opponent), so A (z +19) uses 0 and B (z -15.8) 180
    /// (MEMORY_MAP §31). Y is a little above the floor (-0.86): the player lands within OnSpawnWithinMeters.
    /// </summary>
    static readonly (Vector3 Position, float Yaw, uint CameraFlag)[] Spawns =
    [
        (new Vector3(0f, 0f, 19.0f), 0f, GameFlags.Arena.CameraSpawnAFlag),
        (new Vector3(0f, 0f, -15.8f), 180f, GameFlags.Arena.CameraSpawnBFlag),
    ];

    enum Step
    {
        WaitExpedition, // at the Roundtable or in the first seconds of the expedition
        WaitWarp,       // black screen and warp flag ON, waiting for event 99100900 to take the flag
        WaitArrival,    // warping: waiting for the player to stand at the arrival point
        CheckSpawn,     // moved to the spawn: waiting for the move to hold
        WaitOthers,     // a round reset: on the spawn with the loadout, the screen stays black until every other player is ready too
        Failed,         // the entry timed out before reaching a spawn
        Done,           // the screen is back: this match's entry is over
    }

    static Step step = Step.WaitExpedition;

    internal static string DebugStatus => step.ToString();

    /// <summary>
    /// Times from Environment.TickCount64; 0 = not yet.
    /// </summary>
    static long inExpeditionSinceMs;
    static long warpedAtMs;
    static long heldSinceMs;
    static long lastMoveMs;

    /// <summary>
    /// On its spawn while the arena's events do not run yet (still loading, or waiting for the other player); 0 = not waiting.
    /// </summary>
    static long waitingForEventsSinceMs;

    /// <summary>
    /// A round reset (not the match entry): the screen comes back only once every other player is ready (WaitOthers).
    /// </summary>
    static bool roundReset;
    static long waitOthersSinceMs;

    /// <summary>
    /// Teammates start side by side, this far apart across the arena.
    /// </summary>
    const float TeammateGapMeters = 3f;

    /// <summary>
    /// Where a player out of a round is put before their character is hidden, so far out on their side that nobody sees them there.
    /// </summary>
    const float BenchMeters = 120f, BenchHeight = 3f;

    /// <summary>
    /// A Free-for-All's spawns stand evenly round a circle this wide about the arena's centre (halfway between spawns A and B),
    /// everyone facing the centre (PROJECT_SCOPE Arena 1b, agent's choice). The first player stands on spawn A's side.
    /// </summary>
    static readonly Vector3 ArenaCentre = new(0f, 0f, 1.6f);
    const float FreeForAllRadiusMeters = 15f;

    /// <summary>
    /// This player's own spot, the way it faces, the camera flag for that and the bench: picked at the warp, while every player
    /// is still in the same map.
    /// </summary>
    static Vector3 spawnPosition, bench;
    static float spawnYaw;
    static uint cameraFlag = GameFlags.Arena.CameraSpawnAFlag;
    static string spawnName = "A";

    internal static Vector3 Bench => bench;

    /// <summary>
    /// Places 0, 1, 2, 3, 4 stand at 0, 1, -1, 2, -2.
    /// </summary>
    static int Sideways(int place) => place % 2 == 1 ? (place + 1) / 2 : -place / 2;

    /// <summary>
    /// The player stands on its spawn and the screen is back: the match entry, or a round reset, is over.
    /// </summary>
    public static bool OnSpawn => step == Step.Done;

    /// <summary>
    /// Between two rounds (the screen already black): the player goes back to its spawn, and once the move holds the loadout
    /// is applied again and the screen comes back, as at the match entry.
    /// </summary>
    public static void ReturnToSpawn(Player local)
    {
        long now = Environment.TickCount64;
        warpedAtMs = now; // the give-up timer counts from here
        heldSinceMs = 0;
        roundReset = true;
        MoveToSpawn(local, now);
        step = Step.CheckSpawn;
    }

    public static void Update(GameSnapshot snapshot)
    {
        Player? local = snapshot.Local;
        if (local is null)
            return; // title screen or loading

        bool hasStaminaCost = HasStaminaCostOutOfBattle(MatchModeModule.Current, local);
        if (PlayerRepository.UpdateStaminaCostOutOfBattle(hasStaminaCost))
        {
            Log.Info($"[ARENA] stamina out of battle: {(hasStaminaCost ? "always spent" : "not spent, the game's own rule")}");
        }

        if (local.IsPlayerAtRoundtable)
        {
            if (step != Step.WaitExpedition)
                Reset();
            else if (EventFlagRepository.IsFlagOn(GameFlags.Arena.DirectMatchFlag) == true)
                EventFlagRepository.UpdateFlag(GameFlags.Arena.DirectMatchFlag, false); // left ON in a save by an older version
            return;
        }

        // The mode flag is ON already at the Roundtable, so the expedition itself is checked too.
        if (!MatchModeModule.Current.IsArena() || local.Team != TeamType.Coop)
        {
            inExpeditionSinceMs = 0;
            return;
        }

        long now = Environment.TickCount64;
        switch (step)
        {
            case Step.WaitExpedition:
                if (inExpeditionSinceMs == 0)
                {
                    // Black from the first tick in the expedition, so the player never sees Limveld before the warp.
                    inExpeditionSinceMs = now;
                    EventFlagRepository.UpdateFlag(GameFlags.Arena.BlackScreenFlag, true);
                    Log.Info("[ARENA] Arena expedition loaded: screen black until the arena");
                }
                if (now - inExpeditionSinceMs < WarpDelayMs)
                    return;

                PickSpawn(snapshot);
                EventFlagRepository.UpdateFlag(GameFlags.Arena.WarpFlag, true);
                warpedAtMs = now;
                step = Step.WaitWarp;
                Log.Info($"[ARENA] Arena expedition for {WarpDelayMs} ms: warp flag {GameFlags.Arena.WarpFlag} ON");
                break;

            case Step.WaitWarp:
                if (GaveUp(now))
                    return;

                // The warp event turns the flag OFF when it takes it.
                if (EventFlagRepository.IsFlagOn(GameFlags.Arena.WarpFlag) == false)
                {
                    step = Step.WaitArrival;
                    heldSinceMs = 0;
                    Log.Info("[ARENA] event 99100900 took the warp flag: warping into the arena");
                }
                break;

            case Step.WaitArrival:
                if (GaveUp(now))
                    return;

                if (!local.IsInArena || Vector3.Distance(local.Position, ArrivalPoint) > ArrivedWithinMeters)
                {
                    heldSinceMs = 0;
                    return;
                }

                if (heldSinceMs == 0)
                {
                    heldSinceMs = now;
                    // The map load can clear the black screen: turn it on again before anyone sees the move.
                    EventFlagRepository.UpdateFlag(GameFlags.Arena.BlackScreenFlag, true);
                    Log.Info($"[ARENA] arrived at {Format(local.Position)}: screen black until the spawn move holds");
                }

                if (now - heldSinceMs >= SettleMs)
                {
                    MoveToSpawn(local, now);
                    step = Step.CheckSpawn;
                    heldSinceMs = 0;
                }
                break;

            case Step.CheckSpawn:
                if (GaveUp(now))
                    return;

                float offBy = Vector3.Distance(local.Position, spawnPosition);
                if (offBy > OnSpawnWithinMeters)
                {
                    heldSinceMs = 0;
                    if (now - lastMoveMs >= RetryMoveMs)
                    {
                        Log.Info($"[ARENA] at {Format(local.Position)}, {offBy:F1} m off the spawn: moving again");
                        MoveToSpawn(local, now);
                    }
                    return;
                }

                // The black screen event has not taken its flag: the arena does not run yet. A fade-in asked for now would be
                // lost under the black screen, and the round would start with this player blind and frozen.
                if (EventFlagRepository.IsFlagOn(GameFlags.Arena.BlackScreenFlag) != false) // unreadable: wait too
                {
                    if (waitingForEventsSinceMs == 0)
                    {
                        waitingForEventsSinceMs = now;
                        Log.Info("[ARENA] on the spawn, but the arena's events do not run yet: waiting");
                    }
                    heldSinceMs = 0;
                    return;
                }
                if (waitingForEventsSinceMs != 0)
                {
                    Log.Info($"[ARENA] the arena's events run after {now - waitingForEventsSinceMs} ms of waiting");
                    waitingForEventsSinceMs = 0;
                }

                if (heldSinceMs == 0)
                    heldSinceMs = now;

                if (now - heldSinceMs >= OnSpawnHoldMs && roundReset)
                {
                    ArenaLoadoutModule.GiveArenaLoadout(local);
                    waitOthersSinceMs = now;
                    step = Step.WaitOthers;
                    break;
                }

                if (now - heldSinceMs >= OnSpawnHoldMs)
                {
                    ArenaLoadoutModule.GiveArenaLoadout(local);
                    EventFlagRepository.UpdateFlag(GameFlags.Arena.FadeInFlag, true);
                    step = Step.Done;
                    Log.Info($"[ARENA] on spawn {spawnName}: screen back");
                }
                break;

            case Step.WaitOthers:
                WaitForOthers(snapshot, now);
                break;

            case Step.Failed:
            case Step.Done:
                break;
        }
    }

    /// <summary>
    /// The game spends no stamina out of battle, and it never counts a fight between players as a battle: in the arena it always costs.
    /// </summary>
    internal static bool HasStaminaCostOutOfBattle(MatchMode mode, Player local)
    {
        return mode.IsArena() && local.IsInArena;
    }

    /// <summary>
    /// Every game must pick a spawn of its own without talking, and without waiting for the other players' characters to load.
    /// A Free-for-All: the player's place in the match's list of players gives their spot on the circle. Otherwise in a match with
    /// teams the teams say which spawn; without them the session host takes spawn A, a client B (1v1). No session: A.
    /// </summary>
    static void PickSpawn(GameSnapshot snapshot)
    {
        SessionRole role = snapshot.Role;
        if (MatchModeModule.Current == MatchMode.FreeForAll && MatchTeams.OwnPlace is { } spot)
        {
            (spawnPosition, spawnYaw) = FreeForAllSpawn(spot.Place, spot.Count);
            cameraFlag = CameraFlagFor(spawnYaw);
            Vector3 outward = Vector3.Normalize(new Vector3(spawnPosition.X - ArenaCentre.X, 0f, spawnPosition.Z - ArenaCentre.Z));
            bench = ArenaCentre + outward * BenchMeters + new Vector3(0f, BenchHeight, 0f);
            spawnName = $"{spot.Place + 1} of {spot.Count} (circle)";
        }
        else
        {
            (int team, int place) = GetSpawnPlace(MatchTeams.Own, role);
            var spawn = Spawns[team == 0 ? 0 : 1];
            spawnPosition = GetTeamSpawn(team, place);
            spawnYaw = spawn.Yaw;
            cameraFlag = spawn.CameraFlag;
            bench = new(team == 0 ? BenchMeters : -BenchMeters, BenchHeight, spawnPosition.Z + place * TeammateGapMeters);
            spawnName = $"{(team == 0 ? "A" : "B")}, place {place + 1}";
        }
        Log.Info($"[ARENA] session role {role}, {snapshot.Players.Count} player(s) loaded: this player takes spawn {spawnName}");
    }

    /// <summary>
    /// The team's spawn (0 = A) and the place beside it: the player's own in their team; without teams the host takes A, a guest B.
    /// </summary>
    internal static (int Team, int Place) GetSpawnPlace((int Team, int Place)? own, SessionRole role)
    {
        if (own != null)
        {
            return own.Value;
        }
        return (role == SessionRole.Client ? 1 : 0, 0);
    }

    /// <summary>
    /// Where place `place` of a team stands: beside the team's spawn, TeammateGapMeters from the next teammate.
    /// </summary>
    internal static Vector3 GetTeamSpawn(int team, int place)
    {
        Vector3 spawn = Spawns[team == 0 ? 0 : 1].Position;
        return spawn + new Vector3(Sideways(place) * TeammateGapMeters, 0f, 0f);
    }

    /// <summary>
    /// Spot `place` of `count` on the Free-for-All circle and the yaw that faces the centre. Yaw θ faces (-sin θ, -cos θ) on (x, z)
    /// (yaw 0 faces -z, as spawn A does), so the spot at angle θ, (sin θ, cos θ) out from the centre, faces it with yaw θ.
    /// Two players get spawn A's and B's sides.
    /// </summary>
    internal static (Vector3 Position, float Yaw) FreeForAllSpawn(int place, int count)
    {
        int spots = Math.Max(count, 2);
        double angle = 2 * Math.PI * (place % spots) / spots;
        // Rounded to the centimetre: sin(pi) is not exactly 0.
        float x = MathF.Round((float)(FreeForAllRadiusMeters * Math.Sin(angle)), 2);
        float z = MathF.Round((float)(FreeForAllRadiusMeters * Math.Cos(angle)), 2);
        return (ArenaCentre + new Vector3(x, 0f, z), (float)(angle * 180 / Math.PI));
    }

    /// <summary>
    /// The camera event for the yaw nearest to `yaw` among 0 / 90 / 180 / 270.
    /// </summary>
    internal static uint CameraFlagFor(float yaw) => ((int)MathF.Floor(((yaw % 360f + 360f) % 360f + 45f) / 90f) % 4) switch
    {
        1 => GameFlags.Arena.CameraYaw90Flag,
        2 => GameFlags.Arena.CameraSpawnBFlag,
        3 => GameFlags.Arena.CameraYaw270Flag,
        _ => GameFlags.Arena.CameraSpawnAFlag,
    };

    private static void MoveToSpawn(Player local, long now)
    {
        PlayerRepository.UpdatePosition(local, spawnPosition);
        PlayerRepository.UpdateFacingAngle(local, spawnYaw);
        EventFlagRepository.UpdateFlag(cameraFlag, true);
        lastMoveMs = now;
        Log.Info($"[ARENA] moved from {Format(local.Position)} to spawn {spawnName} {Format(spawnPosition)}, yaw {spawnYaw:F0}");
    }

    /// <summary>
    /// Past EntryTimeoutMs since the warp: bring the screen back wherever the player is, so nobody stays stuck in black.
    /// </summary>
    /// <summary>
    /// A round reset: nobody sees another player stand up or heal. The screen comes back once every other player of the match is up
    /// with their HP full (healed on their spawn by the loadout), or after WaitOthersGiveUpMs.
    /// </summary>
    static void WaitForOthers(GameSnapshot snapshot, long now)
    {
        const long WaitOthersGiveUpMs = 15000;

        List<Player> waitingFor = [.. snapshot.Players.Where(player => !player.IsLocalPlayer && !IsReadyForRound(player))];
        bool gaveUp = now - waitOthersSinceMs >= WaitOthersGiveUpMs;
        if (waitingFor.Count > 0 && !gaveUp)
        {
            return;
        }

        if (gaveUp && waitingFor.Count > 0)
        {
            Log.Error($"[ARENA] {waitingFor.Count} player(s) still not ready after {WaitOthersGiveUpMs / 1000} s: screen back anyway");
        }
        EventFlagRepository.UpdateFlag(GameFlags.Arena.FadeInFlag, true);
        step = Step.Done;
        roundReset = false;
        Log.Info($"[ARENA] on spawn {spawnName}, everyone ready after {now - waitOthersSinceMs} ms: screen back");
    }

    /// <summary>
    /// The player stands (not down, not getting up) with their HP full.
    /// </summary>
    internal static bool IsReadyForRound(Player player)
    {
        const float FullWithin = 0.99f; // of the maximum HP

        return player.CombatState == 0 && player.HealthPoints >= player.MaxHealthPoints * FullWithin;
    }

    static bool GaveUp(long now)
    {
        if (now - warpedAtMs < EntryTimeoutMs)
            return false;

        EventFlagRepository.UpdateFlag(GameFlags.Arena.WarpFlag, false);
        EventFlagRepository.UpdateFlag(GameFlags.Arena.BlackScreenFlag, false);
        EventFlagRepository.UpdateFlag(GameFlags.Arena.FadeInFlag, true);
        Log.Info($"[ARENA] gave up: no arrival or spawn within {EntryTimeoutMs / 1000} s of the warp (step {step}), screen back where the player is");
        step = Step.Failed;
        return true;
    }

    /// <summary>
    /// Forget this match. A warp flag nobody took is turned OFF, or it would warp the player at the next expedition's load.
    /// </summary>
    static void Reset()
    {
        if (step == Step.WaitWarp)
            EventFlagRepository.UpdateFlag(GameFlags.Arena.WarpFlag, false);

        Log.Info($"[ARENA] back at the Roundtable (entry was {step}): ready for the next match");
        EventFlagRepository.UpdateFlag(GameFlags.Arena.DirectMatchFlag, false);
        EventFlagRepository.UpdateFlag(GameFlags.Arena.ReturnToRoundtableFlag, false);
        step = Step.WaitExpedition;
        inExpeditionSinceMs = 0;
        heldSinceMs = 0;
        waitingForEventsSinceMs = 0;
        roundReset = false;
    }

    static string Format(Vector3 position) => $"({position.X:F1}, {position.Y:F1}, {position.Z:F1})";
}
