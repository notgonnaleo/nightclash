using System.Numerics;
using Nightclash.Mod.Models;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The Arena match entry, once per match: the screen goes black, the local player is warped into the Nightlord arena,
/// moved to its side's spawn facing the other side, then the screen comes back. Every game of the session does this for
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
        Failed,         // the entry timed out before reaching a spawn
        Done,           // the screen is back: this match's entry is over
    }

    static Step step = Step.WaitExpedition;
    // Direct matchmaking enters from the Roundtable. Card-based Arena still waits for a loaded expedition.
    static bool directEntry;

    internal static string DebugStatus => $"{step}{(directEntry ? " (direct)" : "")}";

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
    /// 0 = spawn A, 1 = spawn B. Picked at the warp, while every player is still in the same map.
    /// </summary>
    static int spawnIndex;

    /// <summary>
    /// The player stands on its spawn and the screen is back: the match entry, or a round reset, is over.
    /// </summary>
    public static bool OnSpawn => step == Step.Done;

    /// <summary>
    /// Starts only the matchmade Arena path. Battle Royale will let the game depart through its normal expedition flow.
    /// </summary>
    public static void BeginDirectEntry(bool isHost, long now)
    {
        spawnIndex = isHost ? 0 : 1;
        warpedAtMs = now;
        heldSinceMs = 0;
        EventFlagRepository.Set(GameFlags.Arena.WinFlag, false);
        EventFlagRepository.Set(GameFlags.Arena.LoseFlag, false);
        EventFlagRepository.Set(GameFlags.Arena.DirectMatchFlag, true);
        EventFlagRepository.Set(GameFlags.Arena.BlackScreenFlag, true);
        EventFlagRepository.Set(GameFlags.Arena.WarpFlag, true);
        directEntry = true;
        step = Step.WaitWarp;
        Log.Info($"[ARENA] direct warp requested for spawn {SpawnName()}");
    }

    public static void AbortDirectEntry()
    {
        CancelDirectEntry();
        step = Step.Failed;
        EventFlagRepository.Set(GameFlags.Arena.ReturnToRoundtableFlag, true);
    }

    public static void CancelDirectEntry()
    {
        EventFlagRepository.Set(GameFlags.Arena.WarpFlag, false);
        EventFlagRepository.Set(GameFlags.Arena.BlackScreenFlag, false);
        EventFlagRepository.Set(GameFlags.Arena.FadeInFlag, true);
        Reset();
    }

    /// <summary>
    /// Between two rounds (the screen already black): the player goes back to its spawn, and once the move holds the kit
    /// is applied again and the screen comes back, as at the match entry.
    /// </summary>
    public static void ReturnToSpawn(LocalPlayer local)
    {
        long now = Environment.TickCount64;
        warpedAtMs = now; // the give-up timer counts from here
        heldSinceMs = 0;
        MoveToSpawn(local, now);
        step = Step.CheckSpawn;
    }

    public static void Update(Session session)
    {
        LocalPlayer? local = session.Local;
        if (local is null)
            return; // title screen or loading

        if (local.IsPlayerAtRoundtable && !(directEntry && step is Step.WaitWarp or Step.WaitArrival))
        {
            if (step != Step.WaitExpedition)
                Reset();
            else if (EventFlagRepository.IsOn(GameFlags.Arena.DirectMatchFlag))
                CancelDirectEntry();
            return;
        }

        // The mode flag is ON already at the Roundtable, so the expedition itself is checked too.
        if (!directEntry && (MatchModeModule.Current != MatchMode.Arena || local.Team != TeamType.Coop))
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
                    EventFlagRepository.Set(GameFlags.Arena.BlackScreenFlag, true);
                    Log.Info("[ARENA] Arena expedition loaded: screen black until the arena");
                }
                if (now - inExpeditionSinceMs < WarpDelayMs)
                    return;

                spawnIndex = PickSpawn(session);
                EventFlagRepository.Set(GameFlags.Arena.WarpFlag, true);
                warpedAtMs = now;
                step = Step.WaitWarp;
                Log.Info($"[ARENA] Arena expedition for {WarpDelayMs} ms: warp flag {GameFlags.Arena.WarpFlag} ON");
                break;

            case Step.WaitWarp:
                if (GaveUp(now))
                    return;

                // The warp event turns the flag OFF when it takes it.
                if (!EventFlagRepository.IsOn(GameFlags.Arena.WarpFlag))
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
                    EventFlagRepository.Set(GameFlags.Arena.BlackScreenFlag, true);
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

                var spawn = Spawns[spawnIndex];
                float offBy = Vector3.Distance(local.Position, spawn.Position);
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
                if (EventFlagRepository.IsOn(GameFlags.Arena.BlackScreenFlag))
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

                if (now - heldSinceMs >= OnSpawnHoldMs)
                {
                    ArenaLoadoutModule.QueueApply(local);
                    EventFlagRepository.Set(GameFlags.Arena.FadeInFlag, true);
                    step = Step.Done;
                    Log.Info($"[ARENA] on spawn {SpawnName()}: screen back");
                }
                break;

            case Step.Failed:
            case Step.Done:
                break;
        }
    }

    /// <summary>
    /// Both games must pick different spawns without talking, and without waiting for the other player's character to load:
    /// the session host takes spawn A, a client B (1v1; with more players every client takes B). No session: A.
    /// </summary>
    static int PickSpawn(Session session)
    {
        SessionRole role = session.Role;

        // Couldn't this be just a mere boolean try parse? 
        int index = role == SessionRole.Client ? 1 : 0;
        Log.Info($"[ARENA] session role {role}, {session.Players.Count} player(s) loaded: this player takes spawn {(index == 0 ? "A" : "B")}");
        return index;
    }

    static void MoveToSpawn(LocalPlayer local, long now)
    {
        var spawn = Spawns[spawnIndex];
        local.Teleport(spawn.Position, spawn.Yaw);
        EventFlagRepository.Set(spawn.CameraFlag, true);
        lastMoveMs = now;
        Log.Info($"[ARENA] moved from {Format(local.Position)} to spawn {SpawnName()} {Format(spawn.Position)}, yaw {spawn.Yaw}");
    }

    /// <summary>
    /// Past EntryTimeoutMs since the warp: bring the screen back wherever the player is, so nobody stays stuck in black.
    /// </summary>
    static bool GaveUp(long now)
    {
        if (now - warpedAtMs < EntryTimeoutMs)
            return false;

        EventFlagRepository.Set(GameFlags.Arena.WarpFlag, false);
        EventFlagRepository.Set(GameFlags.Arena.BlackScreenFlag, false);
        EventFlagRepository.Set(GameFlags.Arena.FadeInFlag, true);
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
            EventFlagRepository.Set(GameFlags.Arena.WarpFlag, false);

        Log.Info($"[ARENA] back at the Roundtable (entry was {step}): ready for the next match");
        EventFlagRepository.Set(GameFlags.Arena.DirectMatchFlag, false);
        EventFlagRepository.Set(GameFlags.Arena.ReturnToRoundtableFlag, false);
        directEntry = false;
        step = Step.WaitExpedition;
        inExpeditionSinceMs = 0;
        heldSinceMs = 0;
        waitingForEventsSinceMs = 0;
    }

    static string SpawnName() => spawnIndex == 0 ? "A" : "B";

    static string Format(Vector3 position) => $"({position.X:F1}, {position.Y:F1}, {position.Z:F1})";
}
