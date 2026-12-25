namespace Nightclash.Mod.Services;

/// <summary>
/// Rivals never revive the local player (re/PROJECT_SCOPE.md §3); without a teammate nobody does. Teammates revive each other
/// as in the normal game. The Rust build's three layers (T-039, T-040, T-041):
/// 1. The game ignores the blocked players' hits on the revive bar and their revives (DownedRepository.BlockRevivesFrom); each
///    blocked hit takes RivalHitSeconds off the bleed-out instead.
/// 2. Every tick, a drop of the revive bar from a rival's hit is undone the same way (in case one ever gets past layer 1).
/// 3. A get-up after a rival's revive is put down again at once (HP 0 the moment they stand). Not in the Arena, where a player who
///    went down is out of the round however they get up.
/// Each game guards its own player only (the game's downed values only change for good on this game's own player).
/// </summary>
public static class ReviveGuardService
{
    // Shared by the layers that shorten the bleed-out.
    private const float RivalHitSeconds = 3f; // what one rival hit takes off the bleed-out
    private const float ClockFloor = 0.05f;   // the bleed-out never goes below this (0 might not count as running out)

    private static int blockedHitsSeen;
    private static int clearPauseTicks;
    private static float reviveBarBefore = float.NaN;
    private static byte lastCombatState;
    private static bool revivedByRival;
    private static long redownUntilMs;
    private static bool wasDowned;
    private static ReviveBlockCounts? countsAtDown;
    private static int hitsOnBlockedPlayersLogged;

    /// <summary>
    /// True while a re-down is under way: the local player's HP reads 0 for a moment before the game downs them again, which
    /// is not a death.
    /// </summary>
    public static bool IsPuttingPlayerDownAgain => redownUntilMs != 0;

    /// <summary>
    /// Every tick of a match with rivals. Returns the rival who hit the downed local player this tick (0 = a rival hit, the
    /// attacker unknown), or null when no rival hit them. `hitsFinish`: such a hit shortens the bleed-out (Battle Royale); in the
    /// Arena it does nothing to the downed player, and their HP is never taken.
    /// </summary>
    public static ulong? GuardDownedPlayer(Player local, List<ulong> rivalHandles, bool hasTeammate, bool hitsFinish)
    {
        DownedRepository.BlockRevivesFrom(local, rivalHandles, blockEveryone: !hasTeammate);
        LogWhatWasBlocked(local);

        ulong? blockedHit = ShortenBleedOutForBlockedHits(local, hitsFinish);
        ulong? missedHit = PutBackReviveBarAfterRivalHit(local, rivalHandles, hitsFinish);
        if (hitsFinish)
        {
            PutDownAgainAfterRivalRevive(local, rivalHandles, hasTeammate);
        }
        return blockedHit is > 0 ? blockedHit : missedHit ?? blockedHit;
    }

    /// <summary>
    /// The match is over: hits and revives work as in the normal game again, and every rule here starts over.
    /// </summary>
    public static void StopGuarding()
    {
        DownedRepository.AllowAllRevives();
        blockedHitsSeen = DownedRepository.GetReviveBlockCounts()?.HitsBlocked ?? 0;
        clearPauseTicks = 0;
        reviveBarBefore = float.NaN;
        lastCombatState = 0;
        revivedByRival = false;
        redownUntilMs = 0;
        wasDowned = false;
        countsAtDown = null;
    }

    /// <summary>
    /// Layer 1: each rival hit the game ignored while the local player is downed costs RivalHitSeconds of the bleed-out.
    /// Returns the attacker when there were such hits.
    /// </summary>
    private static ulong? ShortenBleedOutForBlockedHits(Player local, bool hitsFinish)
    {
        const int ClearPauseForTicks = 4;

        int hits = DownedRepository.GetReviveBlockCounts()?.HitsBlocked ?? 0;
        int newHits = hits - blockedHitsSeen;
        blockedHitsSeen = hits;
        if (newHits <= 0)
        {
            // The game can still write the hit's pause after the hit: clear it a few more ticks so the clock keeps running.
            if (clearPauseTicks > 0 && local.CombatState == 1)
            {
                clearPauseTicks--;
                DownedRepository.UpdateBleedOutPause(local, 0);
            }
            return null;
        }
        ulong attacker = GetAttacker(local);
        if (!hitsFinish)
        {
            return attacker;
        }
        clearPauseTicks = ClearPauseForTicks;

        if (local.CombatState != 1 || local.Downed is not { } downed)
            return attacker;

        float clock = downed.BleedOutClock;
        float? shorter = GetBleedOutAfterRivalHits(clock, newHits);
        if (shorter == null)
            return attacker;

        DownedRepository.UpdateBleedOutClock(local, shorter.Value);
        DownedRepository.UpdateBleedOutPause(local, 0);
        Log.Info($"[BR] downed: {newHits} rival hit(s), no revive progress, bleed-out {clock:F1} -> {shorter:F1} s");
        return attacker;
    }

