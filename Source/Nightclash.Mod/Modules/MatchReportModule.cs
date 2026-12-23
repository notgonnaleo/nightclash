using Nightclash.Mod.Services;
using Nightclash.Shared.Models;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Sends each match of ours to our API (POST /v1/matches, CLOUD.md) once, when this game is back from it, the way PresenceModule
/// sends the heartbeat: the match, this game's own player in it, what happened to that player (downs, kills, deaths, revives) and
/// what happened in the match as this game saw it (rounds, its end, players who left).
/// Only matches the queue or a custom match room started: they carry the match id (MatchmakingModule.MatchGuid), the same in every
/// game of the match. Each game sends only its own player's events, as the kill feed reports only its own player's deaths.
/// </summary>
public static class MatchReportModule
{
    private static bool inMatch;

    // The match this game is in, taken when it starts. matchGuid null = not one to send.
    private static Guid? matchGuid;
    private static ulong steamLobbyId;
    private static MatchMode mode;
    private static MatchOrigin origin;
    private static int teamSize;
    private static int playerCount;
    private static DateTimeOffset startedAt;

    // This game's player, taken when the match starts; the score is taken every tick and only ever grows, because the scoreboard
    // empties itself at the end of the match before this module sees the end.
    private static ulong steamId;
    private static string? gameName;
    private static int? saveSlot;
    private static string? characterName;
    private static int? team;
    private static ulong? partyLeader;
    private static int? partySize;
    private static int kills;
    private static int deaths;
    private static int? roundsWon;

    // What happened to this game's player, in order, and the Steam id of every player seen in the match by their kill feed id
    // (a killer who left meanwhile is still known).
    private static readonly List<CombatEvent> combatEvents = [];
    private static readonly List<MatchEvent> matchEvents = [];
    private static readonly Dictionary<ushort, ulong> steamIds = [];
    private static byte lastCombatState;

    // The last match started here: the same match id never starts twice (the way back to the Roundtable can look like a match).
    private static Guid? lastMatchGuid;

    public static void Update(GameSnapshot snapshot)
    {
        Player? local = snapshot.Local;
        if (local == null)
        {
            return; // a loading screen: the match goes on
        }

        bool inMatchNow = !local.IsPlayerAtRoundtable && MatchModeModule.Current != MatchMode.None;
        if (inMatchNow && inMatch)
        {
            GetScore(local);
            GetSteamIds(snapshot.Players);
            WatchRevive(local, snapshot.Players);
            return;
        }
        if (inMatchNow == inMatch)
        {
            return;
        }
        inMatch = inMatchNow;

        if (inMatch)
        {
            GetMatch(local);
        }
        else
        {
            SendMatch();
        }
    }

    /// <summary>
    /// Something happened to this game's player in the match. `by`: the other player's kill feed id (the upper half of their session
    /// id), null when not known.
    /// </summary>
    public static void AddCombatEvent(CombatEventType type, ushort? by)
    {
        const int CombatEventsMax = 100;

        if (matchGuid == null || combatEvents.Count >= CombatEventsMax)
        {
            return;
        }

        long? bySteamId = null;
        if (by != null && steamIds.TryGetValue(by.Value, out ulong found))
        {
            bySteamId = (long)found;
        }

        combatEvents.Add(new CombatEvent
        {
            Type = type,
            BySteamId = bySteamId,
            Round = mode.IsArena() ? ArenaRoundModule.CurrentRound : null,
            OccurredAt = SteamClockService.GetTime(),
        });
    }

    /// <summary>
    /// Something happened in the match. `round`: the Arena round, null for the match's end and in a Battle Royale; `player`: who it
    /// is about (player_left); `winners`: the side that won (round_ended, match_ended).
    /// </summary>
    public static void AddMatchEvent(MatchEventType type, int? round, ulong? player, IEnumerable<ulong>? winners, bool? timed)
    {
        const int MatchEventsMax = 50;

        if (matchGuid == null || matchEvents.Count >= MatchEventsMax)
        {
            return;
        }

        List<long>? winnerSteamIds = null;
        if (winners != null)
        {
            winnerSteamIds = GetWinnerSteamIds(winners);
        }

        matchEvents.Add(new MatchEvent
        {
            Type = type,
            Round = round,
            SteamId = player != null && player.Value != 0 ? (long)player.Value : null,
            WinnerSteamIds = winnerSteamIds,
            Timed = timed,
            OccurredAt = SteamClockService.GetTime(),
        });
    }

    /// <summary>
    /// The winners as our API takes them: each once, without the players whose Steam id is not known.
    /// </summary>
    internal static List<long> GetWinnerSteamIds(IEnumerable<ulong> winners)
    {
        return [.. winners.Where(id => id != 0).Distinct().Select(id => (long)id)];
    }

