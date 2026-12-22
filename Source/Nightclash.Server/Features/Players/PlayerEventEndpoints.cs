using System.Text.Json;
using Dapper;
using Microsoft.AspNetCore.Mvc;
using Nightclash.Shared;
using Nightclash.Shared.Models;
using Npgsql;

namespace Nightclash.Server.Features.Players;

/// <summary>
/// What players do outside a match (POST /v1/events) and the backup of their saved loadouts (POST /v1/loadouts).
/// </summary>
public static class PlayerEventEndpoints
{
    public static IEndpointRouteBuilder MapPlayerEvents(this IEndpointRouteBuilder app)
    {
        const long EventsBodyMaxBytes = 16384;
        const long LoadoutsBodyMaxBytes = 65536;

        app.MapPost("/v1/events", PostEvents)
            .RequireRateLimiting(RateLimits.PerIp)
            .WithMetadata(new RequestSizeLimitAttribute(EventsBodyMaxBytes));
        app.MapPost("/v1/loadouts", PostLoadouts)
            .RequireRateLimiting(RateLimits.PerIp)
            .WithMetadata(new RequestSizeLimitAttribute(LoadoutsBodyMaxBytes));
        return app;
    }

    private static async Task<IResult> PostEvents(PlayerEventsRequest body, NpgsqlDataSource db, CancellationToken ct)
    {
        const int EventsMax = 50;
        const int PartySizeMax = 3;
        const int WaitSecondsMax = 86400;
        const int SlotMax = 10;
        const int SaveSlotMax = 9;
        const int CharacterNameMaxLength = 64;

        const string EventSql = """
            INSERT INTO character_events (character_id, type, data, occurred_at)
            VALUES (@CharacterId, @Type, @Data::jsonb, @OccurredAt)
            """;

        string? bad = WhyBadPlayer(body.SteamId, body.GameName, body.ModVersion);
        if (bad != null)
        {
            return Results.BadRequest(new { error = bad });
        }

        if (body.Events.Count == 0 || body.Events.Count > EventsMax)
        {
            return Results.BadRequest(new { error = "bad events count" });
        }

        foreach (PlayerEvent playerEvent in body.Events)
        {
            if (!Enum.IsDefined(playerEvent.Type))
            {
                return Results.BadRequest(new { error = "bad events.type" });
            }

            if (playerEvent.SaveSlot < 0 || playerEvent.SaveSlot > SaveSlotMax)
            {
                return Results.BadRequest(new { error = "bad events.save_slot" });
            }

            if (playerEvent.CharacterName.Length == 0 || playerEvent.CharacterName.Length > CharacterNameMaxLength)
            {
                return Results.BadRequest(new { error = "bad events.character_name" });
            }

            if (playerEvent.Mode != null && (playerEvent.Mode == MatchMode.None || !Enum.IsDefined(playerEvent.Mode.Value)))
            {
                return Results.BadRequest(new { error = "bad events.mode" });
            }

            if (playerEvent.TeamSize != null && (playerEvent.TeamSize < 1 || playerEvent.TeamSize > 3))
            {
                return Results.BadRequest(new { error = "bad events.team_size" });
            }

            if (playerEvent.PartySize != null && (playerEvent.PartySize < 1 || playerEvent.PartySize > PartySizeMax))
            {
                return Results.BadRequest(new { error = "bad events.party_size" });
            }

            if (playerEvent.WaitSeconds != null && (playerEvent.WaitSeconds < 0 || playerEvent.WaitSeconds > WaitSecondsMax))
            {
                return Results.BadRequest(new { error = "bad events.wait_seconds" });
            }

            if (playerEvent.Slot != null && (playerEvent.Slot < 1 || playerEvent.Slot > SlotMax))
            {
                return Results.BadRequest(new { error = "bad events.slot" });
            }
        }

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var transaction = await conn.BeginTransactionAsync(ct);

        long playerId = await PlayerRepository.UpdatePlayer(conn, transaction, body.SteamId, body.GameName, body.ModVersion, ct);
        foreach (PlayerEvent playerEvent in body.Events)
        {
            long characterId = await PlayerRepository.UpdateCharacter(conn, transaction, playerId, playerEvent.SaveSlot, playerEvent.CharacterName, ct);
            var data = new PlayerEventData
            {
                Mode = playerEvent.Mode,
                TeamSize = playerEvent.TeamSize,
                PartySize = playerEvent.PartySize,
                Public = playerEvent.Public,
                WaitSeconds = playerEvent.WaitSeconds,
                Slot = playerEvent.Slot,
            };
            string json = JsonSerializer.Serialize(data);

            await conn.ExecuteAsync(new CommandDefinition(
                EventSql,
                new
                {
                    CharacterId = characterId,
                    Type = (short)playerEvent.Type,
                    Data = json == "{}" ? null : json,
                    OccurredAt = playerEvent.OccurredAt.ToUniversalTime(),
                },
                transaction,
                cancellationToken: ct));
        }

        await transaction.CommitAsync(ct);
        return Results.Ok();
    }

