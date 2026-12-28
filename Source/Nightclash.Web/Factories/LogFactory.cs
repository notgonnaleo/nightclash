using Nightclash.Shared.Models;

namespace Nightclash.Web.Factories;

/// <summary>
/// The logs the players' launchers sent, for the admin pages.
/// </summary>
public sealed class LogFactory(ApiClient api)
{
    /// <summary>
    /// One page of the logs; the first page is 1. The search is a part of the player's name, or a whole Steam ID. Null when it could not
    /// be loaded.
    /// </summary>
    public Task<LogListResponse?> GetLogs(string? search, bool onlyCrashes, int page)
    {
        return api.Get<LogListResponse>($"/v1/logs?search={Uri.EscapeDataString(search ?? "")}&onlyCrashes={(onlyCrashes ? "true" : "false")}&page={page}");
    }

    /// <summary>
    /// The newest logs of one player. Null when they could not be loaded.
    /// </summary>
    public Task<LogListResponse?> GetPlayerLogs(long steamId)
    {
        return api.Get<LogListResponse>($"/v1/logs?steamId={steamId}");
    }

    /// <summary>
    /// The address that downloads the log's zip.
    /// </summary>
    public string GetFileUrl(long logId)
    {
        return api.GetUrl($"/v1/logs/{logId}/file");
    }
}
