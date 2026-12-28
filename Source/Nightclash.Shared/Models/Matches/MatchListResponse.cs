namespace Nightclash.Shared.Models;

/// <summary>
/// One page of the matches (GET /v1/matches), the newest first.
/// </summary>
public sealed class MatchListResponse
{
    /// <summary>
    /// The matches on this page.
    /// </summary>
    public required IReadOnlyList<MatchListItem> Matches { get; init; }

    /// <summary>
    /// How many matches there are on all the pages.
    /// </summary>
    public required long Total { get; init; }

    /// <summary>
    /// How many matches fit on a page.
    /// </summary>
    public required int PageSize { get; init; }
}
