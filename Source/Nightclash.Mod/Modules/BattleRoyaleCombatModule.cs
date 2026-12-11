using System.Diagnostics;
using Nightclash.Mod.Game;
using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Battle Royale fights between players. Each game acts on
/// its own player. Solo free-for-all for now: every other player is a rival (Duo / Trio teams come with the Battle Royale queue).
/// - Who hit me: the local player's last attacker (a handle, only valid on the victim's own game, MEMORY_MAP §7) is checked
///   whenever the HP falls; a rival's handle stamps a rival hit (the loot rule asks when the player dies).
/// - Downed (§3), the Rust build's three layers: a rival's hit never fills the revive bar (ReviveGuardService, breakpoint) and
///   takes RivalHitSeconds off the bleed-out with the hit's pause cleared; a hit the breakpoint missed is undone the same way
///   from the next tick (PollDowned); a get-up after a rival's revive is put down again at once (RedownAfterRivalRevive).
/// - Kill runes stay with the killer (RuneShareService).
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

    static bool active;
    static uint lastHp;
    static long? lastRivalHit;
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

    public static void Update(nint exeBase, List<Player> players)
    {
        Player? local = players.Find(p => p.IsLocalPlayer);
        bool inMatch = MatchModeModule.Current == MatchMode.BattleRoyale && local is { IsPlayerAtRoundtable: false };
        if (!inMatch)
        {
            if (active)
                Reset(exeBase);
            RuneShareService.Update(exeBase, false, 0, [], false);
            return;
        }
        if (!active)
        {
            active = true;
            lastHp = local!.HealthPoints;
        }

        List<Player> rivals = players.Where(p => !p.IsLocalPlayer).ToList();
        List<ulong> rivalHandles = rivals.Select(p => p.Handle).ToList();
        RuneShareService.Update(exeBase, true, local!.Handle, rivalHandles, localHasTeammate: false);
        ReviveGuardService.Update(exeBase, local.Address, rivalHandles, localHasTeammate: false, downed: local.CombatState == 1);

        TrackHits(local, rivalHandles);
        UpdateDowned(local);
        PollDowned(local, rivalHandles);
        RedownAfterRivalRevive(local, rivalHandles, localHasTeammate: false);
        UpdateGraceLock(exeBase, local, rivals);
    }

    static void TrackHits(Player local, List<ulong> rivalHandles)
    {
        if (local.HealthPoints < lastHp)
        {
            ulong attacker = GameMemory.Read<ulong>(local.Address + Offsets.Character.LastAttacker);
            if (rivalHandles.Contains(attacker))
                StampRivalHit(attacker);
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
    static void UpdateDowned(Player local)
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
                GameMemory.Write(local.Address + Offsets.Character.BleedOutPause, 0f);
            }
            return;
        }
        clearPauseTicks = 4;

        StampRivalHit(AttackerOf(local));
        if (local.CombatState != 1)
            return;

        float clock = GameMemory.Read<float>(local.Address + Offsets.Character.BleedOutClock);
        if (!float.IsFinite(clock) || clock is < 0 or > 60)
            return;

        float shorter = Math.Max(ClockFloor, clock - RivalHitSeconds * newHits);
        GameMemory.Write(local.Address + Offsets.Character.BleedOutClock, shorter);
        GameMemory.Write(local.Address + Offsets.Character.BleedOutPause, 0f);
        Log.Info($"[BR] downed: {newHits} rival hit(s), no revive progress, bleed-out {clock:F1} -> {shorter:F1} s");
    }

    /// <summary>
    /// The Rust build's downed rule (T-039), every tick, the layer that catches what the breakpoint misses: while the local
    /// player is downed the revive bar is remembered; when it drops (a hit landed) and the attacker is a rival, the bar is put
    /// back, the bleed-out loses RivalHitSeconds and the hit's pause is cleared, so a rival's hits finish the player instead of
    /// reviving them (and never freeze the bleed-out). Hits by anyone else are left alone. One line per hit.
    /// </summary>
    static void PollDowned(Player local, List<ulong> rivalHandles)
    {
        if (local.CombatState != 1)
        {
            downBarBefore = float.NaN;
            return;
        }

        float bar = GameMemory.Read<float>(local.Address + Offsets.Character.ReviveBar);
        if (!float.IsFinite(bar))
            return;
        if (float.IsNaN(downBarBefore) || downBarBefore - bar <= BarHitEpsilon || !rivalHandles.Contains(AttackerOf(local)))
        {
            downBarBefore = bar;
            return;
        }

        float clock = GameMemory.Read<float>(local.Address + Offsets.Character.BleedOutClock);
        if (downBarBefore is < 0 or > 1000 || !float.IsFinite(clock) || clock is < 0 or > 60)
        {
            downBarBefore = bar;
            return;
        }

        // Keep downBarBefore: several rival hits never add up on the bar.
        float shorter = Math.Max(ClockFloor, clock - RivalHitSeconds);
        GameMemory.Write(local.Address + Offsets.Character.ReviveBar, downBarBefore);
        GameMemory.Write(local.Address + Offsets.Character.BleedOutClock, shorter);
        GameMemory.Write(local.Address + Offsets.Character.BleedOutPause, 0f);
        clearPauseTicks = 4;
        StampRivalHit(AttackerOf(local));
        Log.Info($"[BR] downed: a rival's hit got past the breakpoint: revive bar {bar:F0} -> {downBarBefore:F0} put back, bleed-out {clock:F1} -> {shorter:F1} s");
    }

    /// <summary>
    /// The Rust build's re-down (rule v1, T-035/T-040): if the local player still gets up after a rival's revive (one hit emptied
    /// the bar between two ticks), HP is written to 0 the moment they stand: downed again at once, never revived by a rival.
    /// Without a teammate nobody may revive, so every get-up counts; with teammates the reviver (+0x728, else the attacker)
    /// decides. The write is retried for RedownRetryMs; RedowningLocal keeps the death watchers off meanwhile.
    /// </summary>
    static void RedownAfterRivalRevive(Player local, List<ulong> rivalHandles, bool localHasTeammate)
    {
        byte state = local.CombatState;
        long now = Environment.TickCount64;
        if (state is 1 or 2)
        {
            if (lastCombatState == 0)
                revivedByRival = false;
            ulong reviver = GameMemory.Read<ulong>(local.Address + Offsets.Character.Reviver);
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
            PlayerRepository.SetLocalHp(local, 0);
            Log.Info("[BR] downed: HP set to 0 after the rival's revive");
        }
    }

    /// <summary>
    /// True while a re-down is under way: the local player's HP reads 0 for a moment before the game downs them again, which
    /// is not a death.
    /// </summary>
    public static bool RedowningLocal => redownUntilMs != 0;

    /// <summary>
    /// The local player's attacker: the last one (+0x1A0), else the one whose hit took the HP to 0 (+0x198).
    /// </summary>
    static ulong AttackerOf(Player local)
    {
        ulong last = GameMemory.Read<ulong>(local.Address + Offsets.Character.LastAttacker);
        return last is not (0 or ulong.MaxValue) ? last : GameMemory.Read<ulong>(local.Address + Offsets.Character.DowningAttacker);
    }
    static void UpdateGraceLock(nint exeBase, Player local, List<Player> rivals)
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
            EventFlagRepository.Set(exeBase, GraceOffFlag, locked);
            Log.Info($"[BR] Sites of Grace {(locked ? "locked: in a fight with a rival" : "free again")}");
        }
    }

    static void Reset(nint exeBase)
    {
        if (graceLocked)
            EventFlagRepository.Set(exeBase, GraceOffFlag, false);
        ReviveGuardService.Clear();
        active = false;
        graceLocked = false;
        lastRivalHit = null;
        LastRivalAttacker = 0;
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
