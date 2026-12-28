using Microsoft.AspNetCore.Mvc;
using Nightclash.Server.Features.Auth;
using Nightclash.Shared.Models;
using Npgsql;

namespace Nightclash.Server.Features.Players;

/// <summary>
/// The players, for the admin pages of the site. Every route is only for an admin.
/// </summary>
public static class PlayerListEndpoints
{
    public static IEndpointRouteBuilder MapPlayerList(this IEndpointRouteBuilder app)
    {
        const long BodyMaxBytes = 1024;

        app.MapGet("/v1/players", GetPlayers).RequireRateLimiting(RateLimits.PerIp);
        app.MapGet("/v1/players/{steamId:long}", GetPlayer).RequireRateLimiting(RateLimits.PerIp);
        app.MapPatch("/v1/players/{steamId:long}", PatchPlayer)
            .RequireRateLimiting(RateLimits.PerIp)
            .WithMetadata(new RequestSizeLimitAttribute(BodyMaxBytes));
        return app;
    }

    /// <summary>
    /// One page of the players; the first page is 1.
    /// </summary>
    private static async Task<IResult> GetPlayers(HttpRequest request, NpgsqlDataSource db, CancellationToken ct, int page = 1)
    {
        const int PageSize = 25;
        const int LastPage = 1_000_000;

        await using NpgsqlConnection conn = await db.OpenConnectionAsync(ct);
        PlayerAccount? account = await SessionRepository.GetPlayer(conn, request, ct);
        IResult? refusal = SessionAuth.GetAdminRefusal(account);
        if (refusal != null)
        {
            return refusal;
        }
        if (page < 1 || page > LastPage)
        {
            return Results.BadRequest(new { error = "bad page" });
        }

        return Results.Ok(new PlayerListResponse
        {
            Players = await PlayerRepository.GetPlayers(conn, page, PageSize, ct),
            Total = await PlayerRepository.GetPlayerCount(conn, ct),
            PageSize = PageSize,
        });
    }

    private static async Task<IResult> GetPlayer(long steamId, HttpRequest request, NpgsqlDataSource db, CancellationToken ct)
    {
        await using NpgsqlConnection conn = await db.OpenConnectionAsync(ct);
        PlayerAccount? account = await SessionRepository.GetPlayer(conn, request, ct);
        IResult? refusal = SessionAuth.GetAdminRefusal(account);
        if (refusal != null)
        {
            return refusal;
        }

        PlayerListItem? player = await PlayerRepository.GetPlayer(conn, steamId, ct);
        return player != null ? Results.Ok(player) : Results.NotFound();
    }

    /// <summary>
    /// Changes what a player may do. Admins cannot remove their own admin access: nobody could be left to give it back.
    /// </summary>
    private static async Task<IResult> PatchPlayer(long steamId, PlayerAccessRequest body, HttpRequest request, NpgsqlDataSource db,
        ILoggerFactory loggers, CancellationToken ct)
    {
        await using NpgsqlConnection conn = await db.OpenConnectionAsync(ct);
        PlayerAccount? account = await SessionRepository.GetPlayer(conn, request, ct);
        IResult? refusal = SessionAuth.GetAdminRefusal(account);
        if (refusal != null)
        {
            return refusal;
        }
        if (steamId == account!.SteamId && !body.IsAdmin)
        {
            return Results.BadRequest(new { error = "you cannot remove your own admin access" });
        }

        if (!await PlayerRepository.UpdateAccess(conn, steamId, body.HasBetaAccess, body.IsAdmin, ct))
        {
            return Results.NotFound();
        }
        loggers.CreateLogger(typeof(PlayerListEndpoints)).LogInformation(
            "Admin {Admin} changed player {Player}: beta access {HasBetaAccess}, admin {IsAdmin}",
            account.SteamId, steamId, body.HasBetaAccess, body.IsAdmin);
        return Results.NoContent();
    }
}