    private static async Task<IResult> PostLoadouts(LoadoutsRequest body, NpgsqlDataSource db, CancellationToken ct)
    {
        const int SlotMax = 10;

        const string DeleteSql = "DELETE FROM player_loadouts WHERE player_id = @PlayerId";

        const string LoadoutSql = """
            INSERT INTO player_loadouts (player_id, slot, name, loadout)
            VALUES (@PlayerId, @Slot, @Name, @Loadout::jsonb)
            """;

        string? bad = WhyBadPlayer(body.SteamId, body.GameName, body.ModVersion);
        if (bad != null)
        {
            return Results.BadRequest(new { error = bad });
        }

        if (body.Slots.Count > SlotMax)
        {
            return Results.BadRequest(new { error = "too many slots" });
        }

        if (body.Slots.Select(slot => slot.Slot).Distinct().Count() != body.Slots.Count)
        {
            return Results.BadRequest(new { error = "a slot is sent twice" });
        }

        foreach (LoadoutSlot slot in body.Slots)
        {
            if (slot.Slot < 1 || slot.Slot > SlotMax)
            {
                return Results.BadRequest(new { error = "bad slots.slot" });
            }

            if (slot.Name != null && slot.Name.Length > LoadoutMenuText.MaxNameLength)
            {
                return Results.BadRequest(new { error = "bad slots.name" });
            }

            if (slot.Loadout.ValueKind != JsonValueKind.Object)
            {
                return Results.BadRequest(new { error = "bad slots.loadout" });
            }
        }

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var transaction = await conn.BeginTransactionAsync(ct);

        // The slots sent replace every slot stored: a slot the player emptied goes too.
        long playerId = await PlayerRepository.UpdatePlayer(conn, transaction, body.SteamId, body.GameName, body.ModVersion, ct);
        await conn.ExecuteAsync(new CommandDefinition(DeleteSql, new { PlayerId = playerId }, transaction, cancellationToken: ct));
        foreach (LoadoutSlot slot in body.Slots)
        {
            await conn.ExecuteAsync(new CommandDefinition(
                LoadoutSql,
                new
                {
                    PlayerId = playerId,
                    Slot = (short)slot.Slot,
                    slot.Name,
                    Loadout = slot.Loadout.GetRawText(),
                },
                transaction,
                cancellationToken: ct));
        }

        await transaction.CommitAsync(ct);
        return Results.Ok();
    }

    /// <summary>
    /// Why the player fields are not acceptable, null when they are.
    /// </summary>
    private static string? WhyBadPlayer(long steamId, string? gameName, string? modVersion)
    {
        const int ModVersionMaxLength = 32;
        const int NameMaxLength = 64;
        // An individual SteamID64: universe 1, type 1, instance 1, account id 1 .. 2^32-1.
        const long SteamId64Min = 76561197960265729;
        const long SteamId64Max = 76561202255233023;

        if (steamId < SteamId64Min || steamId > SteamId64Max)
        {
            return "bad steam_id";
        }

        if (gameName != null && gameName.Length > NameMaxLength)
        {
            return "bad game_name";
        }

        if (modVersion != null && modVersion.Length > ModVersionMaxLength)
        {
            return "bad mod_version";
        }
        return null;
    }
}
