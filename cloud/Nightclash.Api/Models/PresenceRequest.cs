namespace Nightclash.Api.Models;

/// <summary>
/// Body of <c>POST /v1/presence</c> (CLOUD.md §4, §9). JSON is snake_case. Schema 1 (mods before CLOUD-6) has no
/// <c>mode</c> / <c>team_size</c>; schema 2 sends them beside the state.
/// </summary>
public sealed record PresenceRequest(int Schema, long SteamId, string? State, string? ModVersion, string? Mode = null, int? TeamSize = null);
