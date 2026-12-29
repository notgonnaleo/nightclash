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
    /// A player as the admin pages show them, for the list and for one player.
    /// </summary>
    private const string PlayerItemSql = """
        SELECT players.steam_id, players.steam_personaname AS name, players.mod_version, players.has_beta_access, players.is_admin,
            players.created_at, player_presence.heartbeat_at AS last_online_at
        FROM players
        LEFT JOIN player_presence ON player_presence.player_id = players.id
        """;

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
        const string PlayersSql = PlayerItemSql + """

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
    /// One player, or null when we never saw them.
    /// </summary>
    public static Task<PlayerListItem?> GetPlayer(IDbConnection conn, long steamId, CancellationToken ct)
    {
        const string PlayerSql = PlayerItemSql + " WHERE players.steam_id = @SteamId";

        return conn.QuerySingleOrDefaultAsync<PlayerListItem>(new CommandDefinition(PlayerSql, new { SteamId = steamId }, cancellationToken: ct));
    }

    /// <summary>
    /// Changes what the player may do. False when we never saw them.
    /// </summary>
    public static async Task<bool> UpdateAccess(IDbConnection conn, long steamId, bool hasBetaAccess, bool isAdmin, CancellationToken ct)
    {
        const string AccessSql = "UPDATE players SET has_beta_access = @HasBetaAccess, is_admin = @IsAdmin WHERE steam_id = @SteamId";

        int changed = await conn.ExecuteAsync(new CommandDefinition(
            AccessSql,
            new { SteamId = steamId, HasBetaAccess = hasBetaAccess, IsAdmin = isAdmin },
            cancellationToken: ct));
        return changed > 0;
    }

    /// <summary>
    /// The players whose Steam name we do not know.
    /// </summary>
    public static async Task<List<long>> GetSteamIdsWithoutName(IDbConnection conn, CancellationToken ct)
    {
        const string SteamIdsSql = "SELECT steam_id FROM players WHERE steam_personaname IS NULL ORDER BY id DESC";

        IEnumerable<long> steamIds = await conn.QueryAsync<long>(new CommandDefinition(SteamIdsSql, cancellationToken: ct));
        return steamIds.ToList();
    }

    /// <summary>
    /// Saves the names, by SteamID64. A name the mod sent in the meantime stays.
    /// </summary>
    public static Task UpdateMissingNames(IDbConnection conn, Dictionary<long, string> names, CancellationToken ct)
    {
        const string NamesSql = """
            UPDATE players SET steam_personaname = found.name
            FROM unnest(@SteamIds, @Names) AS found (steam_id, name)
            WHERE players.steam_id = found.steam_id AND players.steam_personaname IS NULL
            """;

        return conn.ExecuteAsync(new CommandDefinition(
            NamesSql,
            new { SteamIds = names.Keys.ToArray(), Names = names.Values.ToArray() },
            cancellationToken: ct));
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
