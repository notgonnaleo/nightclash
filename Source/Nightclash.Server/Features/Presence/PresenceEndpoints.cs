using Dapper;
using Microsoft.AspNetCore.Mvc;
using Nightclash.Server.Enums;
using Nightclash.Server.Models;
using Npgsql;

namespace Nightclash.Server.Features.Presence;

public static class PresenceEndpoints
{
    // An individual SteamID64: universe 1, type 1, instance 1, account id 1 .. 2^32-1.
    const long SteamId64Min = 76561197960265729;
    const long SteamId64Max = 76561202255233023;
    const int ModVersionMaxLength = 32;
    const long BodyMaxBytes = 2048; // CLOUD.md §9

    const string UpsertSql = """
        INSERT INTO players (steam_id, mod_version, state, heartbeat_at)
        VALUES (@SteamId, @ModVersion, @State, now())
        ON CONFLICT (steam_id) DO UPDATE SET
            mod_version  = COALESCE(EXCLUDED.mod_version, players.mod_version),
            state        = EXCLUDED.state,
            heartbeat_at = now(),
            last_seen_at = now()
        """;

    public static IEndpointRouteBuilder MapPresence(this IEndpointRouteBuilder app)
    {
        app.MapPost("/v1/presence", PostPresence)
            .RequireRateLimiting(RateLimits.PerIp)
            .WithMetadata(new RequestSizeLimitAttribute(BodyMaxBytes)); // bigger body: 413
        return app;
    }

    static async Task<IResult> PostPresence(
        PresenceRequest body, NpgsqlDataSource db, IConfiguration config, CancellationToken ct)
    {
        if (body.Schema != 1)
            return Results.BadRequest(new { error = "unsupported schema" });
        if (body.SteamId < SteamId64Min || body.SteamId > SteamId64Max)
            return Results.BadRequest(new { error = "bad steam_id" });
        if (!PresenceStates.TryParse(body.State, out var state))
            return Results.BadRequest(new { error = "bad state" });
        if (body.ModVersion is { Length: > ModVersionMaxLength })
            return Results.BadRequest(new { error = "bad mod_version" });

        await using var conn = await db.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            UpsertSql,
            new { body.SteamId, body.ModVersion, State = (short)state },
            cancellationToken: ct));

        var nextS = config.GetValue("Presence:NextSeconds", 120);
        return Results.Ok(new PresenceResponse(nextS));
    }
}
