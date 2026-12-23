namespace Nightclash.Shared.Models;

/// <summary>
/// One page of the players (GET /v1/players), the newest first.
/// </summary>
public sealed class PlayerListResponse
{
    /// <summary>
    /// The players on this page.
    /// </summary>
    public required IReadOnlyList<PlayerListItem> Players { get; init; }

    /// <summary>
    /// How many players there are on all the pages.
    /// </summary>
    public required long Total { get; init; }

    /// <summary>
    /// How many players fit on a page.
    /// </summary>
    public required int PageSize { get; init; }
}
