using System.Diagnostics;
using Nightclash.Mod.Models;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Battle Royale fights between players. Each game acts on
/// its own player. Who is a rival and who a teammate: MatchTeams. Teammates revive each other as in the normal game.
/// - Who hit me: the local player's last attacker (a handle, only valid on the victim's own game, MEMORY_MAP §7) is checked
///   whenever the HP falls; a rival's handle stamps a rival hit (the loot rule asks when the player dies). The game never clears
///   that field, so it is cleared here once read: the tide, a fall or poison later is not the rival's hit.
/// - Downed (§3): rivals never revive the local player, without a teammate nobody does (ReviveGuardService).
/// - Kill runes stay with the killer, or with the killer's team (RuneShareService).
/// - No Site of Grace in a fight: the game's flag 7525 ("all graces disabled") is ON while the local player is
///   in a fight with a rival: a rival hit them, or a rival close by lost HP (probably the local player's hit), within the last
///   GraceCombatSeconds; it ends early when no living rival is within ReleaseRange for ReleaseHoldSeconds.
/// </summary>
public static class BattleRoyaleCombatModule
{
    const uint GraceOffFlag = 7525;
    const double GraceCombatSeconds = 15;
    const float EngageRange = 30f, ReleaseRange = 100f;
    const double ReleaseHoldSeconds = 1.5;

    /// <summary>
    /// The HP of a hit can reach us a tick after its attacker. A blocked hit never takes HP: its attacker is dropped after this.
    /// </summary>
    const double HitSettleSeconds = 0.2;

    static bool active;
    static uint lastHp;
    static long? lastRivalHit;
    static ulong pendingAttacker; // the rival whose hit was just read, until its HP loss shows
    static long pendingSince;
    static readonly Dictionary<ulong, uint> rivalHp = [];
    static long? lastFightSign;
    static long? noRivalNearSince;
    static bool graceLocked;

    /// <summary>
    /// Seconds since a rival last hit the local player (null: none this match).
    /// </summary>
    public static double? SecondsSinceRivalHit => lastRivalHit is { } at ? Stopwatch.GetElapsedTime(at).TotalSeconds : null;

    /// <summary>
    /// The handle of the rival who hit the local player last (0: none this match). The killfeed names them as the killer.
    /// </summary>
    public static ulong LastRivalAttacker { get; private set; }

    public static void Update(GameSnapshot snapshot)
    {
        List<Player> players = snapshot.Players;
        Player? local = snapshot.Local;
        bool inMatch = MatchModeModule.Current == MatchMode.BattleRoyale && local is { IsPlayerAtRoundtable: false };
        if (!inMatch)
        {
            if (active)
                Reset();
            RuneShareService.UpdateKillRuneFilter(false, 0, [], false);
            return;
        }
        if (!active)
        {
            active = true;
            lastHp = local!.HealthPoints;
        }

        List<Player> rivals = players.Where(MatchTeams.IsRival).ToList();
        bool hasTeammate = players.Any(MatchTeams.IsTeammate);
        List<ulong> rivalHandles = rivals.Select(p => p.Handle).ToList();
        RuneShareService.UpdateKillRuneFilter(true, local!.Handle, rivalHandles, hasTeammate);

        TrackHits(local, rivalHandles);
        if (ReviveGuardService.GuardDownedPlayer(local, rivalHandles, hasTeammate) is { } downedHitBy)
            StampRivalHit(downedHitBy);
        UpdateGraceLock(local, rivals);
    }

    private static void TrackHits(Player local, List<ulong> rivalHandles)
    {
        // While downed the HP stays at 0 and the downed rules below still need the attacker.
        bool lostHp = local.HealthPoints < lastHp;
        if ((lostHp || local.CombatState != 1) && local.LastAttacker is { } attacker && rivalHandles.Contains(attacker))
        {
            pendingAttacker = attacker;
            pendingSince = Stopwatch.GetTimestamp();
            PlayerRepository.ClearLastAttacker(local);
        }

        if (lostHp && pendingAttacker != 0 && Stopwatch.GetElapsedTime(pendingSince).TotalSeconds <= HitSettleSeconds)
        {
            StampRivalHit(pendingAttacker);
            pendingAttacker = 0;
        }
        lastHp = local.HealthPoints;
    }

    /// <param name="attacker">The rival's handle; 0 when this hit's rival is not known (the last known one stays).</param>
    static void StampRivalHit(ulong attacker)
    {
        if (attacker is not (0 or ulong.MaxValue))
            LastRivalAttacker = attacker;
        lastRivalHit = Stopwatch.GetTimestamp();
        lastFightSign = lastRivalHit;
    }

    private static void UpdateGraceLock(Player local, List<Player> rivals)
    {
        long now = Stopwatch.GetTimestamp();

        // A rival close by lost HP: probably the local player's hit.
        foreach (Player rival in rivals)
        {
            if (rivalHp.TryGetValue(rival.SessionId, out uint before) && rival.HealthPoints < before &&
                System.Numerics.Vector3.Distance(rival.Position, local.Position) <= EngageRange)
                lastFightSign = now;
            rivalHp[rival.SessionId] = rival.HealthPoints;
        }

        bool rivalNear = rivals.Any(r => r.HealthPoints > 0 && System.Numerics.Vector3.Distance(r.Position, local.Position) <= ReleaseRange);
        if (rivalNear)
            noRivalNearSince = null;
        else
            noRivalNearSince ??= now;

        bool fightOver = noRivalNearSince is { } since && Stopwatch.GetElapsedTime(since).TotalSeconds >= ReleaseHoldSeconds;
        if (fightOver)
            lastFightSign = null;

        bool locked = !BattleRoyaleEndModule.IsDefeated && lastFightSign is { } sign &&
                      Stopwatch.GetElapsedTime(sign).TotalSeconds < GraceCombatSeconds;
        if (locked != graceLocked)
        {
            graceLocked = locked;
            EventFlagRepository.UpdateFlag(GraceOffFlag, locked);
            Log.Info($"[BR] Sites of Grace {(locked ? "locked: in a fight with a rival" : "free again")}");
        }
    }

    static void Reset()
    {
        if (graceLocked)
            EventFlagRepository.UpdateFlag(GraceOffFlag, false);
        ReviveGuardService.StopGuarding();
        active = false;
        graceLocked = false;
        lastRivalHit = null;
        LastRivalAttacker = 0;
        pendingAttacker = 0;
        lastFightSign = null;
        noRivalNearSince = null;
        rivalHp.Clear();
    }

    /// <summary>
    /// Console `br`: the fight state.
    /// </summary>
    public static string Describe() =>
        $"grace {(graceLocked ? "locked" : "free")}, last rival hit {(SecondsSinceRivalHit is { } s ? $"{s:F0} s ago" : "none")}";
}
