namespace Nightclash.Shared.Models;

/// <summary>
/// One page of the logs (GET /v1/logs), the newest first.
/// </summary>
public sealed class LogListResponse
{
    /// <summary>
    /// The logs on this page.
    /// </summary>
    public required IReadOnlyList<LogListItem> Logs { get; init; }

    /// <summary>
    /// How many logs there are on all the pages.
    /// </summary>
    public required long Total { get; init; }

    /// <summary>
    /// How many logs fit on a page.
    /// </summary>
    public required int PageSize { get; init; }
}
