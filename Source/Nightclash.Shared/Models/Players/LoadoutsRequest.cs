namespace Nightclash.Shared.Models;

/// <summary>
/// The backup of every saved loadout of the player (POST /v1/loadouts): sent when a slot changes and once when the mod starts. The
/// server keeps exactly these slots for the player.
/// </summary>
public sealed class LoadoutsRequest
{
    public required long SteamId { get; init; }
    /// <summary>The Steam profile name.</summary>
    public string? GameName { get; init; }
    public string? ModVersion { get; init; }
    /// <summary>The saved slots only: an empty slot is left out.</summary>
    public required List<LoadoutSlot> Slots { get; init; }
}
