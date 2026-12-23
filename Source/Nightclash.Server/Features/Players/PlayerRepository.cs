using System.Data;
using Dapper;
using Nightclash.Shared.Models;

namespace Nightclash.Server.Features.Players;

/// <summary>
/// The players and their characters, as every route that receives a player finds or makes them (same rules as the heartbeat).
/// </summary>
public static class PlayerRepository
{
    /// <summary>
    /// The player's id, made on the first call. A name or version left out keeps the stored one. So does "0.4.0": every mod up to v0.4.7
    /// says it is 0.4.0, and the launcher knows the real version.
    /// </summary>
    public static Task<long> UpdatePlayer(IDbConnection conn, IDbTransaction transaction, long steamId, string? steamPersonaName, string? modVersion, CancellationToken ct)
    {
        const string PlayerSql = """
            INSERT INTO players (steam_id, steam_personaname, mod_version)
            VALUES (@SteamId, @SteamPersonaName, @ModVersion)
            ON CONFLICT (steam_id) DO UPDATE SET
                steam_personaname = COALESCE(EXCLUDED.steam_personaname, players.steam_personaname),
                mod_version = COALESCE(NULLIF(EXCLUDED.mod_version, '0.4.0'), players.mod_version, EXCLUDED.mod_version)
            RETURNING id
            """;

        return conn.ExecuteScalarAsync<long>(new CommandDefinition(
            PlayerSql,
            new { SteamId = steamId, SteamPersonaName = steamPersonaName, ModVersion = modVersion },
            transaction,
            cancellationToken: ct));
    }

    /// <summary>
    /// The player as their own launcher sees them.
    /// </summary>
    public static Task<PlayerAccount> GetAccount(IDbConnection conn, IDbTransaction transaction, long playerId, CancellationToken ct)
    {
        const string AccountSql = "SELECT steam_id, steam_personaname AS name, has_beta_access, is_admin FROM players WHERE id = @PlayerId";

        return conn.QuerySingleAsync<PlayerAccount>(new CommandDefinition(AccountSql, new { PlayerId = playerId }, transaction, cancellationToken: ct));
    }

    /// <summary>
    /// One page of the players, the newest first.
    /// </summary>
    public static async Task<List<PlayerListItem>> GetPlayers(IDbConnection conn, int page, int pageSize, CancellationToken ct)
    {
        const string PlayersSql = """
            SELECT players.steam_id, players.steam_personaname AS name, players.mod_version, players.has_beta_access, players.created_at,
                player_presence.heartbeat_at AS last_online_at
            FROM players
            LEFT JOIN player_presence ON player_presence.player_id = players.id
            ORDER BY players.id DESC
            LIMIT @PageSize OFFSET @Skipped
            """;

        IEnumerable<PlayerListItem> players = await conn.QueryAsync<PlayerListItem>(new CommandDefinition(
            PlayersSql,
            new { PageSize = pageSize, Skipped = (page - 1) * pageSize },
            cancellationToken: ct));
        return players.ToList();
    }

    public static Task<long> GetPlayerCount(IDbConnection conn, CancellationToken ct)
    {
        const string CountSql = "SELECT count(*) FROM players";

        return conn.ExecuteScalarAsync<long>(new CommandDefinition(CountSql, cancellationToken: ct));
    }

    /// <summary>
    /// The character in that save slot with that name, made when it is new. A new name in a slot is a new character.
    /// </summary>
    public static async Task<long> UpdateCharacter(IDbConnection conn, IDbTransaction transaction, long playerId, int saveSlot, string characterName, CancellationToken ct)
    {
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

        var character = new { PlayerId = playerId, SaveSlot = (short)saveSlot, CharacterName = characterName };
        long? characterId = await conn.ExecuteScalarAsync<long?>(new CommandDefinition(SeenCharacterSql, character, transaction, cancellationToken: ct));
        if (characterId != null)
        {
            return characterId.Value;
        }
        return await conn.ExecuteScalarAsync<long>(new CommandDefinition(NewCharacterSql, character, transaction, cancellationToken: ct));
    }
}
