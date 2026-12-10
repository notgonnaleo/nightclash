using System.Diagnostics;
using System.Numerics;
using Nightclash.Mod.Game;
using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;
using Nightclash.Mod.Services;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// A defeated player watches the rest of the deathmatch (re/PROJECT_SCOPE.md §1, Rust build RW-1): their dead body, held by
/// DeathHoldService and hidden from the others once the comeback was stopped, is moved onto a living player every tick, so
/// the follow camera shows them. Left / right mouse click watch the next / previous player; F10 leaves at once (the failure
/// screen). Nothing moves before the body is hidden (the others would see it jump) unless the hold never comes in WaitSeconds.
/// Keys count only while this game's window has the focus.
/// </summary>
public static class BattleRoyaleSpectateModule
{
    const double WaitSeconds = 12;
    const int LeaveKey = KeyboardService.F10;
    const int NextKey = KeyboardService.MouseLeft, PreviousKey = KeyboardService.MouseRight;

    static long? defeatedAt;
    static int holdsAtDefeat;
    static ulong? watched;
    static bool left;
    static bool leaveWasDown, nextWasDown, previousWasDown;

    public static void Update(nint exeBase, List<Player> players)
    {
        Player? local = players.Find(p => p.IsLocalPlayer);
        if (local is null || !BattleRoyaleEndModule.IsDefeated || BattleRoyaleEndModule.IsDecided)
        {
            if (defeatedAt is not null)
                Reset();
            return;
        }
        if (defeatedAt is null)
        {
            defeatedAt = Stopwatch.GetTimestamp();
            holdsAtDefeat = DeathHoldService.Holds;
            Log.Info("[BR] spectator: watching the match once the body is hidden; left / right click switch, F10 leaves");
        }

        bool focused = KeyboardService.FocusedWindow() != 0;
        bool leave = Edge(focused && KeyboardService.IsPhysicallyDown(LeaveKey), ref leaveWasDown);
        bool next = Edge(focused && KeyboardService.IsPhysicallyDown(NextKey), ref nextWasDown);
        bool previous = Edge(focused && KeyboardService.IsPhysicallyDown(PreviousKey), ref previousWasDown);

        if (leave && !left)
        {
            left = true;
            EventFlagRepository.Set(exeBase, GameFlags.Arena.LoseFlag, true);
            Log.Info("[BR] spectator: F10, the failure screen is asked for");
            return;
        }
        if (left || !local.IsDead || BattleRoyaleCombatModule.RedowningLocal)
            return;

        bool hidden = DeathHoldService.Holds > holdsAtDefeat;
        if (!hidden && Stopwatch.GetElapsedTime(defeatedAt.Value).TotalSeconds < WaitSeconds)
            return;

        List<Player> watchable = players.Where(p => !p.IsLocalPlayer && p.HealthPoints > 0)
            .OrderBy(p => p.SessionId).ToList();
        if (watchable.Count == 0)
        {
            if (watched is not null)
                Log.Info("[BR] spectator: nobody left to watch");
            watched = null;
            return;
        }

        int at = watchable.FindIndex(p => p.SessionId == watched);
        Player target;
        if (next || previous)
        {
            int count = watchable.Count;
            int to = at < 0 ? 0 : next ? (at + 1) % count : (at + count - 1) % count;
            target = watchable[to];
        }
        else
            target = at >= 0 ? watchable[at] : watchable.MinBy(p => Vector3.Distance(p.Position, local.Position))!;

        if (watched != target.SessionId)
        {
            watched = target.SessionId;
            Log.Info($"[BR] spectator: watching player {target.SessionId:X}");
        }

        try
        {
            PlayerRepository.SetLocalPosition(exeBase, local, target.Position, null);
        }
        catch (InvalidOperationException)
        {
            // the body is being rebuilt: next tick
        }
    }

    static bool Edge(bool down, ref bool wasDown)
    {
        bool pressed = down && !wasDown;
        wasDown = down;
        return pressed;
    }

    static void Reset()
    {
        defeatedAt = null;
        watched = null;
        left = false;
    }

    /// <summary>
    /// Console `br`: who is watched.
    /// </summary>
    public static string Describe() =>
        defeatedAt is null ? "not spectating" : watched is { } id ? $"watching {id:X}" : "spectator waiting";
}
