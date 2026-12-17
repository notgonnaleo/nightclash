using System.Diagnostics;
using Nightclash.Mod.Models;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Battle Royale defeat and victory (re/PROJECT_SCOPE.md §1). During the deathmatch any death of the local player is a
/// defeat (a rival, the tide, a mob or a fall: Leonardo 2026-12-10): the game's comeback is held (DeathHoldService), so the
/// player stays dead. Every game counts who is still standing; when the players left are all of one team (MatchTeams; a player
/// alone is a team of one), or nobody is, the match is decided: the games of that team set the win flag, also the ones whose
/// player fell before (victory banner, then the expedition's win), every other game the lose flag (failure banner, then the
/// expedition's failure).
/// </summary>
public static class BattleRoyaleEndModule
{
    /// <summary>
    /// HP 0 outside the downed state this long = the local player's death (Rust build: 800 ms).
    /// </summary>
    const double DeathSettleSeconds = 0.8;

    /// <summary>
    /// Another player dead this long is out (their own game holds them dead), or missing from the player list this long.
    /// </summary>
    const double OutDeadSeconds = 3;
    const double GoneSeconds = 10;

    /// <summary>
    /// One team (or none) must be left this long before the match is decided: one stray reading never ends it.
    /// </summary>
    const double DecideSeconds = 2;

    sealed class Seen
    {
        public long LastSeen;
        public long? DeadSince;
        public ulong Side;
    }

    static bool active;
    static readonly Dictionary<ulong, Seen> seen = [];
    static long? localDeadSince;
    static bool defeated;
    static long? decideSince;
    static string? result;

    public static bool IsDefeated => defeated;

    /// <summary>
    /// The match has a result (the win or lose flag is set).
    /// </summary>
    public static bool IsDecided => result is not null;

    public static void Update(Session session)
    {
        List<Player> players = session.Players;
        DeathHoldService.Update();

        LocalPlayer? local = session.Local;
        bool inMatch = MatchModeModule.Current == MatchMode.BattleRoyale && local is { IsPlayerAtRoundtable: false };
        if (!inMatch || !BattleRoyaleModule.IsDeathmatch)
        {
            if (active)
                Reset();
            return;
        }
        var sync = MatchmakingModule.BotMatch;
        if (sync is { Ready: false })
            return;
        if (!active)
        {
            active = true;
            Log.Info($"[BR] deathmatch: {players.Count} player(s) in the match, a death is a defeat now");
        }

        long now = Stopwatch.GetTimestamp();
        foreach (Player player in players.Where(p => !p.IsLocalPlayer))
        {
            ulong identity = sync == null ? player.SessionId : MatchTeams.Participant(player);
            if (sync != null && MatchmakingModule.Teams?.Has(identity) != true)
                continue;
            if (!seen.TryGetValue(identity, out Seen? entry))
                seen[identity] = entry = new Seen();
            entry.Side = MatchTeams.SideOf(player);
            entry.LastSeen = now;
            entry.DeadSince = player.IsDead ? entry.DeadSince ?? now : null;
        }

        UpdateLocalDeath(local!);

        if (result is not null)
            return;

        ulong ownSide = MatchTeams.SideOf(local!);
        if (sync is { Host: false })
        {
            if (sync.TryReceive(out int winner, out _))
                Finish(winner >= 0 && ownSide == (ulong)winner, winner < 0 ? 0 : 1);
            return;
        }
        if (sync != null && seen.Count + 1 < MatchTeams.PlayerCount)
            return;
        HashSet<ulong> standing = [.. seen.Values.Where(s => !IsOut(s)).Select(s => s.Side)];
        if (!defeated)
            standing.Add(ownSide);
        bool decided = standing.Count == 0 || (standing.Count == 1 && (seen.Count > 0 || defeated));
        if (!decided)
        {
            decideSince = null;
            return;
        }

        decideSince ??= now;
        if (Seconds(decideSince.Value) < DecideSeconds)
            return;

        if (sync != null && !sync.Publish(standing.Count == 0 ? -1 : (int)standing.Single(), false))
            return;
        Finish(standing.Contains(ownSide), standing.Count);
    }

    static void Finish(bool won, int sidesStanding)
    {
        result = won ? "won" : "lost";
        if (won && !defeated)
            EventFlagRepository.Set(GameFlags.Arena.ImmortalFlag, true); // the tide must not kill the winner under the banner
        MatchmakingModule.FinishBotMatch();
        EventFlagRepository.Set(won ? GameFlags.Arena.WinFlag : GameFlags.Arena.LoseFlag, true);
        Log.Info($"[BR] match decided: this player {result} ({seen.Count + 1} player(s) in the deathmatch, {sidesStanding} team(s) standing)");
    }

    static void UpdateLocalDeath(LocalPlayer local)
    {
        if (defeated)
            return;

        if (!local.IsDead || BattleRoyaleCombatModule.RedowningLocal)
        {
            localDeadSince = null;
            return;
        }

        localDeadSince ??= Stopwatch.GetTimestamp();
        if (Seconds(localDeadSince.Value) < DeathSettleSeconds)
            return;

        defeated = true;
        bool held = DeathHoldService.SetHold(true);
        Log.Info($"[BR] local player defeated at ({local.Position.X:F0}, {local.Position.Y:F0}, {local.Position.Z:F0}){(held ? ": held dead until the match is decided" : ", but the hold is off: the game may respawn them")}");
    }

    static bool IsOut(Seen entry) =>
        Seconds(entry.LastSeen) >= GoneSeconds || (entry.DeadSince is { } since && Seconds(since) >= OutDeadSeconds);

    static double Seconds(long since) => Stopwatch.GetElapsedTime(since).TotalSeconds;

    static void Reset()
    {
        Log.Info($"[BR] deathmatch over ({result ?? "not decided"}): end rules reset");
        DeathHoldService.SetHold(false);
        if (result == "won")
            EventFlagRepository.Set(GameFlags.Arena.ImmortalFlag, false);
        active = false;
        seen.Clear();
        localDeadSince = null;
        defeated = false;
        decideSince = null;
        result = null;
    }

    /// <summary>
    /// Console `br`: the end state in a few words.
    /// </summary>
    public static string Describe() =>
        !active ? "end rules off" :
        $"{(defeated ? "defeated" : "standing")}, others {seen.Values.Count(s => !IsOut(s))}/{seen.Count} standing, result {result ?? "open"}";
}
