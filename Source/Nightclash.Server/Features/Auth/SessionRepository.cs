using System.Data;
using System.Security.Cryptography;
using System.Text;
using Dapper;
using Nightclash.Shared.Models;

namespace Nightclash.Server.Features.Auth;

/// <summary>
/// The players' sessions: who a request comes from. The database keeps only the hash of each token, so a copy of it signs nobody in.
/// </summary>
public static class SessionRepository
{
    /// <summary>
    /// The cookie that holds the token in a browser. The launcher sends its token in the Authorization header instead.
    /// </summary>
    public const string CookieName = "nightclash_session";

    /// <summary>
    /// Makes a session for the player and returns its token. Sessions that ran out are removed.
    /// </summary>
    public static async Task<string> AddSession(IDbConnection conn, IDbTransaction transaction, long playerId, int sessionDays, CancellationToken ct)
    {
        const int TokenBytes = 32;

        const string AddSql = """
            DELETE FROM player_sessions WHERE expires_at < now();
            INSERT INTO player_sessions (player_id, token_sha256, expires_at)
            VALUES (@PlayerId, @TokenSha256, now() + make_interval(days => @SessionDays))
            """;

        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(TokenBytes));
        await conn.ExecuteAsync(new CommandDefinition(
            AddSql,
            new { PlayerId = playerId, TokenSha256 = GetTokenHash(token), SessionDays = sessionDays },
            transaction,
            cancellationToken: ct));
        return token;
    }

    /// <summary>
    /// The player who sent the request, or null when it has no token or one that is not good any more.
    /// </summary>
    public static async Task<PlayerAccount?> GetPlayer(IDbConnection conn, HttpRequest request, CancellationToken ct)
    {
        const string PlayerSql = """
            SELECT players.steam_id, players.steam_personaname AS name, players.has_beta_access, players.is_admin
            FROM player_sessions
            JOIN players ON players.id = player_sessions.player_id
            WHERE player_sessions.token_sha256 = @TokenSha256 AND player_sessions.expires_at > now()
            """;

        string? token = GetToken(request);
        if (token == null)
        {
            return null;
        }
        return await conn.QuerySingleOrDefaultAsync<PlayerAccount>(new CommandDefinition(
            PlayerSql,
            new { TokenSha256 = GetTokenHash(token) },
            cancellationToken: ct));
    }

    /// <summary>
    /// Ends the session the request was sent with.
    /// </summary>
    public static async Task DeleteSession(IDbConnection conn, HttpRequest request, CancellationToken ct)
    {
        const string DeleteSql = "DELETE FROM player_sessions WHERE token_sha256 = @TokenSha256";

        string? token = GetToken(request);
        if (token != null)
        {
            await conn.ExecuteAsync(new CommandDefinition(DeleteSql, new { TokenSha256 = GetTokenHash(token) }, cancellationToken: ct));
        }
    }

    private static string? GetToken(HttpRequest request)
    {
        const string Scheme = "Bearer ";

        string header = request.Headers.Authorization.ToString();
        if (header.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return header[Scheme.Length..].Trim();
        }
        return request.Cookies[CookieName];
    }

    private static string GetTokenHash(string token)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }
}
