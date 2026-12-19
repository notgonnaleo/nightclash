namespace Nightclash.Server.Models;

/// <summary>Body of <c>POST /v1/presence</c> (CLOUD.md §4, §9). JSON is snake_case.</summary>
public sealed record PresenceRequest(int Schema, long SteamId, string? State, string? ModVersion);
