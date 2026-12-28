using System.Diagnostics;
using Nightclash.Mod.Models;
using Nightclash.Mod.Network;
using Nightclash.Mod.Services;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Battle Royale defeat and victory (re/PROJECT_SCOPE.md §1). During the deathmatch any death of the local player is a
/// defeat (a rival, the tide, a mob or a fall: Leonardo 2026-12-10): the game's comeback is held (RespawnRepository.KeepPlayerDead), so the
/// player stays dead. A death before the deathmatch is none, also when the player is still dead as it begins: the game brings them back.
/// Every game counts who is still standing; when the players left are all of one team (MatchTeams; a player
/// alone is a team of one), or nobody is, the match is decided: the games of that team set the win flag, also the ones whose
/// player fell before (victory banner, then the expedition's win), every other game the lose flag (failure banner, then the
/// expedition's failure).
/// When nobody is left, the team whose last player died last wins (Leonardo 2026-12-24). A defeated player's game tells the
/// others when that player died (MessageBus, topic Defeat), so every game compares the same times and names the same winner.
/// </summary>
public static class BattleRoyaleEndModule
{
    /// <summary>
    /// HP 0 outside the downed state this long = the local player's death (Rust build: 800 ms).
    /// </summary>
    const double DeathSettleSeconds = 0.8;

    /// <summary>
    /// Another player is out once their own game says so. Without that message: dead this long, or missing from the player list
    /// this long.
    /// </summary>
    const double OutDeadSeconds = 12; // longer than the game takes to bring back one who died just before the deathmatch (7 s)
    const double GoneSeconds = 10;

    /// <summary>
    /// One team (or none) must be left this long before the match is decided: one stray reading never ends it.
    /// </summary>
    const double DecideSeconds = 2;

    internal sealed class Seen
    {
        public long LastSeen;
        public long? DeadSince;
        public long? DiedAt; // when their own game says they died (Unix ms, Steam's clock), null = not told
        public ulong Side;
        public ulong SteamId;
    }

    /// <summary>
    /// A player who is out of the match, when nobody is left standing.
    /// </summary>
    internal sealed class Fallen
    {
        /// <summary>
        /// The player's team (MatchTeams.SideOf).
        /// </summary>
        public required ulong Side { get; init; }

        /// <summary>
        /// The player's Steam id, the same in every game.
        /// </summary>
        public required ulong SteamId { get; init; }

        /// <summary>
        /// When the player died (Unix ms, Steam's clock).
        /// </summary>
        public required long DiedAt { get; init; }

        /// <summary>
        /// The player's kills in this match.
        /// </summary>
        public required int Kills { get; init; }
    }

    static bool active;
    static readonly Dictionary<ulong, Seen> seen = [];
    private static readonly Dictionary<ulong, long> deathTimes = []; // by Steam id, as the games of the defeated players and bots told them
    static long? localDeadSince;
    private static long? deadAtStartSince; // the local player was dead as the deathmatch began, null once they are back
    private static long localDiedAt; // when the local player died, once defeated (Unix ms, Steam's clock)
    static bool defeated;
    static long? decideSince;
    static string? result;

    public static bool IsDefeated => defeated;

    /// <summary>
    /// The game of this player, or the one that plays this bot, said that they are out of the match.
    /// </summary>
    internal static bool IsKnownDefeated(ulong steamId) => deathTimes.ContainsKey(steamId);

