using System.Diagnostics;
using Nightclash.Mod.Models;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Battle Royale fights between players. Each game acts on
/// its own player. Who is a rival and who a teammate: MatchTeams. Teammates revive each other as in the normal game.
/// - Who hit me: the local player's last attacker (a handle, only valid on the victim's own game, MEMORY_MAP §7) is checked
///   whenever the HP falls; a rival's handle stamps a rival hit (the loot rule asks when the player dies). The game never clears
///   that field, so it is cleared here once read: the tide, a fall or poison later is not the rival's hit.
/// - Downed (§3), the Rust build's three layers: a rival's hit never fills the revive bar (ReviveGuardService, breakpoint) and
///   takes RivalHitSeconds off the bleed-out with the hit's pause cleared; a hit the breakpoint missed is undone the same way
///   from the next tick (PollDowned); a get-up after a rival's revive is put down again at once (RedownAfterRivalRevive).
/// - Kill runes stay with the killer, or with the killer's team (RuneShareService).
/// - No Site of Grace in a fight: the game's flag 7525 ("all graces disabled") is ON while the local player is
///   in a fight with a rival: a rival hit them, or a rival close by lost HP (probably the local player's hit), within the last
///   GraceCombatSeconds; it ends early when no living rival is within ReleaseRange for ReleaseHoldSeconds.
/// </summary>
public static class BattleRoyaleCombatModule
{
    const float RivalHitSeconds = 3f;
    const float ClockFloor = 0.05f;
    const float BarHitEpsilon = 0.01f;
    const long RedownRetryMs = 3000;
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
    static int guardHitsSeen;
    static int clearPauseTicks;
    static float downBarBefore = float.NaN;
    static byte lastCombatState;
    static bool revivedByRival;
    static long redownUntilMs;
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

    public static void Update(Session session)
    {
        List<Player> players = session.Players;
        LocalPlayer? local = session.Local;
        bool inMatch = MatchModeModule.Current == MatchMode.BattleRoyale && local is { IsPlayerAtRoundtable: false };
        if (!inMatch)
        {
            if (active)
                Reset();
            RuneShareService.Update(false, 0, [], false);
            return;
        }
        if (!active)
        {
            active = true;
            lastHp = local!.HealthPoints;
        }

        List<Player> rivals = players.Where(MatchTeams.IsRival).ToList();
        bool hasTeammate = players.Any(MatchTeams.IsTeammate);
        List<ulong> rivalHandles = [.. rivals.Select(p => p.Handle), .. BotModule.Rivals.Select(b => b.Handle)];
        RuneShareService.Update(true, local!.Handle, rivalHandles, hasTeammate);
        ReviveGuardService.Update(local, rivalHandles, hasTeammate, downed: local.CombatState == 1);

        TrackHits(local, rivalHandles);
        UpdateDowned(local);
        PollDowned(local, rivalHandles);
        RedownAfterRivalRevive(local, rivalHandles, hasTeammate);
        UpdateGraceLock(local, rivals);
    }

