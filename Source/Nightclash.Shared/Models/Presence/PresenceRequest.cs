namespace Nightclash.Shared.Models;

public sealed record PresenceRequest
{
    public required long SteamId { get; init; }
    public string? GameName { get; set; }
    public int? SaveSlot { get; init; }
    public string? CharacterName { get; init; }
    public string? ModVersion { get; init; }
    public required PresenceState State { get; init; }
    public MatchMode? Mode { get; init; }
    public int? TeamSize { get; init; }
}
