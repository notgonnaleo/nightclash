using Dapper;
using Nightclash.Api.Enums;
using Nightclash.Api.Models;
using Npgsql;

namespace Nightclash.Api.Features.Stats;

public static class StatsEndpoints
{
    // Online = a heartbeat within the window (CLOUD.md §9: 5 minutes, 2.5 heartbeat intervals).
    // CLOUD-6: one query, grouped by state, mode and team size (null = unknown: the menu, mods before CLOUD-6); the totals are
    // summed from these groups, so the breakdown always adds up to them.
    const string BreakdownSql = """
        SELECT state, mode, team_size, count(*)
        FROM players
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
        var rows = await conn.QueryAsync<(short? State, short? Mode, short? TeamSize, long Count)>(
            new CommandDefinition(BreakdownSql, new { OnlineSeconds = onlineSeconds }, cancellationToken: ct));

        return Summarize(rows, DateTimeOffset.UtcNow);
    }

    /// <summary>The stats from the grouped rows: totals per state, and the groups as the mod's wire text.</summary>
    internal static StatsResponse Summarize(
        IEnumerable<(short? State, short? Mode, short? TeamSize, long Count)> rows, DateTimeOffset at)
    {
        var list = rows.ToList();
        long Sum(PresenceState s) => list.Where(r => r.State == (short)s).Sum(r => r.Count);

        var breakdown = list
            .Select(r => new StatsGroup(PresenceStates.ToWire(r.State), GameModes.ToWire(r.Mode), r.TeamSize, r.Count))
            .ToList();

        return new StatsResponse(
            Online: list.Sum(r => r.Count),
            Menu: Sum(PresenceState.Menu),
            Searching: Sum(PresenceState.Searching),
            InMatch: Sum(PresenceState.InMatch),
            Bots: Sum(PresenceState.Bots),
            Breakdown: breakdown,
            At: at);
    }
}
