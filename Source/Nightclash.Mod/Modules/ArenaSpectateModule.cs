using System.Numerics;
using Nightclash.Mod.Models;
using Nightclash.Mod.Services;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// A player beaten in an Arena round while a teammate fights on watches that teammate until the round ends (Leonardo 2026-11-24).
/// They watch from the down (their downed body), or once up again when that body could not be moved; their character has to go out of the way:
/// 1. the screen black and the player frozen, with no collision and no gravity, and moved to a bench far out of the arena;
/// 2. once every other game has drawn them there, hidden: the character is gone on this game, and the others stop getting its
///    position, so for them it stays on the bench;
/// 3. the hidden character follows a living teammate every tick, and the camera with it; once the camera is there the screen comes
///    back (still frozen). Left / right mouse click watch another one.
/// So the player never sees their own body dragged to the bench.
/// ArenaRoundModule starts it when the local player falls and stops it before everyone goes back to their spawns. In a Free-for-All
/// the player watches the rivals still standing in the same way.
/// </summary>
public static class ArenaSpectateModule
{
    const long GhostAfterMs = 300; // the event that takes gravity away has run
    const long RetryMoveMs = 1000;
    const long MoveGiveUpMs = 6000;
    const float OnBenchWithinMeters = 5f;
    const long HideAfterMs = 1500; // the bench position has reached the other games
    const long FollowAfterMs = 700; // the event that hides the character has run
    const long ScreenBackAfterMs = 300; // the camera has followed the character to the teammate

    enum Step { Off, GoingToBench, OnBench, Hidden, Watching, Stuck }

    static Step step = Step.Off;
    static long stepSinceMs, lastMoveMs;
    static ulong? watched;
    static bool screenBack;
    static readonly SpectatorSwitch choice = new();
    static string watching = "your team"; // who the player can watch, as the toast says it

    public static bool IsOn => step != Step.Off;

    /// <summary>
    /// The move to the bench did not hold: no watching from here.
    /// </summary>
    public static bool IsStuck => step == Step.Stuck;

    internal static string DebugStatus => step.ToString();

    /// <summary>
    /// `who`: who the player can watch, as the toast says it ("your team", "the players still standing").
    /// </summary>
    public static void Start(string who)
    {
        EventFlagRepository.UpdateFlag(GameFlags.Arena.BlackScreenFlag, true); // black and frozen
        EventFlagRepository.UpdateFlag(GameFlags.Arena.GhostFlag, true);
        lastMoveMs = 0;
        watched = null;
        screenBack = false;
        watching = who;
        Enter(Step.GoingToBench);
        Log.Info($"[ROUND] out of this round, {who} fight on: going to the bench, then watching");
    }

    /// <summary>
    /// Every tick while it is on. `standing`: the teammates still in the round; `team`: all of them, so that the camera stays on the
    /// last one watched when the round ends.
    /// </summary>
    public static void Update(Player local, List<Player> team, List<Player> standing)
    {
        long now = Environment.TickCount64;
        long inStep = now - stepSinceMs;
        switch (step)
        {
            case Step.GoingToBench:
                if (inStep < GhostAfterMs)
                    return;
                if (lastMoveMs != 0 && Vector3.Distance(local.Position, ArenaModule.Bench) <= OnBenchWithinMeters)
                {
                    Enter(Step.OnBench);
                    return;
                }
                if (inStep >= MoveGiveUpMs)
                {
                    // Hidden here they would stay in everyone's way on the other games, so they wait for the round where they are.
                    Log.Error($"[ROUND] the move to the bench did not hold (at {local.Position}): no watching this round");
                    Enter(Step.Stuck);
                    return;
                }
                if (now - lastMoveMs >= RetryMoveMs)
                {
                    lastMoveMs = now;
                    Move(local, ArenaModule.Bench);
                }
                return;

            case Step.OnBench:
                if (inStep < HideAfterMs)
                    return;
                EventFlagRepository.UpdateFlag(GameFlags.Arena.HideFlag, true);
                Enter(Step.Hidden);
                return;

            case Step.Hidden:
                if (inStep < FollowAfterMs)
                    return;
                ToastRepository.ShowToast($"You are out of this round: left / right click watch {watching}");
                Enter(Step.Watching);
                return;

            case Step.Watching:
                List<Player> watchable = GetWatchablePlayers(team, standing, watched);
                if (choice.Choose(watchable, watched, local.Position) is not { } target)
                    return;
                if (watched != target.SessionId)
                {
                    watched = target.SessionId;
                    Log.Info($"[ROUND] watching player {target.SessionId:X}");
                }
                Move(local, target.Position);
                if (!screenBack && inStep >= ScreenBackAfterMs)
                {
                    EventFlagRepository.UpdateFlag(GameFlags.Arena.FreezeFlag, true); // the screen back, still frozen
                    screenBack = true;
                }
                return;
        }
    }

    /// <summary>
    /// Whom the player can watch: who is still in the round, else the last one watched (the round is over).
    /// </summary>
    internal static List<Player> GetWatchablePlayers(List<Player> team, List<Player> standing, ulong? watched)
    {
        return standing.Count > 0 ? standing : [.. team.Where(player => player.SessionId == watched)];
    }

    /// <summary>
    /// The round is over, or the match: the character is back to normal. Also turns OFF a flag left in the save by a game that was
    /// closed while its player watched.
    /// </summary>
    public static void Stop()
    {
        if (step != Step.Off)
            Log.Info($"[ROUND] watching over ({step})");
        step = Step.Off;
        foreach (uint flag in (uint[])[GameFlags.Arena.HideFlag, GameFlags.Arena.GhostFlag, GameFlags.Arena.FreezeFlag])
            if (EventFlagRepository.IsFlagOn(flag) == true)
                EventFlagRepository.UpdateFlag(flag, false);
    }

    private static void Move(Player local, Vector3 to)
    {
        // False while the character is being rebuilt: next time.
        PlayerRepository.UpdatePosition(local, to);
    }

    static void Enter(Step next)
    {
        step = next;
        stepSinceMs = Environment.TickCount64;
    }
}
