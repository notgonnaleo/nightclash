using Dapper;
using Nightclash.Server.Enums;
using Nightclash.Server.Models;
using Npgsql;

namespace Nightclash.Server.Features.Stats;

public static class StatsEndpoints
{
    // Online = a heartbeat within the window (CLOUD.md §9: 5 minutes, 2.5 heartbeat intervals).
    const string CountSql = """
        SELECT count(*),
               count(*) FILTER (WHERE state = @Menu),
               count(*) FILTER (WHERE state = @Searching),
               count(*) FILTER (WHERE state = @InMatch),
               count(*) FILTER (WHERE state = @Bots)
        FROM players
        WHERE heartbeat_at > now() - make_interval(secs => @OnlineSeconds)
        """;

    public static IEndpointRouteBuilder MapStats(this IEndpointRouteBuilder app)
    {
        app.MapGet("/v1/stats", GetStats)
            .RequireRateLimiting(RateLimits.PerIp)
            .CacheOutput(p => p.Expire(TimeSpan.FromSeconds(30)));
        return app;
    }

    static async Task<StatsResponse> GetStats(NpgsqlDataSource db, IConfiguration config, CancellationToken ct)
    {
        var onlineSeconds = config.GetValue("Presence:OnlineSeconds", 300);

        await using var conn = await db.OpenConnectionAsync(ct);
        var (online, menu, searching, inMatch, bots) = await conn.QuerySingleAsync<(long, long, long, long, long)>(
            new CommandDefinition(
                CountSql,
                new
                {
                    Menu = (short)PresenceState.Menu,
                    Searching = (short)PresenceState.Searching,
                    InMatch = (short)PresenceState.InMatch,
                    Bots = (short)PresenceState.Bots,
                    OnlineSeconds = onlineSeconds,
                },
                cancellationToken: ct));

        return new StatsResponse(online, menu, searching, inMatch, bots, DateTimeOffset.UtcNow);
    }
}
