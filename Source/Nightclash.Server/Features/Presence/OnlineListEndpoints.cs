using Dapper;
using Nightclash.Server.Features.Auth;
using Nightclash.Shared.Models;
using Npgsql;

namespace Nightclash.Server.Features.Presence;

/// <summary>
/// Who is online and what they are doing, for the admin pages of the site. The public counts, without names, are in StatsEndpoints.
/// </summary>
public static class OnlineListEndpoints
{
    public static IEndpointRouteBuilder MapOnlineList(this IEndpointRouteBuilder app)
    {
        app.MapGet("/v1/players/online", GetOnlinePlayers).RequireRateLimiting(RateLimits.PerIp);
        return app;
    }

    /// <summary>
    /// Every player with a heartbeat in the same time the public counts use. Only for an admin.
    /// </summary>
    private static async Task<IResult> GetOnlinePlayers(HttpRequest request, NpgsqlDataSource db, IConfiguration config, CancellationToken ct)
    {
        const string OnlineSql = """
            SELECT players.steam_id, players.steam_personaname AS name, player_characters.character_name, player_presence.state,
                player_presence.mode, player_presence.team_size, players.mod_version, player_presence.heartbeat_at AS last_seen_at
            FROM player_presence
            JOIN players ON players.id = player_presence.player_id
            LEFT JOIN player_characters ON player_characters.id = player_presence.character_id
            WHERE player_presence.heartbeat_at > now() - make_interval(secs => @OnlineSeconds)
            ORDER BY players.id
            """;

        await using NpgsqlConnection conn = await db.OpenConnectionAsync(ct);
        IResult? refusal = SessionAuth.GetAdminRefusal(await SessionRepository.GetPlayer(conn, request, ct));
        if (refusal != null)
        {
            return refusal;
        }

        int onlineSeconds = config.GetValue("Presence:OnlineSeconds", 300);
        IEnumerable<OnlinePlayer> players = await conn.QueryAsync<OnlinePlayer>(new CommandDefinition(
            OnlineSql,
            new { OnlineSeconds = onlineSeconds },
            cancellationToken: ct));
        return Results.Ok(players);
    }
}
