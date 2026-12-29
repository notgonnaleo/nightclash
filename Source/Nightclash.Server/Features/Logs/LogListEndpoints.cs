using Nightclash.Server.Features.Auth;
using Nightclash.Server.Services;
using Nightclash.Shared.Models;
using Npgsql;

namespace Nightclash.Server.Features.Logs;

/// <summary>
/// The uploaded logs, for the admin pages of the site. Every route is only for an admin.
/// </summary>
public static class LogListEndpoints
{
    public static IEndpointRouteBuilder MapLogList(this IEndpointRouteBuilder app)
    {
        app.MapGet("/v1/logs", GetLogs).RequireRateLimiting(RateLimits.PerIp);
        app.MapGet("/v1/logs/{logId:long}/file", GetLogFile).RequireRateLimiting(RateLimits.PerIp);
        return app;
    }

    /// <summary>
    /// One page of the logs; the first page is 1.
    /// </summary>
    private static async Task<IResult> GetLogs(HttpRequest request, NpgsqlDataSource db, CancellationToken ct, long? steamId = null,
        string? search = null, bool onlyCrashes = false, int page = 1)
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
        return Results.Ok(new LogListResponse
        {
            Logs = await LogRepository.GetLogs(conn, steamId, searchText, onlyCrashes, page, PageSize, ct),
            Total = await LogRepository.GetLogCount(conn, steamId, searchText, onlyCrashes, ct),
            PageSize = PageSize,
        });
    }

    /// <summary>
    /// The log's zip, always as a download: a browser never opens what a player sent.
    /// </summary>
    private static async Task<IResult> GetLogFile(long logId, HttpRequest request, HttpResponse response, NpgsqlDataSource db, IConfiguration config,
        IWebHostEnvironment env, CancellationToken ct)
    {
        await using NpgsqlConnection conn = await db.OpenConnectionAsync(ct);
        IResult? refusal = SessionAuth.GetAdminRefusal(await SessionRepository.GetPlayer(conn, request, ct));
        if (refusal != null)
        {
            return refusal;
        }

        LogFile? log = await LogRepository.GetLogFile(conn, logId, ct);
        if (log == null)
        {
            return Results.NotFound();
        }
        string fullPath = Path.Combine(BlobStorage.GetDirectory(config, env), log.FilePath);
        if (!File.Exists(fullPath))
        {
            return Results.NotFound();
        }

        response.Headers.CacheControl = "no-store";
        response.Headers.XContentTypeOptions = "nosniff";
        return Results.File(fullPath, "application/zip", $"{log.SteamId}_{log.FileName}");
    }
}