    /// <summary>
    /// Layer 2 (the Rust build's T-039), every tick: while the local player is downed the revive bar is remembered; when it
    /// drops (a hit landed) and the attacker is a rival, the bar is put back, the bleed-out loses RivalHitSeconds and the
    /// hit's pause is cleared, so a rival's hits finish the player instead of reviving them. Hits by anyone else are left
    /// alone. Returns the attacker when it undid a hit.
    /// </summary>
    private static ulong? PutBackReviveBarAfterRivalHit(Player local, List<ulong> rivalHandles, bool hitsFinish)
    {
        const int ClearPauseForTicks = 4;

        if (local.CombatState != 1 || local.Downed is not { } downed)
        {
            reviveBarBefore = float.NaN;
            return null;
        }

        float bar = downed.ReviveBar;
        if (!float.IsFinite(bar))
            return null;
        ulong attacker = GetAttacker(local);
        if (!IsRivalHitOnReviveBar(reviveBarBefore, bar, attacker, rivalHandles))
        {
            reviveBarBefore = bar;
            return null;
        }

        float clock = downed.BleedOutClock;
        float? shorter = GetBleedOutAfterRivalHits(clock, hits: 1);
        if (reviveBarBefore is < 0 or > 1000 || shorter == null)
        {
            reviveBarBefore = bar;
            return null;
        }

        // Keep reviveBarBefore: several rival hits never add up on the bar.
        DownedRepository.UpdateReviveBar(local, reviveBarBefore);
        if (!hitsFinish)
        {
            Log.Info($"[ARENA] downed: a rival's hit got past the revive block: revive bar {bar:F0} -> {reviveBarBefore:F0} put back");
            return attacker;
        }
        DownedRepository.UpdateBleedOutClock(local, shorter.Value);
        DownedRepository.UpdateBleedOutPause(local, 0);
        clearPauseTicks = ClearPauseForTicks;
        Log.Info($"[BR] downed: a rival's hit got past the revive block: revive bar {bar:F0} -> {reviveBarBefore:F0} put back, bleed-out {clock:F1} -> {shorter:F1} s");
        return attacker;
    }

    /// <summary>
    /// Layer 3 (the Rust build's re-down, T-035/T-040): if the local player still gets up after a rival's revive (one hit
    /// emptied the bar between two ticks), HP is written to 0 the moment they stand: downed again at once. Without a teammate
    /// nobody may revive, so every get-up counts; with teammates the reviver (else the attacker) decides. The write is retried
    /// for a few seconds; IsPuttingPlayerDownAgain keeps the death watchers off meanwhile.
    /// </summary>
    private static void PutDownAgainAfterRivalRevive(Player local, List<ulong> rivalHandles, bool hasTeammate)
    {
        const long RetryForMs = 3000;

        byte state = local.CombatState;
        long now = Environment.TickCount64;
        if (state is 1 or 2)
        {
            if (lastCombatState == 0)
                revivedByRival = false;
            if (IsRevivedByRival(local, rivalHandles, hasTeammate))
                revivedByRival = true;
        }
        else if (lastCombatState is 1 or 2 && revivedByRival && local.HealthPoints > 0)
        {
            redownUntilMs = now + RetryForMs;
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
            PlayerRepository.UpdateCurrentHealthPoints(local, -(int)local.HealthPoints);
            Log.Info("[BR] downed: HP set to 0 after the rival's revive");
        }
    }

    /// <summary>
    /// One line when this player's hits on a downed rival were kept off that rival's revive bar, and one line at the end of
    /// each down of the local player saying what was blocked during it.
    /// </summary>
    private static void LogWhatWasBlocked(Player local)
    {
        if (DownedRepository.GetReviveBlockCounts() is not { } counts)
            return;

        if (counts.HitsOnBlockedPlayers != hitsOnBlockedPlayersLogged)
        {
            Log.Info($"[REVIVE-GUARD] a downed blocked player's gauge left alone on this screen: {counts.HitsOnBlockedPlayers - hitsOnBlockedPlayersLogged} hit(s) by this player");
            hitsOnBlockedPlayersLogged = counts.HitsOnBlockedPlayers;
        }

        bool downed = local.CombatState == 1;
        if (downed == wasDowned)
            return;
        wasDowned = downed;
        if (downed)
        {
            countsAtDown = counts;
            return;
        }
        if (countsAtDown is { } start)
            Log.Info($"[REVIVE-GUARD] down over: {counts.HitsSeen - start.HitsSeen} hit(s) on the revive bar seen, " +
                     $"{counts.HitsBlocked - start.HitsBlocked} cancelled, {counts.RevivesBlocked - start.RevivesBlocked} revive frame(s) stopped, " +
                     $"revive check ran in {counts.DownedFramesChecked - start.DownedFramesChecked} downed frame(s)");
    }

    /// <summary>
    /// Who hit the local player: the last attacker, else the one whose hit took the HP to 0; 0 = nobody known.
    /// </summary>
    internal static ulong GetAttacker(Player local) => local.LastAttacker ?? local.DowningAttacker ?? 0;

    /// <summary>
    /// The seconds left of the bleed-out after these rival hits; null when `clock` does not read as a bleed-out clock.
    /// </summary>
    internal static float? GetBleedOutAfterRivalHits(float clock, int hits)
    {
        if (!float.IsFinite(clock) || clock < 0 || clock > 60)
        {
            return null;
        }
        return Math.Max(ClockFloor, clock - RivalHitSeconds * hits);
    }

    /// <summary>
    /// The revive bar dropped and a rival hit the player last. `barBefore` is NaN when the player was not downed yet.
    /// </summary>
    internal static bool IsRivalHitOnReviveBar(float barBefore, float bar, ulong attacker, List<ulong> rivalHandles)
    {
        const float BarHitEpsilon = 0.01f; // a smaller drop is not a hit

        return !float.IsNaN(barBefore) && barBefore - bar > BarHitEpsilon && rivalHandles.Contains(attacker);
    }

    /// <summary>
    /// Whether a downed player who gets up now was revived by a rival: always without a teammate, otherwise who revived them
    /// (else who hit them) decides.
    /// </summary>
    internal static bool IsRevivedByRival(Player local, List<ulong> rivalHandles, bool hasTeammate)
    {
        ulong who = local.Downed?.RevivedBy ?? GetAttacker(local);
        return !hasTeammate || rivalHandles.Contains(who);
    }
}
