namespace Nightclash.Server.Models;

/// <summary>Body of <c>GET /v1/stats</c> (CLOUD.md §4, §9): public counts only, no ids.</summary>
public sealed record StatsResponse(long Online, long Menu, long Searching, long InMatch, long Bots, DateTimeOffset At);
