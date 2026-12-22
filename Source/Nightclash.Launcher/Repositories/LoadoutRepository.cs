using System.Text.Json;
using Avalonia.Platform;
using Nightclash.Mod.Models;
using Nightclash.Shared.Models;

namespace Nightclash.Launcher.Repositories;

/// <summary>
/// The loadouts the mod saves in %LOCALAPPDATA%\NightreignPvP\loadouts.json, and the names of what is in them. Read only: the mod
/// is the one that writes.
/// </summary>
public static class LoadoutRepository
{
    private static ItemNames? _itemNames;

    /// <summary>
    /// The saved loadouts by slot number. Empty when the player saved none. Throws JsonException or IOException when the file cannot be read.
    /// </summary>
    public static Dictionary<int, Loadout> GetLoadouts()
    {
        string path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NightreignPvP", "loadouts.json");
        if (!File.Exists(path))
        {
            return [];
        }

        JsonSerializerOptions options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, RespectNullableAnnotations = true };
        LoadoutFile? file = JsonSerializer.Deserialize<LoadoutFile>(File.ReadAllText(path), options);
        Dictionary<int, Loadout> loadouts = file?.Slots ?? [];
        if (loadouts.Values.Any(loadout => loadout == null))
        {
            throw new JsonException("A slot has no loadout.");
        }
        return loadouts;
    }

    /// <summary>
    /// The game's names, from the table that comes with the launcher.
    /// </summary>
    public static ItemNames GetItemNames()
    {
        if (_itemNames == null)
        {
            using Stream file = AssetLoader.Open(new Uri("avares://Nightclash.Launcher/Assets/item-names.json"));
            _itemNames = JsonSerializer.Deserialize<ItemNames>(file)!;
        }
        return _itemNames;
    }
}
