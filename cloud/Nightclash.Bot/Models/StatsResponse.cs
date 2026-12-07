namespace Nightclash.Bot.Models;

/// <summary>Body of the API's <c>GET /v1/stats</c> (same shape as Nightclash.Api.Models.StatsResponse).</summary>
public sealed record StatsResponse(
    long Online, long Menu, long Searching, long InMatch, long Bots, IReadOnlyList<StatsGroup>? Breakdown, DateTimeOffset At)
{
    /// <summary>CLOUD-6: the players in this state and mode (<c>br</c> / <c>arena</c> / <c>ffa</c>), every team size.</summary>
    public long Count(string state, string mode) =>
        Breakdown?.Where(g => g.State == state && g.Mode == mode).Sum(g => g.Count) ?? 0;
}

/// <summary>One line of the API's breakdown: state, mode and team size as the mod sends them (null = unknown).</summary>
public sealed record StatsGroup(string? State, string? Mode, int? TeamSize, long Count);
