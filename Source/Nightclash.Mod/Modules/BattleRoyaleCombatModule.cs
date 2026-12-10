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
/// - Downed (§3): a rival's hit never fills the revive bar (ReviveGuardService) and takes RivalHitSeconds off the bleed-out,
///   with the hit's pause cleared so the clock runs on.
/// - Kill runes stay with the killer (RuneShareService).
/// - No Site of Grace in a fight: the game's flag 7525 ("all graces disabled") is ON while the local player is
///   in a fight with a rival: a rival hit them, or a rival close by lost HP (probably the local player's hit), within the last
///   GraceCombatSeconds; it ends early when no living rival is within ReleaseRange for ReleaseHoldSeconds.
/// </summary>
public static class BattleRoyaleCombatModule
{
    const float RivalHitSeconds = 3f;
    const float ClockFloor = 0.05f;
    const uint GraceOffFlag = 7525;
    const double GraceCombatSeconds = 15;
    const float EngageRange = 30f, ReleaseRange = 100f;
    const double ReleaseHoldSeconds = 1.5;

    static bool active;
    static uint lastHp;
    static long? lastRivalHit;
    static int guardHitsSeen;
    static int clearPauseTicks;
    static float downBarHigh;
    static int barRestores;
    static readonly Dictionary<ulong, uint> rivalHp = [];
    static long? lastFightSign;
    static long? noRivalNearSince;
    static bool graceLocked;

    /// <summary>
    /// Seconds since a rival last hit the local player (null: none this match).
    /// </summary>
    public static double? SecondsSinceRivalHit => lastRivalHit is { } at ? Stopwatch.GetElapsedTime(at).TotalSeconds : null;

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
        UpdateGraceLock(exeBase, local, rivals);
    }

    static void TrackHits(Player local, List<ulong> rivalHandles)
    {
        if (local.HealthPoints < lastHp)
        {
            ulong attacker = GameMemory.Read<ulong>(local.Address + Offsets.Character.LastAttacker);
            if (rivalHandles.Contains(attacker))
                StampRivalHit();
        }
        lastHp = local.HealthPoints;
    }

    static void StampRivalHit()
    {
        lastRivalHit = Stopwatch.GetTimestamp();
        lastFightSign = lastRivalHit;
    }

    /// <summary>
    /// Each rival hit the guard cancelled while the local player is downed costs RivalHitSeconds of the bleed-out.
    /// </summary>
    static void UpdateDowned(Player local)
    {
        HoldReviveBar(local);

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

        StampRivalHit();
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
    /// Backup for ReviveGuardService, Solo only (nobody may revive the local player): while downed, the revive bar never stays
    /// below the highest value it had in this down (the game's own regrowth included). Memory write on the owner's game; a
    /// restored bar sticks (MEMORY_MAP §6). One line per down that needed it.
    /// </summary>
    static void HoldReviveBar(Player local)
    {
        if (local.CombatState != 1)
        {
            if (barRestores > 0)
                Log.Info($"[BR] downed: the revive bar was put back {barRestores} time(s) in this down");
            downBarHigh = 0;
            barRestores = 0;
            return;
        }

        float bar = GameMemory.Read<float>(local.Address + Offsets.Character.ReviveBar);
        if (!float.IsFinite(bar) || bar is < 0 or > 1000)
            return;
        if (bar > downBarHigh)
            downBarHigh = bar;
        else if (bar < downBarHigh - 0.5f)
        {
            GameMemory.Write(local.Address + Offsets.Character.ReviveBar, downBarHigh);
            barRestores++;
        }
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
        lastFightSign = null;
        noRivalNearSince = null;
        rivalHp.Clear();
        guardHitsSeen = ReviveGuardService.RivalHits;
    }

    /// <summary>
    /// Console `br`: the fight state.
    /// </summary>
    public static string Describe() =>
        $"grace {(graceLocked ? "locked" : "free")}, last rival hit {(SecondsSinceRivalHit is { } s ? $"{s:F0} s ago" : "none")}";
}
