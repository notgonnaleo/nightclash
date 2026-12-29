using Nightclash.Server.Features.Auth;
using Nightclash.Shared.Models;
using Npgsql;

namespace Nightclash.Server.Features.Matches;

/// <summary>
/// The finished matches, for the admin pages of the site. Every route is only for an admin.
/// </summary>
public static class MatchListEndpoints
{
    public static IEndpointRouteBuilder MapMatchList(this IEndpointRouteBuilder app)
    {
        app.MapGet("/v1/matches", GetMatches).RequireRateLimiting(RateLimits.PerIp);
        app.MapGet("/v1/matches/{matchId:long}", GetMatch).RequireRateLimiting(RateLimits.PerIp);
        return app;
    }

    /// <summary>
    /// One page of the matches; the first page is 1.
    /// </summary>
    private static async Task<IResult> GetMatches(HttpRequest request, NpgsqlDataSource db, CancellationToken ct, MatchMode? mode = null,
        string? search = null, int page = 1)
    {
        const int PageSize = 25;
        const int LastPage = 1_000_000;
        const int SearchMaxLength = 64;

        await using NpgsqlConnection conn = await db.OpenConnectionAsync(ct);
        IResult? refusal = SessionAuth.GetAdminRefusal(await SessionRepository.GetPlayer(conn, request, ct));
        if (refusal != null)
        {
            return refusal;
        }
        if (page < 1 || page > LastPage)
        {
            return Results.BadRequest(new { error = "bad page" });
        }
        if (search != null && search.Length > SearchMaxLength)
        {
            return Results.BadRequest(new { error = "bad search" });
        }

        string? searchText = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        return Results.Ok(new MatchListResponse
        {
            Matches = await MatchRepository.GetMatches(conn, mode, searchText, page, PageSize, ct),
            Total = await MatchRepository.GetMatchCount(conn, mode, searchText, ct),
            PageSize = PageSize,
        });
    }

    /// <summary>
    /// One match with its players and what happened in it.
    /// </summary>
    private static async Task<IResult> GetMatch(long matchId, HttpRequest request, NpgsqlDataSource db, CancellationToken ct)
    {
        await using NpgsqlConnection conn = await db.OpenConnectionAsync(ct);
        IResult? refusal = SessionAuth.GetAdminRefusal(await SessionRepository.GetPlayer(conn, request, ct));
        if (refusal != null)
        {
            return refusal;
        }

        MatchListItem? match = await MatchRepository.GetMatch(conn, matchId, ct);
        if (match == null)
        {
            return Results.NotFound();
        }

        List<MatchPlayerItem> players = await MatchRepository.GetPlayers(conn, matchId, ct);
        List<MatchCombatItem> combatEvents = await MatchRepository.GetCombatEvents(conn, matchId, ct);
        List<MatchEventItem> matchEvents = await MatchRepository.GetMatchEvents(conn, matchId, ct);

        HashSet<long> steamIds = [];
        foreach (MatchPlayerItem player in players)
        {
            steamIds.Add(player.SteamId);
            if (player.PartyLeaderSteamId != null)
            {
                steamIds.Add(player.PartyLeaderSteamId.Value);
            }
        }
        foreach (MatchCombatItem combatEvent in combatEvents)
        {
            if (combatEvent.BySteamId != null)
            {
                steamIds.Add(combatEvent.BySteamId.Value);
            }
        }
        foreach (MatchEventItem matchEvent in matchEvents)
        {
            steamIds.UnionWith(matchEvent.WinnerSteamIds);
            if (matchEvent.SteamId != null)
            {
                steamIds.Add(matchEvent.SteamId.Value);
            }
        }

        return Results.Ok(new MatchDetails
        {
            Match = match,
            Players = players,
            CombatEvents = combatEvents,
            MatchEvents = matchEvents,
            People = await MatchRepository.GetPeople(conn, steamIds, ct),
        });
    }
}
