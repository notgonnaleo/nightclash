using System.Diagnostics;
using Nightclash.Mod.Models;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The result of a match for the scoreboard at its end (ScoreboardMenu, SCOREBOARD.md §11): who was in it, how far each team got and everyone's kills and
/// deaths. The Battle Royale and the Arena say when their match is decided (DecideMatch); the result is final once this game's player is
/// back at the Roundtable. A match that was never decided (the player left, the connection was lost) has none.
/// </summary>
public static class MatchResultModule
{
    /// <summary>
    /// Somebody seen in the match, also after they left it.
    /// </summary>
    internal sealed class Participant
    {
        public ulong SteamId;
        public ulong SessionId;
        public ulong Side; // MatchTeams.SideOf
        public string? Name;
        public Hero Hero;
        public bool IsLocalPlayer;
        public bool IsOwnTeam;
        public long LastSeenAt; // Unix ms, Steam's clock
        public int Kills;
        public int Deaths;
    }

    /// <summary>
    /// How the match was decided.
    /// </summary>
    private sealed class Decision
    {
        public required bool IsWon { get; init; }
        public required List<ulong> Winners { get; init; }
        public required string? RoundsText { get; init; }
        public required Dictionary<ulong, long> Reached { get; init; }
        public required MatchMode Mode { get; init; }
        public required int? TeamSize { get; init; }
        public required long DecidedAt { get; init; }
        public required long Seconds { get; init; }
    }

    private static readonly Dictionary<ulong, Participant> participants = []; // by Steam id, the same in every game
    private static bool inMatch;
    private static long startedAt; // Stopwatch timestamp
    private static Decision? decision;
    private static MatchResult? result;

    public static void Update(GameSnapshot snapshot)
    {
        Player? local = snapshot.Local;
        if (local == null)
        {
            return; // a loading screen: the match goes on
        }

        bool inMatchNow = !local.IsPlayerAtRoundtable && MatchModeModule.Current != MatchMode.None;
        if (inMatchNow && !inMatch)
        {
            participants.Clear();
            decision = null;
            startedAt = Stopwatch.GetTimestamp();
        }
        else if (!inMatchNow && inMatch && decision != null)
        {
            result = GetResult(decision);
            decision = null;
            Log.Info($"[SCOREBOARD] result: {result.ModeText}, {(result.IsWon ? "won" : "lost")} {result.RoundsText} after {result.Seconds} s: "
                + string.Join(", ", result.Players.Select(player => $"team {player.Team} {player.Name} ({player.Hero}) {player.Kills}/{player.Deaths}{(player.HasLeft ? " left" : "")}")));
        }
        inMatch = inMatchNow;

        if (inMatch)
        {
            if (decision == null)
            {
                GetParticipants([.. snapshot.Players, .. BotsModule.GetBotsElsewhere()]);
            }
            GetScores();
        }
    }

    /// <summary>
    /// The match has a result. `winners`: the Steam ids of the team that won; `roundsText`: the rounds of an Arena match; `reached`: how far
    /// each player got by Steam id, higher is better (a Battle Royale: when they died; a Free-for-All: the rounds they won).
    /// </summary>
    public static void DecideMatch(bool isWon, List<ulong> winners, string? roundsText, Dictionary<ulong, long> reached)
    {
        decision = new Decision
        {
            IsWon = isWon,
            Winners = winners,
            RoundsText = roundsText,
            Reached = reached,
            Mode = MatchModeModule.Current,
            TeamSize = MatchmakingModule.Activity?.TeamSize,
            DecidedAt = SteamClockService.GetTime().ToUnixTimeMilliseconds(),
            Seconds = (long)Stopwatch.GetElapsedTime(startedAt).TotalSeconds,
        };
    }

    /// <summary>
    /// The result of the match this game's player is still in, null until it is decided. A last kill can still change its numbers.
    /// </summary>
    public static MatchResult? GetDecidedResult()
    {
        return inMatch && decision != null ? GetResult(decision) : null;
    }

    /// <summary>
    /// The result of the match this game just came back from, once.
    /// </summary>
    public static MatchResult? TakeResult()
    {
        MatchResult? taken = result;
        result = null;
        return taken;
    }

