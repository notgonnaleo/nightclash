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

    // The player's row: a name or version left out keeps the stored one.
    const string PlayerSql = """
        INSERT INTO players (steam_id, steam_personaname, mod_version)
        VALUES (@SteamId, @SteamPersonaName, @ModVersion)
        ON CONFLICT (steam_id) DO UPDATE SET
            steam_personaname = COALESCE(EXCLUDED.steam_personaname, players.steam_personaname),
            mod_version = COALESCE(EXCLUDED.mod_version, players.mod_version)
        RETURNING id
        """;

    // The character in that save slot with that name. A new name in a slot is a new character (the old one was deleted).
    const string SeenCharacterSql = """
        UPDATE player_characters SET last_seen_at = now()
        WHERE id = (
            SELECT id FROM player_characters
            WHERE player_id = @PlayerId AND save_slot = @SaveSlot AND character_name = @CharacterName
            ORDER BY id DESC
            LIMIT 1)
        RETURNING id
        """;

    const string NewCharacterSql = """
        INSERT INTO player_characters (player_id, character_name, save_slot)
        VALUES (@PlayerId, @CharacterName, @SaveSlot)
        RETURNING id
        """;

    // One row per player, always the newest heartbeat (null = none, so an old character or mode never stays behind).
    const string PresenceSql = """
        INSERT INTO player_presence (player_id, character_id, state, mode, team_size, heartbeat_at)
        VALUES (@PlayerId, @CharacterId, @State, @Mode, @TeamSize, now())
        ON CONFLICT (player_id) DO UPDATE SET
            character_id = EXCLUDED.character_id,
            state = EXCLUDED.state,
            mode = EXCLUDED.mode,
            team_size = EXCLUDED.team_size,
            heartbeat_at = now()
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
        // An unknown state or mode text never gets here: reading the JSON fails first (400).
        if (body.SteamId < SteamId64Min || body.SteamId > SteamId64Max)
            return Results.BadRequest(new { error = "bad steam_id" });

        if (!Enum.IsDefined(body.State))
            return Results.BadRequest(new { error = "bad state" });

        if (body.ModVersion is { Length: > ModVersionMaxLength })
            return Results.BadRequest(new { error = "bad mod_version" });

        if (body.SaveSlot != null && (body.SaveSlot < 0 || body.SaveSlot > 9))
        {
            return Results.BadRequest(new { error = "bad save_slot" });
        }

        if (body.CharacterName != null && (body.CharacterName.Length == 0 || body.CharacterName.Length > NameMaxLength))
        {
            return Results.BadRequest(new { error = "bad character_name" });
        }

        if (body.TeamSize is not (null or (>= 1 and <= 3)))
            return Results.BadRequest(new { error = "bad team_size" });

        // The menu has no mode, and a team size means nothing without one.
        MatchMode? mode = body.State == PresenceState.Menu ? null : body.Mode;
        int? teamSize = mode is null ? null : body.TeamSize;

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var transaction = await conn.BeginTransactionAsync(ct);

        long playerId = await conn.ExecuteScalarAsync<long>(new CommandDefinition(
            PlayerSql,
            new { body.SteamId, SteamPersonaName = body.GameName, body.ModVersion },
            transaction,
            cancellationToken: ct));

        long? characterId = null;
        if (body.SaveSlot != null && body.CharacterName != null)
        {
            var character = new { PlayerId = playerId, SaveSlot = (short)body.SaveSlot.Value, body.CharacterName };
            characterId = await conn.ExecuteScalarAsync<long?>(new CommandDefinition(SeenCharacterSql, character, transaction, cancellationToken: ct));
            if (characterId == null)
            {
                characterId = await conn.ExecuteScalarAsync<long>(new CommandDefinition(NewCharacterSql, character, transaction, cancellationToken: ct));
            }
        }

        await conn.ExecuteAsync(new CommandDefinition(
            PresenceSql,
            new { PlayerId = playerId, CharacterId = characterId, State = (short)body.State, Mode = (short?)mode, TeamSize = (short?)teamSize },
            transaction,
            cancellationToken: ct));

        await transaction.CommitAsync(ct);

        var nextS = config.GetValue("Presence:NextSeconds", 120);
        return Results.Ok(new PresenceResponse { NextS = nextS });
    }
}
