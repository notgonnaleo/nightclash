namespace Nightclash.Api.Models;

/// <summary>Body of <c>GET /v1/stats</c> (CLOUD.md §4, §9): public counts only, no ids.</summary>
/// <param name="Breakdown">CLOUD-6: the online players by state, mode and team size; sums to <paramref name="Online"/>.</param>
public sealed record StatsResponse(
    long Online, long Menu, long Searching, long InMatch, long Bots, IReadOnlyList<StatsGroup> Breakdown, DateTimeOffset At);

/// <summary>One line of the breakdown: <c>state</c> as the mod sends it, <c>mode</c> (<c>br</c> / <c>arena</c> / <c>ffa</c>) and
/// <c>team_size</c> (1..3), null when unknown (menu, old mods).</summary>
public sealed record StatsGroup(string? State, string? Mode, int? TeamSize, long Count);
