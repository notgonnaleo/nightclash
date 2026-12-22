using Dapper;
using Nightclash.Shared.Models;
using Npgsql;

namespace Nightclash.Server.Features.Stats;

public static class StatsEndpoints
{
    // Online = a heartbeat within the window (CLOUD.md §9: 5 minutes, 2.5 heartbeat intervals). One query grouped by state, mode
    // and team size (null = none or not known: the menu, the Rust mod); the totals are sums of these groups, so they always agree.
    const string BreakdownSql = """
        SELECT state, mode, team_size, count(*)
        FROM player_presence
        WHERE heartbeat_at > now() - make_interval(secs => @OnlineSeconds)
        GROUP BY state, mode, team_size
        ORDER BY state, mode, team_size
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
        var rows = (await conn.QueryAsync<(short? State, short? Mode, short? TeamSize, long Count)>(
            new CommandDefinition(BreakdownSql, new { OnlineSeconds = onlineSeconds }, cancellationToken: ct)))
            .Select(r => new StatsGroup
            {
                State = (PresenceState?)r.State,
                Mode = (MatchMode?)r.Mode,
                TeamSize = r.TeamSize,
                Count = r.Count,
            })
            .ToList();

        long Sum(PresenceState state) => rows.Where(r => r.State == state).Sum(r => r.Count);
        return new StatsResponse
        {
            Online = rows.Sum(r => r.Count),
            Menu = Sum(PresenceState.Menu),
            Searching = Sum(PresenceState.Searching),
            InRoom = Sum(PresenceState.InRoom),
            InMatch = Sum(PresenceState.InMatch),
            Bots = Sum(PresenceState.Bots),
            Breakdown = rows,
            At = DateTimeOffset.UtcNow,
        };
    }
}
