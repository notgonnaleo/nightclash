using System.Data.Common;
using Microsoft.AspNetCore.Mvc;
using Nightclash.Server.Features.Players;
using Nightclash.Server.Services;
using Nightclash.Shared.Models;
using Npgsql;

namespace Nightclash.Server.Features.Auth;

/// <summary>
/// Signing in with Steam (CLOUD.md §6): Steam's answer goes in, our own token comes out.
/// </summary>
public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuth(this IEndpointRouteBuilder app)
    {
        const long BodyMaxBytes = 16 * 1024;

        app.MapPost("/v1/auth/steam", PostSteamSignIn)
            .RequireRateLimiting(RateLimits.PerIp)
            .WithMetadata(new RequestSizeLimitAttribute(BodyMaxBytes));
        app.MapGet("/v1/auth/me", GetMe).RequireRateLimiting(RateLimits.PerIp);
        app.MapPatch("/v1/auth/me", PatchModVersion)
            .RequireRateLimiting(RateLimits.PerIp)
            .WithMetadata(new RequestSizeLimitAttribute(BodyMaxBytes));
        app.MapDelete("/v1/auth/me", DeleteSession).RequireRateLimiting(RateLimits.PerIp);
        return app;
    }

    /// <summary>
    /// The launcher gets its token in the answer and keeps it. The site gets it in a cookie that no script can read and that only our own
    /// site can send.
    /// </summary>
    private static async Task<IResult> PostSteamSignIn(SteamSignInRequest body, HttpResponse response, NpgsqlDataSource db, IConfiguration config,
        CancellationToken ct)
    {
        const int LauncherSessionDays = 90;
        const int SiteSessionDays = 7;

        string siteUrl = config["Web:Url"]!;
        bool isFromSite = SteamSignInService.IsFromSite(body.Answer, siteUrl);

        long? steamId;
        try
        {
            steamId = await SteamSignInService.GetSteamId(body.Answer, siteUrl, ct);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            return Results.Json(new { error = "Steam did not answer" }, statusCode: StatusCodes.Status502BadGateway);
        }
        if (steamId == null)
        {
            return Results.Json(new { error = "Steam did not confirm this sign-in" }, statusCode: StatusCodes.Status401Unauthorized);
        }

        await using NpgsqlConnection conn = await db.OpenConnectionAsync(ct);
        await using DbTransaction transaction = await conn.BeginTransactionAsync(ct);
        long playerId = await PlayerRepository.UpdatePlayer(conn, transaction, steamId.Value, null, null, ct);
        string token = await SessionRepository.AddSession(conn, transaction, playerId, isFromSite ? SiteSessionDays : LauncherSessionDays, ct);
        PlayerAccount player = await PlayerRepository.GetAccount(conn, transaction, playerId, ct);
        await transaction.CommitAsync(ct);

        response.Headers.CacheControl = "no-store";
        if (isFromSite)
        {
            response.Cookies.Append(SessionRepository.CookieName, token, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                MaxAge = TimeSpan.FromDays(SiteSessionDays),
            });
            return Results.Ok(player);
        }
        return Results.Ok(new SignInResponse { Token = token, Player = player });
    }

    /// <summary>
    /// The signed-in player, or 401 when the token is not good any more.
    /// </summary>
    private static async Task<IResult> GetMe(HttpRequest request, NpgsqlDataSource db, CancellationToken ct)
    {
        await using NpgsqlConnection conn = await db.OpenConnectionAsync(ct);
        PlayerAccount? player = await SessionRepository.GetPlayer(conn, request, ct);
        return player != null ? Results.Ok(player) : Results.Unauthorized();
    }

    /// <summary>
    /// Saves the version of the mod the signed-in player has installed.
    /// </summary>
    private static async Task<IResult> PatchModVersion(ModVersionRequest body, HttpRequest request, NpgsqlDataSource db, CancellationToken ct)
    {
        const int ModVersionMaxLength = 32;

        if (body.ModVersion.Length == 0 || body.ModVersion.Length > ModVersionMaxLength)
        {
            return Results.BadRequest(new { error = "bad mod_version" });
        }

        await using NpgsqlConnection conn = await db.OpenConnectionAsync(ct);
        PlayerAccount? player = await SessionRepository.GetPlayer(conn, request, ct);
        if (player == null)
        {
            return Results.Unauthorized();
        }
        await using DbTransaction transaction = await conn.BeginTransactionAsync(ct);
        await PlayerRepository.UpdatePlayer(conn, transaction, player.SteamId, null, body.ModVersion, ct);
        await transaction.CommitAsync(ct);
        return Results.NoContent();
    }

    /// <summary>
    /// Signs out.
    /// </summary>
    private static async Task<IResult> DeleteSession(HttpRequest request, HttpResponse response, NpgsqlDataSource db, CancellationToken ct)
    {
        await using NpgsqlConnection conn = await db.OpenConnectionAsync(ct);
        await SessionRepository.DeleteSession(conn, request, ct);
        response.Cookies.Delete(SessionRepository.CookieName);
        return Results.NoContent();
    }
}
