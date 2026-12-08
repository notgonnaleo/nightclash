using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The Arena match entry: once the expedition of an Arena card has started, warp the local player into the Nightlord arena,
/// once per match. Every game of the session does this for its own player (the warp event moves only the local player).
/// </summary>
public static class ArenaModule
{
    /// <summary>
    /// How long the local player must stand in the expedition before the warp: right after the load the map's events
    /// may not run yet, and a flag set too early could be missed.
    /// </summary>
    const long WarpDelayMs = 3000;

    enum Step
    {
        WaitExpedition, // at the Roundtable or in the first seconds of the expedition
        WaitWarp, // the warp flag is ON, waiting for event 99100900 to take it
        Warped, // the event took it: this match's entry is done
    }

    static Step step = Step.WaitExpedition;

    /// <summary>
    /// When the local player was first seen in an Arena expedition (Environment.TickCount64), 0 = not yet.
    /// </summary>
    static long inExpeditionSinceMs;

    public static void Update(nint exeBase, List<Player> players)
    {
        Player? local = players.FirstOrDefault(p => p.IsLocalPlayer);
        if (local is null)
            return; // title screen or loading

        // Back at the Roundtable: the match is over, the next Arena expedition warps again.
        if (local.IsPlayerAtRoundtable)
        {
            if (step != Step.WaitExpedition)
                Reset(exeBase);
            return;
        }

        // The mode flag is ON already at the Roundtable, so the expedition itself is checked too.
        if (MatchModeModule.Current != MatchMode.Arena || local.Team != TeamType.Coop)
        {
            inExpeditionSinceMs = 0;
            return;
        }

        switch (step)
        {
            case Step.WaitExpedition:
                long now = Environment.TickCount64;
                if (inExpeditionSinceMs == 0)
                    inExpeditionSinceMs = now;
                if (now - inExpeditionSinceMs < WarpDelayMs)
                    return;

                EventFlagRepository.Set(exeBase, GameFlags.Arena.WarpFlag, true);
                step = Step.WaitWarp;
                Log.Info($"[ARENA] Arena expedition for {WarpDelayMs} ms: warp flag {GameFlags.Arena.WarpFlag} ON");
                break;

            case Step.WaitWarp:
                // The warp event turns the flag OFF when it takes it.
                if (!EventFlagRepository.IsOn(exeBase, GameFlags.Arena.WarpFlag))
                {
                    step = Step.Warped;
                    Log.Info("[ARENA] event 99100900 took the warp flag: warping into the arena");
                }
                break;

            case Step.Warped:
                break;
        }
    }

    /// <summary>
    /// Forget this match. A warp flag nobody took is turned OFF, or it would warp the player at the next expedition's load.
    /// </summary>
    static void Reset(nint exeBase)
    {
        if (step == Step.WaitWarp)
            EventFlagRepository.Set(exeBase, GameFlags.Arena.WarpFlag, false);

        Log.Info($"[ARENA] back at the Roundtable (entry was {step}): ready for the next match");
        step = Step.WaitExpedition;
        inExpeditionSinceMs = 0;
    }
}
