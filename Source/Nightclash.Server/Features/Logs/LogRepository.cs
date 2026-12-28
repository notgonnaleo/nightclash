using System.Data;
using Dapper;
using Nightclash.Shared.Models;

namespace Nightclash.Server.Features.Logs;

/// <summary>
/// The uploaded logs, as the admin pages read them.
/// </summary>
public static class LogRepository
{
    /// <summary>
    /// Which logs are asked for, for the page of logs and for their count. Every part that is null or false asks for all.
    /// </summary>
    private const string FilterSql = """
        FROM log_files
        JOIN players ON players.id = log_files.player_id
        WHERE (@SteamId::bigint IS NULL OR players.steam_id = @SteamId)
            AND (@Search::text IS NULL OR position(lower(@Search) IN lower(players.steam_personaname)) > 0 OR players.steam_id::text = @Search)
            AND (NOT @OnlyCrashes OR position('_crash_' IN log_files.file_name) > 0)
        """;

    /// <summary>
    /// One page of the logs, the newest first: of one player, or of the players whose name has the search text or whose Steam ID is it.
    /// </summary>
    public static async Task<List<LogListItem>> GetLogs(IDbConnection conn, long? steamId, string? search, bool onlyCrashes, int page, int pageSize,
        CancellationToken ct)
    {
        const string LogsSql = $"""
            SELECT log_files.id, players.steam_id, players.steam_personaname AS player_name,
                position('_crash_' IN log_files.file_name) > 0 AS is_launcher_crash, log_files.size_bytes, log_files.created_at
            {FilterSql}
            ORDER BY log_files.created_at DESC, log_files.id DESC
            LIMIT @PageSize OFFSET @Skipped
            """;

        IEnumerable<LogListItem> logs = await conn.QueryAsync<LogListItem>(new CommandDefinition(
            LogsSql,
            new { SteamId = steamId, Search = search, OnlyCrashes = onlyCrashes, PageSize = pageSize, Skipped = (page - 1) * pageSize },
            cancellationToken: ct));
        return logs.ToList();
    }

    public static Task<long> GetLogCount(IDbConnection conn, long? steamId, string? search, bool onlyCrashes, CancellationToken ct)
    {
        const string CountSql = $"SELECT count(*) {FilterSql}";

        return conn.ExecuteScalarAsync<long>(new CommandDefinition(
            CountSql,
            new { SteamId = steamId, Search = search, OnlyCrashes = onlyCrashes },
            cancellationToken: ct));
    }

    /// <summary>
    /// Where the log's zip is, or null when there is no such log.
    /// </summary>
    public static Task<LogFile?> GetLogFile(IDbConnection conn, long logId, CancellationToken ct)
    {
        const string FileSql = """
            SELECT players.steam_id, log_files.file_name, log_files.file_path
            FROM log_files
            JOIN players ON players.id = log_files.player_id
            WHERE log_files.id = @LogId
            """;

        return conn.QuerySingleOrDefaultAsync<LogFile>(new CommandDefinition(FileSql, new { LogId = logId }, cancellationToken: ct));
    }
}
