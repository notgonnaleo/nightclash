using System.Diagnostics;
using Nightclash.Mod.Models;
using Nightclash.Mod.Services;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Battle Royale defeat and victory (re/PROJECT_SCOPE.md §1). During the deathmatch any death of the local player is a
/// defeat (a rival, the tide, a mob or a fall: Leonardo 2026-12-10): the game's comeback is held (RespawnRepository.KeepPlayerDead), so the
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

    internal sealed class Seen
    {
        public long LastSeen;
        public long? DeadSince;
        public ulong Side;
        public ulong SteamId;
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

    public static void Update(GameSnapshot snapshot)
    {
        List<Player> players = snapshot.Players;
        RespawnRepository.KeepBreakpointArmed();

        Player? local = snapshot.Local;
        bool inMatch = MatchModeModule.Current == MatchMode.BattleRoyale && local is { IsPlayerAtRoundtable: false };
        if (!inMatch || !BattleRoyaleModule.IsDeathmatch)
        {
            if (active)
                Reset();
            return;
        }
        if (!active)
        {
            active = true;
            Log.Info($"[BR] deathmatch: {players.Count} player(s) in the match, a death is a defeat now");
        }

        long now = Stopwatch.GetTimestamp();
        foreach (Player player in players.Where(p => !p.IsLocalPlayer))
        {
            if (!seen.TryGetValue(player.SessionId, out Seen? entry))
                seen[player.SessionId] = entry = new Seen();
            entry.Side = MatchTeams.SideOf(player);
            if (player.SteamId != 0)
                entry.SteamId = player.SteamId;
            entry.LastSeen = now;
            entry.DeadSince = GetDeadSince(player, entry.DeadSince, now);
        }

        UpdateLocalDeath(local!);

        if (result is not null)
            return;

        ulong ownSide = MatchTeams.SideOf(local!);
        HashSet<ulong> standing = GetStandingSides(seen.Values, ownSide, defeated, now);
        if (!IsOneSideLeft(standing, seen.Count, defeated))
        {
            decideSince = null;
            return;
        }

        decideSince ??= now;
        if (!IsResultDue(decideSince.Value, now))
        {
            return;
        }

        bool won = standing.Contains(ownSide);
        result = won ? "won" : "lost";
        List<ulong> winners = [.. seen.Values.Where(entry => standing.Contains(entry.Side)).Select(entry => entry.SteamId)];
        if (won)
            winners.Add(SteamService.GetLocalInstanceSteamId());
        MatchReportModule.AddMatchEvent(MatchEventType.MatchEnded, null, null, winners, null);
        if (won && !defeated)
            EventFlagRepository.UpdateFlag(GameFlags.Arena.ImmortalFlag, true); // the tide must not kill the winner under the banner
        EventFlagRepository.UpdateFlag(won ? GameFlags.Arena.WinFlag : GameFlags.Arena.LoseFlag, true);
        Log.Info($"[BR] match decided: this player {result} ({seen.Count + 1} player(s) in the deathmatch, {standing.Count} team(s) standing)");
    }

    private static void UpdateLocalDeath(Player local)
    {
        if (defeated)
            return;

        if (!local.IsDead || ReviveGuardService.IsPuttingPlayerDownAgain)
        {
            localDeadSince = null;
            return;
        }

        localDeadSince ??= Stopwatch.GetTimestamp();
        if (Seconds(localDeadSince.Value) < DeathSettleSeconds)
            return;

        defeated = true;
        bool held = RespawnRepository.KeepPlayerDead();
        Log.Info($"[BR] local player defeated at ({local.Position.X:F0}, {local.Position.Y:F0}, {local.Position.Z:F0}){(held ? ": held dead until the match is decided" : ", but the hold is off: the game may respawn them")}");
    }

    /// <summary>
    /// Since when another player is dead, null while they are not. A downed player is not dead: they still fight on.
    /// </summary>
    internal static long? GetDeadSince(Player player, long? deadSince, long now)
    {
        if (!player.IsDead)
        {
            return null;
        }
        return deadSince ?? now;
    }

    /// <summary>
    /// Another player is out: dead for OutDeadSeconds, or not seen for GoneSeconds.
    /// </summary>
    internal static bool IsOut(Seen entry, long now)
    {
        bool isGone = Stopwatch.GetElapsedTime(entry.LastSeen, now).TotalSeconds >= GoneSeconds;
        bool isDead = entry.DeadSince != null && Stopwatch.GetElapsedTime(entry.DeadSince.Value, now).TotalSeconds >= OutDeadSeconds;
        return isGone || isDead;
    }

    /// <summary>
    /// The teams with a player still standing (`others`: every player but the local one).
    /// </summary>
    internal static HashSet<ulong> GetStandingSides(IEnumerable<Seen> others, ulong ownSide, bool isDefeated, long now)
    {
        HashSet<ulong> standing = [.. others.Where(entry => !IsOut(entry, now)).Select(entry => entry.Side)];
        if (!isDefeated)
        {
            standing.Add(ownSide);
        }
        return standing;
    }

    /// <summary>
    /// One team is left, or nobody. A player who never had anybody else in the match has not won it.
    /// </summary>
    internal static bool IsOneSideLeft(HashSet<ulong> standing, int otherPlayers, bool isDefeated)
    {
        return standing.Count == 0 || (standing.Count == 1 && (otherPlayers > 0 || isDefeated));
    }

    /// <summary>
    /// One team has been left for DecideSeconds: the match is decided.
    /// </summary>
    internal static bool IsResultDue(long decideSince, long now)
    {
        return Stopwatch.GetElapsedTime(decideSince, now).TotalSeconds >= DecideSeconds;
    }

    static double Seconds(long since) => Stopwatch.GetElapsedTime(since).TotalSeconds;

    static void Reset()
    {
        Log.Info($"[BR] deathmatch over ({result ?? "not decided"}): end rules reset");
        RespawnRepository.LetPlayerRespawn();
        if (result == "won")
            EventFlagRepository.UpdateFlag(GameFlags.Arena.ImmortalFlag, false);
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
        $"{(defeated ? "defeated" : "standing")}, others {seen.Values.Count(s => !IsOut(s, Stopwatch.GetTimestamp()))}/{seen.Count} standing, result {result ?? "open"}";
}