    static void TrackHits(LocalPlayer local, List<ulong> rivalHandles)
    {
        // While downed the HP stays at 0 and the downed rules below still need the attacker.
        bool lostHp = local.HealthPoints < lastHp;
        ulong attacker = local.LastAttacker;
        if ((lostHp || local.CombatState != 1) && rivalHandles.Contains(attacker))
        {
            pendingAttacker = attacker;
            pendingSince = Stopwatch.GetTimestamp();
            local.ForgetLastAttacker();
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

    /// <summary>
    /// Each rival hit the guard cancelled while the local player is downed costs RivalHitSeconds of the bleed-out.
    /// </summary>
    static void UpdateDowned(LocalPlayer local)
    {
        int hits = ReviveGuardService.RivalHits;
        int newHits = hits - guardHitsSeen;
        guardHitsSeen = hits;
        if (newHits <= 0)
        {
            // The game writes the hit's pause after our breakpoint: clear it a few more ticks so the clock keeps running.
            if (clearPauseTicks > 0 && local.CombatState == 1)
            {
                clearPauseTicks--;
                local.Downed.BleedOutPause = 0;
            }
            return;
        }
        clearPauseTicks = 4;

        StampRivalHit(AttackerOf(local));
        if (local.CombatState != 1)
            return;

        DownedState downed = local.Downed;
        float clock = downed.BleedOutClock;
        if (!float.IsFinite(clock) || clock is < 0 or > 60)
            return;

        float shorter = Math.Max(ClockFloor, clock - RivalHitSeconds * newHits);
        downed.BleedOutClock = shorter;
        downed.BleedOutPause = 0;
        Log.Info($"[BR] downed: {newHits} rival hit(s), no revive progress, bleed-out {clock:F1} -> {shorter:F1} s");
    }

    /// <summary>
    /// The Rust build's downed rule (T-039), every tick, the layer that catches what the breakpoint misses: while the local
    /// player is downed the revive bar is remembered; when it drops (a hit landed) and the attacker is a rival, the bar is put
    /// back, the bleed-out loses RivalHitSeconds and the hit's pause is cleared, so a rival's hits finish the player instead of
    /// reviving them (and never freeze the bleed-out). Hits by anyone else are left alone. One line per hit.
    /// </summary>
    static void PollDowned(LocalPlayer local, List<ulong> rivalHandles)
    {
        if (local.CombatState != 1)
        {
            downBarBefore = float.NaN;
            return;
        }

        DownedState downed = local.Downed;
        float bar = downed.ReviveBar;
        if (!float.IsFinite(bar))
            return;
        if (float.IsNaN(downBarBefore) || downBarBefore - bar <= BarHitEpsilon || !rivalHandles.Contains(AttackerOf(local)))
        {
            downBarBefore = bar;
            return;
        }

        float clock = downed.BleedOutClock;
        if (downBarBefore is < 0 or > 1000 || !float.IsFinite(clock) || clock is < 0 or > 60)
        {
            downBarBefore = bar;
            return;
        }

        // Keep downBarBefore: several rival hits never add up on the bar.
        float shorter = Math.Max(ClockFloor, clock - RivalHitSeconds);
        downed.ReviveBar = downBarBefore;
        downed.BleedOutClock = shorter;
        downed.BleedOutPause = 0;
        clearPauseTicks = 4;
        StampRivalHit(AttackerOf(local));
        Log.Info($"[BR] downed: a rival's hit got past the breakpoint: revive bar {bar:F0} -> {downBarBefore:F0} put back, bleed-out {clock:F1} -> {shorter:F1} s");
    }

    /// <summary>
    /// The Rust build's re-down (rule v1, T-035/T-040): if the local player still gets up after a rival's revive (one hit emptied
    /// the bar between two ticks), HP is written to 0 the moment they stand: downed again at once, never revived by a rival.
    /// Without a teammate nobody may revive, so every get-up counts; with teammates the reviver (else the attacker)
    /// decides. The write is retried for RedownRetryMs; RedowningLocal keeps the death watchers off meanwhile.
    /// </summary>
    static void RedownAfterRivalRevive(LocalPlayer local, List<ulong> rivalHandles, bool localHasTeammate)
    {
        byte state = local.CombatState;
        long now = Environment.TickCount64;
        if (state is 1 or 2)
        {
            if (lastCombatState == 0)
                revivedByRival = false;
            ulong reviver = local.Downed.Reviver;
            ulong who = reviver is not (0 or ulong.MaxValue) ? reviver : AttackerOf(local);
            if (!localHasTeammate || rivalHandles.Contains(who))
                revivedByRival = true;
        }
        else if (lastCombatState is 1 or 2 && revivedByRival && local.HealthPoints > 0)
        {
            redownUntilMs = now + RedownRetryMs;
            Log.Info($"[BR] downed: the local player got up after a rival's revive (HP {local.HealthPoints}): putting them down again");
        }
        lastCombatState = state;

        if (redownUntilMs == 0)
            return;
        if (state != 0 || now > redownUntilMs)
        {
            if (state == 0 && local.HealthPoints > 0)
                Log.Error("[BR] downed: the re-down never went through: the player stays up");
            redownUntilMs = 0;
            return;
        }
        if (local.HealthPoints > 0 && local.HealthPoints <= local.MaxHealthPoints)
        {
            local.SetHealthPoints(0);
            Log.Info("[BR] downed: HP set to 0 after the rival's revive");
        }
    }

    /// <summary>
    /// True while a re-down is under way: the local player's HP reads 0 for a moment before the game downs them again, which
    /// is not a death.
    /// </summary>
    public static bool RedowningLocal => redownUntilMs != 0;

    /// <summary>
    /// The local player's attacker: the last one, else the one whose hit took the HP to 0.
    /// </summary>
    static ulong AttackerOf(LocalPlayer local)
    {
        ulong last = local.LastAttacker;
        return last is not (0 or ulong.MaxValue) ? last : local.DowningAttacker;
    }
    static void UpdateGraceLock(LocalPlayer local, List<Player> rivals)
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

        foreach (Invader rival in BotModule.Rivals)
        {
            if (rivalHp.TryGetValue(rival.Handle, out uint before) && rival.Hp < before &&
                System.Numerics.Vector3.Distance(rival.Position, local.Position) <= EngageRange)
                lastFightSign = now;
            rivalHp[rival.Handle] = (uint)Math.Max(0, rival.Hp);
        }
        bool rivalNear = BotModule.Rivals.Any(b => System.Numerics.Vector3.Distance(b.Position, local.Position) <= ReleaseRange) ||
            rivals.Any(r => r.HealthPoints > 0 && System.Numerics.Vector3.Distance(r.Position, local.Position) <= ReleaseRange);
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
            EventFlagRepository.Set(GraceOffFlag, locked);
            Log.Info($"[BR] Sites of Grace {(locked ? "locked: in a fight with a rival" : "free again")}");
        }
    }

    static void Reset()
    {
        if (graceLocked)
            EventFlagRepository.Set(GraceOffFlag, false);
        ReviveGuardService.Clear();
        active = false;
        graceLocked = false;
        lastRivalHit = null;
        LastRivalAttacker = 0;
        pendingAttacker = 0;
        lastFightSign = null;
        noRivalNearSince = null;
        rivalHp.Clear();
        guardHitsSeen = ReviveGuardService.RivalHits;
        downBarBefore = float.NaN;
        lastCombatState = 0;
        revivedByRival = false;
        redownUntilMs = 0;
    }

    /// <summary>
    /// Console `br`: the fight state.
    /// </summary>
    public static string Describe() =>
        $"grace {(graceLocked ? "locked" : "free")}, last rival hit {(SecondsSinceRivalHit is { } s ? $"{s:F0} s ago" : "none")}";
}
