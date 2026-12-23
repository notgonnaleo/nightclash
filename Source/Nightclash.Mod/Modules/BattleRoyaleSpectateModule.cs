using System.Diagnostics;
using Nightclash.Mod.Services;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// A defeated player watches the rest of the deathmatch (re/PROJECT_SCOPE.md §1, Rust build RW-1): their dead body, held by
/// RespawnRepository.KeepPlayerDead and hidden from the others once the comeback was stopped, is moved onto a living player every tick, so
/// the follow camera shows them. Left / right mouse click watch the next / previous player; F10 leaves at once (the failure
/// screen). While a teammate lives only teammates can be watched: a player who is out never tells their team where the rivals
/// are. Nothing moves before the body is hidden (the others would see it jump) unless the hold never comes in WaitSeconds.
/// Keys count only while this game's window has the focus.
/// </summary>
public static class BattleRoyaleSpectateModule
{
    const double WaitSeconds = 12;
    const int LeaveKey = KeyboardService.F10;

    static long? defeatedAt;
    static int holdsAtDefeat;
    static ulong? watched;
    static bool left;
    static bool leaveWasDown;
    static readonly SpectatorSwitch choice = new();

    /// <summary>
    /// The defeated player left the match with F10: the failure screen, then the Roundtable.
    /// </summary>
    public static bool HasLeft => left;

    public static void Update(GameSnapshot snapshot)
    {
        List<Player> players = snapshot.Players;
        Player? local = snapshot.Local;
        if (local is null || !BattleRoyaleEndModule.IsDefeated || BattleRoyaleEndModule.IsDecided)
        {
            if (defeatedAt is not null)
                Reset();
            return;
        }
        if (defeatedAt is null)
        {
            defeatedAt = Stopwatch.GetTimestamp();
            holdsAtDefeat = RespawnRepository.GetStoppedRespawnCount();
            Log.Info("[BR] spectator: watching the match once the body is hidden; left / right click switch, F10 leaves");
        }

        bool focused = KeyboardService.FocusedWindow() != 0;
        bool leave = SpectatorSwitch.Edge(focused && KeyboardService.IsPhysicallyDown(LeaveKey), ref leaveWasDown);
        if (leave && !left)
        {
            left = true;
            EventFlagRepository.UpdateFlag(GameFlags.Arena.LoseFlag, true);
            Log.Info("[BR] spectator: F10, the failure screen is asked for");
            return;
        }
        if (left || !local.IsDead || ReviveGuardService.IsPuttingPlayerDownAgain)
            return;

        bool hidden = RespawnRepository.GetStoppedRespawnCount() > holdsAtDefeat;
        if (!hidden && Stopwatch.GetElapsedTime(defeatedAt.Value).TotalSeconds < WaitSeconds)
            return;

        List<Player> watchable = GetWatchablePlayers(players, players.Where(MatchTeams.IsTeammate));
        if (choice.Choose(watchable, watched, local.Position) is not { } target)
        {
            if (watched is not null)
                Log.Info("[BR] spectator: nobody left to watch");
            watched = null;
            return;
        }

        if (watched != target.SessionId)
        {
            watched = target.SessionId;
            Log.Info($"[BR] spectator: watching player {target.SessionId:X}");
        }

        // False while the body is being rebuilt: next tick.
        PlayerRepository.UpdatePosition(local, target.Position);
    }

    /// <summary>
    /// Whom a defeated player can watch: their teammates while one lives (a downed one, HP 0, still fights on), then everyone
    /// still standing.
    /// </summary>
    internal static List<Player> GetWatchablePlayers(List<Player> players, IEnumerable<Player> teammates)
    {
        List<Player> watchable = teammates.Where(player => !player.IsDead).ToList();
        if (watchable.Count == 0)
        {
            watchable = players.Where(player => !player.IsLocalPlayer && player.HealthPoints > 0).ToList();
        }
        return watchable;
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
