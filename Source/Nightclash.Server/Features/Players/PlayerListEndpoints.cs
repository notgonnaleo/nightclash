using Nightclash.Server.Features.Auth;
using Nightclash.Shared.Models;
using Npgsql;

namespace Nightclash.Server.Features.Players;

/// <summary>
/// The list of players, for the admin pages of the site.
/// </summary>
public static class PlayerListEndpoints
{
    public static IEndpointRouteBuilder MapPlayerList(this IEndpointRouteBuilder app)
    {
        app.MapGet("/v1/players", GetPlayers).RequireRateLimiting(RateLimits.PerIp);
        return app;
    }

    /// <summary>
    /// One page of the players; the first page is 1. Only for an admin.
    /// </summary>
    private static async Task<IResult> GetPlayers(HttpRequest request, NpgsqlDataSource db, CancellationToken ct, int page = 1)
    {
        const int PageSize = 25;
        const int LastPage = 1_000_000;

        await using NpgsqlConnection conn = await db.OpenConnectionAsync(ct);
        PlayerAccount? account = await SessionRepository.GetPlayer(conn, request, ct);
        if (account == null)
        {
            return Results.Unauthorized();
        }
        if (!account.IsAdmin)
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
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
}
