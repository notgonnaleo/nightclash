using System.Text.Json;
using Dapper;
using Microsoft.AspNetCore.Mvc;
using Nightclash.Server.Features.Players;
using Nightclash.Shared.Models;
using Npgsql;

namespace Nightclash.Server.Features.Matches;

public static class MatchEndpoints
{
    public static IEndpointRouteBuilder MapMatches(this IEndpointRouteBuilder app)
    {
        const long BodyMaxBytes = 16384;

        app.MapPost("/v1/matches", PostMatch)
            .RequireRateLimiting(RateLimits.PerIp)
            .WithMetadata(new RequestSizeLimitAttribute(BodyMaxBytes));
        return app;
    }

    private static async Task<IResult> PostMatch(MatchRequest body, NpgsqlDataSource db, CancellationToken ct)
    {
        const int ModVersionMaxLength = 32;
        const int PlayerCountMax = 6;
        // An individual SteamID64: universe 1, type 1, instance 1, account id 1 .. 2^32-1.
        const long SteamId64Min = 76561197960265729;
        const long SteamId64Max = 76561202255233023;
        const int NameMaxLength = 64;
        const int CountMax = 999;
        const int CombatEventsMax = 100;
        const int RoundMax = 99;
        const int MatchEventsMax = 50;

        // Every game of the match sends it: the first one makes the row, the others widen started_at / ended_at.
        const string MatchSql = """
            INSERT INTO matches (match_guid, steam_lobby_id, mode, origin, team_size, player_count, mod_version, started_at, ended_at)
            VALUES (@MatchGuid, @SteamLobbyId, @Mode, @Origin, @TeamSize, @PlayerCount, @ModVersion, @StartedAt, @EndedAt)
            ON CONFLICT (match_guid) DO UPDATE SET
                started_at = LEAST(matches.started_at, EXCLUDED.started_at),
                ended_at = GREATEST(matches.ended_at, EXCLUDED.ended_at),
                mod_version = COALESCE(matches.mod_version, EXCLUDED.mod_version)
            RETURNING id
            """;

        // The same player and match again changes nothing.
        const string PlayerMatchSql = """
            INSERT INTO player_matches (match_id, player_id, character_id, team, party_leader_id, party_size, kills, deaths, rounds_won)
            VALUES (@MatchId, @PlayerId, @CharacterId, @Team, @PartyLeaderId, @PartySize, @Kills, @Deaths, @RoundsWon)
            ON CONFLICT (match_id, player_id) DO NOTHING
            """;

        // seq = the event's place in the player's list: the same match sent again changes nothing.
        const string CombatEventSql = """
            INSERT INTO combat_events (match_id, by_player_id, by_bot, player_id, seq, type, round, occurred_at)
            VALUES (@MatchId, @ByPlayerId, @ByBot, @PlayerId, @Seq, @Type, @Round, @OccurredAt)
            ON CONFLICT (match_id, player_id, seq) DO NOTHING
            """;

        // Every game of the match sends the same events: the first one to arrive is kept.
        const string MatchEventSql = """
            INSERT INTO match_events (match_id, type, round, player_id, data, occurred_at)
            VALUES (@MatchId, @Type, @Round, @PlayerId, @Data::jsonb, @OccurredAt)
            ON CONFLICT (match_id, type, round, player_id) DO NOTHING
            """;

        bool IsPlayerOrBot(long steamId)
        {
            return (steamId >= SteamId64Min && steamId <= SteamId64Max) || BotSteamId.IsBot(steamId);
        }

        if (body.MatchGuid == Guid.Empty)
        {
            return Results.BadRequest(new { error = "bad match_guid" });
        }

        if (body.SteamLobbyId <= 0)
        {
            return Results.BadRequest(new { error = "bad steam_lobby_id" });
        }

        if (body.Mode == MatchMode.None || !Enum.IsDefined(body.Mode))
        {
            return Results.BadRequest(new { error = "bad mode" });
        }

        if (!Enum.IsDefined(body.Origin))
        {
            return Results.BadRequest(new { error = "bad origin" });
        }

        // The queue plays up to trios. A custom room takes 6 players and a team always has a rival, so it goes up to 5.
        int teamSizeMax = body.Origin == MatchOrigin.Room ? 5 : 3;
        if (body.TeamSize < 1 || body.TeamSize > teamSizeMax)
        {
            return Results.BadRequest(new { error = "bad team_size" });
        }

        if (body.PlayerCount < 1 || body.PlayerCount > PlayerCountMax)
        {
            return Results.BadRequest(new { error = "bad player_count" });
        }

        if (body.ModVersion != null && body.ModVersion.Length > ModVersionMaxLength)
        {
            return Results.BadRequest(new { error = "bad mod_version" });
        }

        if (body.EndedAt < body.StartedAt)
        {
            return Results.BadRequest(new { error = "ended_at before started_at" });
        }

        MatchPlayer player = body.Player;
        if (player.SteamId < SteamId64Min || player.SteamId > SteamId64Max)
        {
            return Results.BadRequest(new { error = "bad player.steam_id" });
        }

        if (player.GameName != null && player.GameName.Length > NameMaxLength)
        {
            return Results.BadRequest(new { error = "bad player.game_name" });
        }

        if (player.SaveSlot != null && (player.SaveSlot < 0 || player.SaveSlot > 9))
        {
            return Results.BadRequest(new { error = "bad player.save_slot" });
        }

        if (player.CharacterName != null && (player.CharacterName.Length == 0 || player.CharacterName.Length > NameMaxLength))
        {
            return Results.BadRequest(new { error = "bad player.character_name" });
        }

        if (player.Team != null && (player.Team < 0 || player.Team >= PlayerCountMax))
        {
            return Results.BadRequest(new { error = "bad player.team" });
        }

        if (player.PartyLeaderSteamId != null && (player.PartyLeaderSteamId < SteamId64Min || player.PartyLeaderSteamId > SteamId64Max))
        {
            return Results.BadRequest(new { error = "bad player.party_leader_steam_id" });
        }

        if (player.PartySize != null && (player.PartySize < 1 || player.PartySize > PlayerCountMax))
        {
            return Results.BadRequest(new { error = "bad player.party_size" });
        }

        if ((player.PartyLeaderSteamId == null) != (player.PartySize == null))
        {
            return Results.BadRequest(new { error = "player.party_leader_steam_id and player.party_size go together" });
        }

        if (player.Kills < 0 || player.Kills > CountMax || player.Deaths < 0 || player.Deaths > CountMax)
        {
            return Results.BadRequest(new { error = "bad player.kills or player.deaths" });
        }

        if (player.RoundsWon != null && (player.RoundsWon < 0 || player.RoundsWon > CountMax))
        {
            return Results.BadRequest(new { error = "bad player.rounds_won" });
        }

        if (body.CombatEvents.Count > CombatEventsMax)
        {
            return Results.BadRequest(new { error = "too many combat_events" });
        }

        foreach (CombatEvent combatEvent in body.CombatEvents)
        {
            if (!Enum.IsDefined(combatEvent.Type))
            {
                return Results.BadRequest(new { error = "bad combat_events.type" });
            }

            if (combatEvent.BySteamId != null && !IsPlayerOrBot(combatEvent.BySteamId.Value))
            {
                return Results.BadRequest(new { error = "bad combat_events.by_steam_id" });
            }

            if (combatEvent.Round != null && (combatEvent.Round < 1 || combatEvent.Round > RoundMax))
            {
                return Results.BadRequest(new { error = "bad combat_events.round" });
            }
        }

        if (body.MatchEvents.Count > MatchEventsMax)
        {
            return Results.BadRequest(new { error = "too many match_events" });
        }

        foreach (MatchEvent matchEvent in body.MatchEvents)
        {
            if (!Enum.IsDefined(matchEvent.Type))
            {
                return Results.BadRequest(new { error = "bad match_events.type" });
            }

            if (matchEvent.Round != null && (matchEvent.Round < 1 || matchEvent.Round > RoundMax))
            {
                return Results.BadRequest(new { error = "bad match_events.round" });
            }

            if (matchEvent.SteamId != null && !IsPlayerOrBot(matchEvent.SteamId.Value))
            {
                return Results.BadRequest(new { error = "bad match_events.steam_id" });
            }

            if (matchEvent.WinnerSteamIds != null
                && (matchEvent.WinnerSteamIds.Count > PlayerCountMax || matchEvent.WinnerSteamIds.Any(id => !IsPlayerOrBot(id))))
            {
                return Results.BadRequest(new { error = "bad match_events.winner_steam_ids" });
            }
        }

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var transaction = await conn.BeginTransactionAsync(ct);

        long matchId = await conn.ExecuteScalarAsync<long>(new CommandDefinition(
            MatchSql,
            new
            {
                body.MatchGuid,
                body.SteamLobbyId,
                Mode = (short)body.Mode,
                Origin = (short)body.Origin,
                TeamSize = (short)body.TeamSize,
                PlayerCount = (short)body.PlayerCount,
                body.ModVersion,
                // Npgsql writes only UTC offsets to timestamptz.
                StartedAt = body.StartedAt.ToUniversalTime(),
                EndedAt = body.EndedAt.ToUniversalTime(),
            },
            transaction,
            cancellationToken: ct));

        long playerId = await PlayerRepository.UpdatePlayer(conn, transaction, player.SteamId, player.GameName, body.ModVersion, ct);

        long? characterId = null;
        if (player.SaveSlot != null && player.CharacterName != null)
        {
            characterId = await PlayerRepository.UpdateCharacter(conn, transaction, playerId, player.SaveSlot.Value, player.CharacterName, ct);
        }

        long? partyLeaderId = null;
        if (player.PartyLeaderSteamId != null)
        {
            partyLeaderId = await PlayerRepository.UpdatePlayer(conn, transaction, player.PartyLeaderSteamId.Value, null, null, ct);
        }

        await conn.ExecuteAsync(new CommandDefinition(
            PlayerMatchSql,
            new
            {
                MatchId = matchId,
                PlayerId = playerId,
                CharacterId = characterId,
                Team = (short?)player.Team,
                PartyLeaderId = partyLeaderId,
                PartySize = (short?)player.PartySize,
                Kills = (short)player.Kills,
                Deaths = (short)player.Deaths,
                RoundsWon = (short?)player.RoundsWon,
            },
            transaction,
            cancellationToken: ct));

        for (int seq = 0; seq < body.CombatEvents.Count; seq++)
        {
            CombatEvent combatEvent = body.CombatEvents[seq];
            long? byPlayerId = null;
            int? byBot = null;
            if (combatEvent.BySteamId != null && BotSteamId.IsBot(combatEvent.BySteamId.Value))
            {
                byBot = BotSteamId.GetNumber(combatEvent.BySteamId.Value);
            }
            else if (combatEvent.BySteamId != null)
            {
                byPlayerId = await PlayerRepository.UpdatePlayer(conn, transaction, combatEvent.BySteamId.Value, null, null, ct);
            }

            await conn.ExecuteAsync(new CommandDefinition(
                CombatEventSql,
                new
                {
                    MatchId = matchId,
                    ByPlayerId = byPlayerId,
                    ByBot = (short?)byBot,
                    PlayerId = playerId,
                    Seq = seq,
                    Type = (short)combatEvent.Type,
                    Round = (short?)combatEvent.Round,
                    OccurredAt = combatEvent.OccurredAt.ToUniversalTime(),
                },
                transaction,
                cancellationToken: ct));
        }

        foreach (MatchEvent matchEvent in body.MatchEvents)
        {
            // A bot is not a player: only its number is kept.
            long? eventPlayerId = null;
            int? eventBot = null;
            if (matchEvent.SteamId != null && BotSteamId.IsBot(matchEvent.SteamId.Value))
            {
                eventBot = BotSteamId.GetNumber(matchEvent.SteamId.Value);
            }
            else if (matchEvent.SteamId != null)
            {
                eventPlayerId = await PlayerRepository.UpdatePlayer(conn, transaction, matchEvent.SteamId.Value, null, null, ct);
            }

            string? data = null;
            if (matchEvent.WinnerSteamIds != null || matchEvent.Timed != null || eventBot != null)
            {
                data = JsonSerializer.Serialize(new MatchEventData { Winners = matchEvent.WinnerSteamIds, Timed = matchEvent.Timed, Bot = eventBot });
            }

            await conn.ExecuteAsync(new CommandDefinition(
                MatchEventSql,
                new
                {
                    MatchId = matchId,
                    Type = (short)matchEvent.Type,
                    Round = (short?)matchEvent.Round,
                    PlayerId = eventPlayerId,
                    Data = data,
                    OccurredAt = matchEvent.OccurredAt.ToUniversalTime(),
                },
                transaction,
                cancellationToken: ct));
        }

        await transaction.CommitAsync(ct);
        return Results.Ok();
    }
}
