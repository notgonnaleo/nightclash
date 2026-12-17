using Dapper;
using Microsoft.AspNetCore.Mvc;
using Nightclash.Shared.Models;
using Npgsql;

namespace Nightclash.Server.Features.Presence;

public static class PresenceEndpoints
{
    // An individual SteamID64: universe 1, type 1, instance 1, account id 1 .. 2^32-1.
    const long SteamId64Min = 76561197960265729;
    const long SteamId64Max = 76561202255233023;
    const int ModVersionMaxLength = 32;
    const int NameMaxLength = 64; // Steam allows 32 characters; room for odd encodings
    const long BodyMaxBytes = 2048; // CLOUD.md §9

    // A heartbeat is one upsert of the player's row: no row per heartbeat. A name or version left out keeps the stored one; the
    // state, mode and team size are always the newest (null = none, so an old mode never stays behind).
    const string UpsertSql = """
        INSERT INTO players (steam_id, name, mod_version, state, mode, team_size, heartbeat_at)
        VALUES (@SteamId, @Name, @ModVersion, @State, @Mode, @TeamSize, now())
        ON CONFLICT (steam_id) DO UPDATE SET
            name         = COALESCE(EXCLUDED.name, players.name),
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
        // Schema 1: the Rust mod (v0.4.x), state only. Schema 2: the C# mod, with name, mode and team size.
        // An unknown state or mode text never gets here: reading the JSON fails first (400).
        if (body.Schema is not (1 or 2))
            return Results.BadRequest(new { error = "unsupported schema" });
        if (body.SteamId < SteamId64Min || body.SteamId > SteamId64Max)
            return Results.BadRequest(new { error = "bad steam_id" });
        if (!Enum.IsDefined(body.State))
            return Results.BadRequest(new { error = "bad state" });
        if (body.ModVersion is { Length: > ModVersionMaxLength })
            return Results.BadRequest(new { error = "bad mod_version" });
        string? name = string.IsNullOrWhiteSpace(body.Name) ? null : body.Name.Trim();
        if (name is { Length: > NameMaxLength } || (name is not null && name.Any(char.IsControl)))
            return Results.BadRequest(new { error = "bad name" });
        if (body.TeamSize is not (null or (>= 1 and <= 3)))
            return Results.BadRequest(new { error = "bad team_size" });

        // The menu has no mode, and a team size means nothing without one.
        GameMode? mode = body.State == PresenceState.Menu ? null : body.Mode;
        int? teamSize = mode is null ? null : body.TeamSize;

        await using var conn = await db.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            UpsertSql,
            new { body.SteamId, Name = name, body.ModVersion, State = (short)body.State, Mode = (short?)mode, TeamSize = (short?)teamSize },
            cancellationToken: ct));

        var nextS = config.GetValue("Presence:NextSeconds", 120);
        return Results.Ok(new PresenceResponse { NextS = nextS });
    }
}
