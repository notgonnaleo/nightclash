using System.Text.Json;

namespace Nightclash.Shared.Models;

/// <summary>
/// One saved loadout (a player_loadouts row).
/// </summary>
public sealed class LoadoutSlot
{
    /// <summary>1 to 10, as in the Roundtable's loadout menu.</summary>
    public required int Slot { get; init; }
    /// <summary>The name the player typed, null = the default name.</summary>
    public string? Name { get; init; }
    /// <summary>The weapons and quick items, as the mod's loadouts.json keeps them.</summary>
    public required JsonElement Loadout { get; init; }
}