    /// <summary>
    /// The match started: what the matchmaking knows about it, who this game's player is, and the time.
    /// </summary>
    private static void GetMatch(Player local)
    {
        matchGuid = null;
        var activity = MatchmakingModule.Activity;
        if (activity == null || MatchmakingModule.MatchGuid == null)
        {
            Log.Info("[MATCH REPORT] a match the queue or a room did not start: not sent to our API");
            return;
        }

        if (MatchmakingModule.MatchGuid == lastMatchGuid)
        {
            return;
        }

        matchGuid = MatchmakingModule.MatchGuid;
        lastMatchGuid = matchGuid;
        steamLobbyId = MatchmakingModule.MatchLobbyId;
        mode = activity.Value.Mode;
        origin = MatchmakingModule.FromRoom ? MatchOrigin.Room : MatchOrigin.Queue;
        teamSize = activity.Value.TeamSize;
        playerCount = MatchmakingModule.MatchedPlayerCount;
        startedAt = SteamClockService.GetTime();

        steamId = SteamService.GetLocalInstanceSteamId();
        gameName = SteamService.GetName(steamId);
        saveSlot = SaveRepository.GetSaveSlot();
        characterName = local.GameName;
        var own = MatchTeams.Own;
        team = own != null ? own.Value.Team : null;
        var party = MatchmakingModule.Party;
        partyLeader = party != null ? party.Value.Leader : null;
        partySize = party != null ? party.Value.Size : null;
        kills = 0;
        deaths = 0;
        roundsWon = null;
        GetScore(local);
        combatEvents.Clear();
        matchEvents.Clear();
        steamIds.Clear();
        lastCombatState = local.CombatState;

        Log.Info($"[MATCH REPORT] match {matchGuid} started: lobby {steamLobbyId}, {mode}, {origin}, team size {teamSize}, {playerCount} players");
    }

    private static void GetScore(Player local)
    {
        if (IsReportedPlayer(local, steamId))
        {
            var score = ScoreboardModule.GetScore(local.SessionId);
            kills = Math.Max(kills, score.Kills);
            deaths = Math.Max(deaths, score.Deaths);
        }
        if (mode.IsArena())
        {
            roundsWon = Math.Max(roundsWon ?? 0, ArenaRoundModule.LocalWins);
        }
    }

    /// <summary>
    /// The player still has their own place in the session. When the connection is lost their Steam id is 0 and their session id can
    /// be the one another player had, with that player's score.
    /// </summary>
    internal static bool IsReportedPlayer(Player local, ulong reportedSteamId)
    {
        return local.SteamId == reportedSteamId;
    }

    private static void GetSteamIds(List<Player> players)
    {
        foreach (Player player in players)
        {
            if (player.SteamId != 0)
            {
                steamIds[ShortId(player.SessionId)] = player.SteamId;
            }
        }
    }

    private static void WatchRevive(Player local, List<Player> players)
    {
        byte state = local.CombatState;
        if (IsRevived(lastCombatState, state, mode))
        {
            Player? reviver = GetReviver(local, players);
            AddCombatEvent(CombatEventType.Revived, reviver != null ? ShortId(reviver.SessionId) : null);
        }
        lastCombatState = state;
    }

    /// <summary>
    /// Down (state 1) then getting up (state 2): somebody revived this game's player; state 2 never follows a respawn.
    /// Not in the Arena: there the mod itself stands a downed player up.
    /// </summary>
    internal static bool IsRevived(byte stateBefore, byte state, MatchMode mode)
    {
        return stateBefore == 1 && state == 2 && !mode.IsArena();
    }

    /// <summary>
    /// The player whose hits emptied the local player's revive bar, null when it is not known.
    /// </summary>
    internal static Player? GetReviver(Player local, List<Player> players)
    {
        ulong? reviver = local.Downed != null ? local.Downed.RevivedBy : null;
        return reviver != null ? players.Find(player => !player.IsLocalPlayer && player.Handle == reviver) : null;
    }

    private static ushort ShortId(ulong sessionId) => (ushort)(sessionId >> 32);

    /// <summary>
    /// This game is back from the match: one POST, in the background.
    /// </summary>
    private static async void SendMatch()
    {
        if (matchGuid == null)
        {
            return;
        }

        var request = new MatchRequest
        {
            MatchGuid = matchGuid.Value,
            SteamLobbyId = (long)steamLobbyId,
            Mode = mode,
            Origin = origin,
            TeamSize = teamSize,
            PlayerCount = playerCount,
            ModVersion = ApiBuild.ModVersion,
            StartedAt = startedAt,
            EndedAt = SteamClockService.GetTime(),
            Player = new MatchPlayer
            {
                SteamId = (long)steamId,
                GameName = gameName,
                SaveSlot = saveSlot,
                CharacterName = characterName,
                Team = team,
                PartyLeaderSteamId = (long?)partyLeader,
                PartySize = partySize,
                Kills = kills,
                Deaths = deaths,
                RoundsWon = roundsWon,
            },
            CombatEvents = [.. combatEvents],
            MatchEvents = [.. matchEvents],
        };
        matchGuid = null;

        bool sent = await ApiClient.Post("v1/matches", request);
        if (sent)
        {
            Log.Info($"[MATCH REPORT] match {request.MatchGuid} sent ({(request.EndedAt - request.StartedAt).TotalSeconds:F0} s, {request.Player.Kills} kills, {request.Player.Deaths} deaths, {request.CombatEvents.Count} combat events, {request.MatchEvents.Count} match events)");
        }
    }
}
