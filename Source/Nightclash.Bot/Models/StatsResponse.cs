namespace Nightclash.Bot.Models;

/// <summary>Body of the API's <c>GET /v1/stats</c> (same shape as Nightclash.Server.Models.StatsResponse).</summary>
public sealed record StatsResponse(long Online, long Menu, long Searching, long InMatch, long Bots, DateTimeOffset At);
