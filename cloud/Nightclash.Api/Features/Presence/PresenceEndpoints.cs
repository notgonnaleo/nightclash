using Dapper;
using Microsoft.AspNetCore.Mvc;
using Nightclash.Api.Enums;
using Nightclash.Api.Models;
using Npgsql;

namespace Nightclash.Api.Features.Presence;

public static class PresenceEndpoints
{
    // An individual SteamID64: universe 1, type 1, instance 1, account id 1 .. 2^32-1.
    const long SteamId64Min = 76561197960265729;
    const long SteamId64Max = 76561202255233023;
    const int ModVersionMaxLength = 32;
    const long BodyMaxBytes = 2048; // CLOUD.md §9

    const string UpsertSql = """
        INSERT INTO players (steam_id, mod_version, state, mode, team_size, heartbeat_at)
        VALUES (@SteamId, @ModVersion, @State, @Mode, @TeamSize, now())
        ON CONFLICT (steam_id) DO UPDATE SET
            mod_version  = COALESCE(EXCLUDED.mod_version, players.mod_version),
            state        = EXCLUDED.state,
            mode         = EXCLUDED.mode,
            team_size    = EXCLUDED.team_size,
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
        if (body.Schema is not (1 or 2))
            return Results.BadRequest(new { error = "unsupported schema" });
        if (body.SteamId < SteamId64Min || body.SteamId > SteamId64Max)
            return Results.BadRequest(new { error = "bad steam_id" });
        if (!PresenceStates.TryParse(body.State, out var state))
            return Results.BadRequest(new { error = "bad state" });
        if (body.ModVersion is { Length: > ModVersionMaxLength })
            return Results.BadRequest(new { error = "bad mod_version" });
        // CLOUD-6: mode and team size beside the state (schema 2); a schema 1 body has neither, stored as unknown (null).
        short? mode = null;
        if (body.Mode is not null)
        {
            if (!GameModes.TryParse(body.Mode, out var m))
                return Results.BadRequest(new { error = "bad mode" });
            mode = (short)m;
        }
        if (body.TeamSize is not (null or (>= 1 and <= 3)))
            return Results.BadRequest(new { error = "bad team_size" });
        // The menu has no mode: never keep one from an earlier state.
        if (state == PresenceState.Menu)
            mode = null;
        short? teamSize = mode is null ? null : (short?)body.TeamSize;

        await using var conn = await db.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            UpsertSql,
            new { body.SteamId, body.ModVersion, State = (short)state, Mode = mode, TeamSize = teamSize },
            cancellationToken: ct));

        var nextS = config.GetValue("Presence:NextSeconds", 120);
        return Results.Ok(new PresenceResponse(nextS));
    }
}
