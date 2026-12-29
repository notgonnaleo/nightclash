namespace Nightclash.Shared.Models;

/// <summary>
/// Body of <c>GET /v1/stats</c>: public counts only, no ids. The totals are sums of <see cref="Breakdown"/>.
/// </summary>
public sealed record StatsResponse
{
    public required long Online { get; init; }
    public required long Menu { get; init; }
    public required long Searching { get; init; }
    public required long InRoom { get; init; }
    public required long InMatch { get; init; }
    public required long Bots { get; init; }

    /// <summary>The online players by state, mode and team size.</summary>
    public IReadOnlyList<StatsGroup> Breakdown { get; init; } = [];

    public required DateTimeOffset At { get; init; }
}
