using System.Data;
using Dapper;
using Nightclash.Shared.Models;

namespace Nightclash.Server.Features.Matches;

/// <summary>
/// The finished matches, as the admin pages read them.
/// </summary>
public static class MatchRepository
{
    /// <summary>
    /// A match as the admin pages show it, for the list and for one match. The winners come from the match's end, which has one row.
    /// </summary>
    private const string MatchItemSql = """
        SELECT matches.id, matches.match_guid, matches.mode, matches.origin, matches.team_size, matches.player_count, matches.mod_version,
            matches.started_at, matches.ended_at,
            (SELECT ARRAY(
                SELECT COALESCE(
                        players.steam_personaname,
                        CASE WHEN winners.steam_id::bigint BETWEEN @FirstBot AND @LastBot THEN 'Bot ' || (winners.steam_id::bigint - @FirstBot + 1) END,
                        winners.steam_id)
                FROM jsonb_array_elements_text(match_events.data->'winners') AS winners (steam_id)
                LEFT JOIN players ON players.steam_id = winners.steam_id::bigint
                ORDER BY 1)
            FROM match_events
            WHERE match_events.match_id = matches.id AND match_events.type = @MatchEnded) AS winner_names
        FROM matches
        """;

    /// <summary>
    /// Which matches are asked for, for the page of matches and for their count. Every part that is null asks for all.
    /// </summary>
    private const string FilterSql = """

        WHERE (@Mode::smallint IS NULL OR matches.mode = @Mode)
            AND (@Search::text IS NULL OR EXISTS (
                SELECT 1
                FROM player_matches
                JOIN players ON players.id = player_matches.player_id
                WHERE player_matches.match_id = matches.id
                    AND (position(lower(@Search) IN lower(players.steam_personaname)) > 0 OR players.steam_id::text = @Search)))
        """;

    /// <summary>
    /// One page of the matches, the newest first: of one mode, and with a player whose name has the search text or whose Steam ID is it.
    /// </summary>
    public static async Task<List<MatchListItem>> GetMatches(IDbConnection conn, MatchMode? mode, string? search, int page, int pageSize, CancellationToken ct)
    {
        const string MatchesSql = MatchItemSql + FilterSql + """

            ORDER BY matches.started_at DESC, matches.id DESC
            LIMIT @PageSize OFFSET @Skipped
            """;

        IEnumerable<MatchListItem> matches = await conn.QueryAsync<MatchListItem>(new CommandDefinition(
            MatchesSql,
            new
            {
                MatchEnded = (short)MatchEventType.MatchEnded,
                FirstBot = BotSteamId.First,
                LastBot = BotSteamId.Last,
                Mode = (short?)mode,
                Search = search,
                PageSize = pageSize,
                Skipped = (page - 1) * pageSize,
            },
            cancellationToken: ct));
        return matches.ToList();
    }

    public static Task<long> GetMatchCount(IDbConnection conn, MatchMode? mode, string? search, CancellationToken ct)
    {
        const string CountSql = "SELECT count(*) FROM matches" + FilterSql;

        return conn.ExecuteScalarAsync<long>(new CommandDefinition(CountSql, new { Mode = (short?)mode, Search = search }, cancellationToken: ct));
    }

    /// <summary>
    /// One match, or null when there is no such match.
    /// </summary>
    public static Task<MatchListItem?> GetMatch(IDbConnection conn, long matchId, CancellationToken ct)
    {
        const string MatchSql = MatchItemSql + " WHERE matches.id = @MatchId";

        return conn.QuerySingleOrDefaultAsync<MatchListItem>(new CommandDefinition(
            MatchSql,
            new { MatchEnded = (short)MatchEventType.MatchEnded, FirstBot = BotSteamId.First, LastBot = BotSteamId.Last, MatchId = matchId },
            cancellationToken: ct));
    }