    private static void GetParticipants(List<Player> players)
    {
        long now = SteamClockService.GetTime().ToUnixTimeMilliseconds();
        foreach (Player player in players)
        {
            ulong steamId = player.IsLocalPlayer ? CustomRoomModule.OwnId : player.SteamId; // the game may not say it to a player alone
            if (steamId == 0)
            {
                continue; // still loading, or not in the session any more
            }

            if (!participants.TryGetValue(steamId, out Participant? participant))
            {
                participant = new Participant { SteamId = steamId };
                participants[steamId] = participant;
            }
            participant.SessionId = player.SessionId;
            participant.Side = MatchTeams.SideOf(player);
            participant.IsLocalPlayer = player.IsLocalPlayer;
            participant.IsOwnTeam = player.IsLocalPlayer || MatchTeams.IsTeammate(player);
            participant.LastSeenAt = now;
            if (!string.IsNullOrWhiteSpace(player.GameName))
            {
                participant.Name = KillFeedModule.GetPlainName(player.GameName);
            }
            if (player.Hero != null)
            {
                participant.Hero = player.Hero.Value;
            }
        }
    }

    /// <summary>
    /// The scores only ever grow here: the scoreboard empties itself in a loading screen, and the last kill can come after the decision.
    /// </summary>
    private static void GetScores()
    {
        foreach (Participant participant in participants.Values)
        {
            var score = ScoreboardModule.GetScore(participant.SessionId);
            participant.Kills = Math.Max(participant.Kills, score.Kills);
            participant.Deaths = Math.Max(participant.Deaths, score.Deaths);
        }
    }

    private static MatchResult GetResult(Decision decided)
    {
        int ownPlayers = participants.Values.Count(participant => participant.IsOwnTeam);
        int rivalPlayers = participants.Count - ownPlayers;
        return new MatchResult
        {
            ModeText = GetModeText(decided.Mode, decided.TeamSize ?? ownPlayers, ownPlayers, rivalPlayers),
            IsWon = decided.IsWon,
            RoundsText = decided.RoundsText,
            Seconds = decided.Seconds,
            Players = GetPlayers([.. participants.Values], decided.Winners, decided.Reached, decided.Mode, decided.DecidedAt),
        };
    }

    /// <summary>
    /// The match as the player calls it. An Arena match between uneven teams, which only a custom room makes, says both sizes ("Arena 1v3").
    /// </summary>
    internal static string GetModeText(MatchMode mode, int teamSize, int ownPlayers, int rivalPlayers)
    {
        if (mode == MatchMode.Arena && rivalPlayers > 0 && ownPlayers != rivalPlayers)
        {
            return $"Arena {ownPlayers}v{rivalPlayers}";
        }
        return MatchmakingModule.GetQueueName(MatchmakingModule.GetQueue(mode), teamSize);
    }

    /// <summary>
    /// The rows of the scoreboard (SCOREBOARD.md §6): the winning team first, then the team that got further, then the one with more kills.
    /// In a team, the player with more kills first. Whoever was not seen for the last LeftAfterMs before the decision had left.
    /// </summary>
    internal static List<MatchResultPlayer> GetPlayers(List<Participant> everyone, List<ulong> winners, Dictionary<ulong, long> reached, MatchMode mode, long decidedAt)
    {
        const long LeftAfterMs = 10000;

        bool HasLeft(Participant participant)
        {
            return decidedAt - participant.LastSeenAt >= LeftAfterMs;
        }

        long GetReached(Participant participant)
        {
            if (reached.TryGetValue(participant.SteamId, out long value))
            {
                return value;
            }
            if (mode != MatchMode.BattleRoyale)
            {
                return 0;
            }
            return HasLeft(participant) ? participant.LastSeenAt : long.MaxValue; // nobody saw them die: gone, or still standing
        }

        List<List<Participant>> teams = [.. everyone
            .GroupBy(participant => participant.Side)
            .Select(team => team.OrderByDescending(player => player.Kills).ThenBy(player => player.Deaths).ThenBy(player => player.SteamId).ToList())
            .OrderByDescending(team => team.Any(player => winners.Contains(player.SteamId)))
            .ThenByDescending(team => team.Max(GetReached))
            .ThenByDescending(team => team.Sum(player => player.Kills))
            .ThenBy(team => team.Min(player => player.SteamId))];

        var players = new List<MatchResultPlayer>();
        for (int team = 0; team < teams.Count; team++)
        {
            foreach (Participant player in teams[team])
            {
                bool isFirst = player == teams[team][0];
                players.Add(new MatchResultPlayer
                {
                    Team = team,
                    Place = mode == MatchMode.BattleRoyale && isFirst ? team + 1 : null,
                    Name = player.Name ?? CustomRoomModule.NameOf(player.SteamId),
                    Hero = player.Hero,
                    IsLocalPlayer = player.IsLocalPlayer,
                    IsOwnTeam = player.IsOwnTeam,
                    HasLeft = HasLeft(player),
                    Kills = player.Kills,
                    Deaths = player.Deaths,
                });
            }
        }
        return players;
    }
}