    /// <summary>
    /// A bot this game plays is out of the match: the other games hear it with the time, as for a player.
    /// </summary>
    internal static void ReportBotDefeat(ulong bot)
    {
        long diedAt = SteamClockService.GetTime().ToUnixTimeMilliseconds();
        deathTimes[bot] = diedAt;
        if (MatchmakingModule.OtherPlayers.Length > 0)
        {
            (uint key, uint value) = GetDefeatMessage(diedAt, bot);
            MessageBus.Publish(MessageBus.Topics.Defeat, key, value);
        }
    }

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
            if (!inMatch)
            {
                // Nothing from an old match counts in the next one. In a match it waits: another game can enter the deathmatch first.
                MessageBus.Take(MessageBus.Topics.Defeat);
            }
            return;
        }
        if (!active)
        {
            active = true;
            deadAtStartSince = local!.IsDead ? Stopwatch.GetTimestamp() : null;
            Log.Info($"[BR] deathmatch: {players.Count} player(s) in the match, a death is a defeat now{(local.IsDead ? "; the local player died before it and comes back" : "")}");
        }

        foreach (ReceivedMessage message in MessageBus.Take(MessageBus.Topics.Defeat))
        {
            long diedAt = GetDeathTime(message.Message.Key, message.Message.Value);
            ulong defeatedId = GetDefeatedBot(message.Message.Key) ?? message.From;
            if (deathTimes.TryAdd(defeatedId, diedAt))
            {
                Log.Info($"[BR] player {defeatedId} is defeated: died at {diedAt}");
            }
        }

        long now = Stopwatch.GetTimestamp();
        foreach (Player player in players.Where(p => !p.IsLocalPlayer).Concat(BotsModule.GetBotsElsewhere()))
        {
            if (!seen.TryGetValue(player.SessionId, out Seen? entry))
                seen[player.SessionId] = entry = new Seen();
            entry.Side = MatchTeams.SideOf(player);
            if (player.SteamId != 0)
                entry.SteamId = player.SteamId;
            entry.LastSeen = now;
            entry.DeadSince = GetDeadSince(player, entry.DeadSince, now);
        }
        foreach (Seen entry in seen.Values)
        {
            if (deathTimes.TryGetValue(entry.SteamId, out long diedAt))
            {
                entry.DiedAt = diedAt;
            }
        }

        UpdateLocalDeath(local!);

        if (result is not null)
            return;

        ulong ownSide = MatchTeams.SideOf(local!);
        HashSet<ulong> standing = GetStandingSides(seen.Values, ownSide, defeated, now);
        if (!IsOneSideLeft(standing, seen.Count, defeated) || BotsModule.IsSomeoneComingBack)
        {
            decideSince = null;
            return;
        }

        decideSince ??= now;
        if (!IsResultDue(decideSince.Value, now))
        {
            return;
        }

        HashSet<ulong> winningSides = standing;
        if (standing.Count == 0 && seen.Count > 0)
        {
            winningSides = [GetLastSideToFall(GetFallenPlayers(local!, ownSide, now), MatchmakingModule.MatchGuid ?? Guid.Empty)];
        }

        bool won = winningSides.Contains(ownSide);
        result = won ? "won" : "lost";
        List<ulong> winners = [.. seen.Values.Where(entry => winningSides.Contains(entry.Side)).Select(entry => entry.SteamId)];
        if (won)
            winners.Add(SteamService.GetLocalInstanceSteamId());
        MatchReportModule.AddMatchEvent(MatchEventType.MatchEnded, null, null, winners, null);
        MatchResultModule.DecideMatch(won, winners, null, GetDeathTimes(now));
        if (won && !defeated)
            EventFlagRepository.UpdateFlag(GameFlags.Arena.ImmortalFlag, true); // the tide must not kill the winner under the banner
        EventFlagRepository.UpdateFlag(won ? GameFlags.Arena.WinFlag : GameFlags.Arena.LoseFlag, true);
        Log.Info($"[BR] match decided: this player {result} ({seen.Count + 1} player(s) in the deathmatch, {standing.Count} team(s) standing), winners [{string.Join(", ", winners)}]");
    }

    /// <summary>
    /// Nobody is left: every player of the deathmatch with the time they died. A player whose game did not tell it died when this
    /// game saw it, or when it saw them for the last time.
    /// </summary>
    private static List<Fallen> GetFallenPlayers(Player local, ulong ownSide, long now)
    {
        List<Fallen> fallen =
        [
            new Fallen
            {
                Side = ownSide,
                SteamId = SteamService.GetLocalInstanceSteamId(),
                DiedAt = localDiedAt,
                Kills = ScoreboardModule.GetScore(local.SessionId).Kills,
            },
        ];
        foreach ((ulong sessionId, Seen entry) in seen)
        {
            fallen.Add(new Fallen { Side = entry.Side, SteamId = entry.SteamId, DiedAt = GetDiedAt(entry, now), Kills = ScoreboardModule.GetScore(sessionId).Kills });
        }
        Log.Info($"[BR] nobody is left standing: {string.Join(", ", fallen.Select(player => $"team {player.Side:X} died at {player.DiedAt} with {player.Kills} kill(s)"))}");
        return fallen;
    }

    /// <summary>
    /// When a player who is out died (Unix ms, Steam's clock): as their own game told it, or as this game saw it.
    /// </summary>
    private static long GetDiedAt(Seen entry, long now)
    {
        return entry.DiedAt ?? GetSteamTime(entry.DeadSince ?? entry.LastSeen, now);
    }

    /// <summary>
    /// When each player of the deathmatch who is out died, by Steam id: their places in the match.
    /// </summary>
    private static Dictionary<ulong, long> GetDeathTimes(long now)
    {
        var times = new Dictionary<ulong, long>();
        if (defeated)
        {
            times[SteamService.GetLocalInstanceSteamId()] = localDiedAt;
        }
        foreach (Seen entry in seen.Values.Where(entry => IsOut(entry, now)))
        {
            times[entry.SteamId] = GetDiedAt(entry, now);
        }
        return times;
    }

    /// <summary>
    /// The team whose last player died last. Two teams at the very same millisecond: the one with more kills; the same kills too:
    /// a draw by lot. The match's id picks, from the teams in the order of their lowest Steam id, so every game draws the same team.
    /// </summary>
    internal static ulong GetLastSideToFall(List<Fallen> fallen, Guid matchGuid)
    {
        long lastDeath = fallen.Max(player => player.DiedAt);
        HashSet<ulong> last = [.. fallen.Where(player => player.DiedAt == lastDeath).Select(player => player.Side)];

        Dictionary<ulong, int> kills = last.ToDictionary(side => side, side => fallen.Where(player => player.Side == side).Sum(player => player.Kills));
        int mostKills = kills.Values.Max();
        List<ulong> level = [.. last.Where(side => kills[side] == mostKills)
            .OrderBy(side => fallen.Where(player => player.Side == side).Min(player => player.SteamId))];

        uint lot = BitConverter.ToUInt32(matchGuid.ToByteArray());
        return level[(int)(lot % (uint)level.Count)];
    }

    /// <summary>
    /// The Defeat message of the sender or of a bot (its Steam id) that died at this time (Unix ms), and both back from the message:
    /// key = bot (8 bits, 0 = the sender, 1 = "Bot 1") | upper part of the time (24 bits), value = lower half of the time.
    /// </summary>
    internal static (uint Key, uint Value) GetDefeatMessage(long diedAt, ulong? bot = null)
    {
        uint number = bot == null ? 0 : (uint)BotIds.GetIndex(bot.Value) + 1;
        return ((number << 24) | (uint)(diedAt >> 32), (uint)diedAt);
    }

    internal static long GetDeathTime(uint key, uint value)
    {
        return ((long)(key & 0xFFFFFF) << 32) | value;
    }

    internal static ulong? GetDefeatedBot(uint key)
    {
        uint number = key >> 24;
        return number is 0 or > BotIds.MostBots ? null : BotIds.GetId((int)number - 1);
    }

    /// <summary>
    /// A moment of this PC's stopwatch on Steam's clock (Unix ms).
    /// </summary>
    private static long GetSteamTime(long timestamp, long now)
    {
        return SteamClockService.GetTime().ToUnixTimeMilliseconds() - (long)Stopwatch.GetElapsedTime(timestamp, now).TotalMilliseconds;
    }

    private static void UpdateLocalDeath(Player local)
    {
        if (defeated)
            return;

        if (!local.IsDead || ReviveGuardService.IsPuttingPlayerDownAgain)
        {
            localDeadSince = null;
            deadAtStartSince = null;
            return;
        }
        if (IsComingBack(deadAtStartSince, Stopwatch.GetTimestamp()))
        {
            return;
        }

        localDeadSince ??= Stopwatch.GetTimestamp();
        if (Seconds(localDeadSince.Value) < DeathSettleSeconds)
            return;

        defeated = true;
        localDiedAt = GetSteamTime(localDeadSince.Value, Stopwatch.GetTimestamp());
        (uint key, uint value) = GetDefeatMessage(localDiedAt);
        if (!MessageBus.Publish(MessageBus.Topics.Defeat, key, value))
        {
            Log.Error("[BR] the defeat was not sent to the other players: the network queue is full");
        }
        bool held = RespawnRepository.KeepPlayerDead();
        Log.Info($"[BR] local player defeated at ({local.Position.X:F0}, {local.Position.Y:F0}, {local.Position.Z:F0}){(held ? ": held dead until the match is decided" : ", but the hold is off: the game may respawn them")}");
    }

    /// <summary>
    /// The player died before the deathmatch, and the game still brings them back: that death is no defeat. After OutDeadSeconds nobody
    /// waits for them any more.
    /// </summary>
    internal static bool IsComingBack(long? deadAtStartSince, long now)
    {
        return deadAtStartSince != null && Stopwatch.GetElapsedTime(deadAtStartSince.Value, now).TotalSeconds < OutDeadSeconds;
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
    /// Another player is out: their game said so, or they are dead for OutDeadSeconds, or not seen for GoneSeconds.
    /// </summary>
    internal static bool IsOut(Seen entry, long now)
    {
        if (entry.DiedAt != null)
        {
            return true;
        }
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
        deathTimes.Clear();
        localDeadSince = null;
        deadAtStartSince = null;
        localDiedAt = 0;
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