    /// <summary>
    /// The players whose game sent its result, by team, the most kills first.
    /// </summary>
    public static async Task<List<MatchPlayerItem>> GetPlayers(IDbConnection conn, long matchId, CancellationToken ct)
    {
        const string PlayersSql = """
            SELECT players.steam_id, player_characters.character_name, player_matches.team, leaders.steam_id AS party_leader_steam_id,
                player_matches.party_size, player_matches.kills, player_matches.deaths, player_matches.rounds_won
            FROM player_matches
            JOIN players ON players.id = player_matches.player_id
            LEFT JOIN player_characters ON player_characters.id = player_matches.character_id
            LEFT JOIN players AS leaders ON leaders.id = player_matches.party_leader_id
            WHERE player_matches.match_id = @MatchId
            ORDER BY player_matches.team, player_matches.kills DESC, player_matches.deaths, players.id
            """;

        IEnumerable<MatchPlayerItem> players = await conn.QueryAsync<MatchPlayerItem>(new CommandDefinition(
            PlayersSql,
            new { MatchId = matchId },
            cancellationToken: ct));
        return players.ToList();
    }

    /// <summary>
    /// What happened to the players, in order.
    /// </summary>
    public static async Task<List<MatchCombatItem>> GetCombatEvents(IDbConnection conn, long matchId, CancellationToken ct)
    {
        const string CombatEventsSql = """
            SELECT combat_events.type, players.steam_id, COALESCE(by_players.steam_id, @FirstBot + combat_events.by_bot - 1) AS by_steam_id,
                combat_events.round, combat_events.occurred_at
            FROM combat_events
            JOIN players ON players.id = combat_events.player_id
            LEFT JOIN players AS by_players ON by_players.id = combat_events.by_player_id
            WHERE combat_events.match_id = @MatchId
            ORDER BY combat_events.occurred_at, combat_events.player_id, combat_events.seq
            """;

        IEnumerable<MatchCombatItem> combatEvents = await conn.QueryAsync<MatchCombatItem>(new CommandDefinition(
            CombatEventsSql,
            new { FirstBot = BotSteamId.First, MatchId = matchId },
            cancellationToken: ct));
        return combatEvents.ToList();
    }

    /// <summary>
    /// The rounds, the end of the match and the players who left, in order.
    /// </summary>
    public static async Task<List<MatchEventItem>> GetMatchEvents(IDbConnection conn, long matchId, CancellationToken ct)
    {
        const string MatchEventsSql = """
            SELECT match_events.type, match_events.round, COALESCE(players.steam_id, @FirstBot + (match_events.data->>'bot')::bigint - 1) AS steam_id,
                ARRAY(SELECT jsonb_array_elements_text(match_events.data->'winners')::bigint) AS winner_steam_ids,
                COALESCE((match_events.data->>'timed')::boolean, false) AS timed, match_events.occurred_at
            FROM match_events
            LEFT JOIN players ON players.id = match_events.player_id
            WHERE match_events.match_id = @MatchId
            ORDER BY match_events.occurred_at, match_events.id
            """;

        IEnumerable<MatchEventItem> matchEvents = await conn.QueryAsync<MatchEventItem>(new CommandDefinition(
            MatchEventsSql,
            new { FirstBot = BotSteamId.First, MatchId = matchId },
            cancellationToken: ct));
        return matchEvents.ToList();
    }

    /// <summary>
    /// The names of these players. A player we never saw is left out.
    /// </summary>
    public static async Task<List<MatchPerson>> GetPeople(IDbConnection conn, IEnumerable<long> steamIds, CancellationToken ct)
    {
        const string PeopleSql = "SELECT steam_id, steam_personaname AS name FROM players WHERE steam_id = ANY(@SteamIds)";

        IEnumerable<MatchPerson> people = await conn.QueryAsync<MatchPerson>(new CommandDefinition(
            PeopleSql,
            new { SteamIds = steamIds.ToArray() },
            cancellationToken: ct));
        return people.ToList();
    }
}
