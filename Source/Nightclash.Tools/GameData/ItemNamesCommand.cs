using System.Text.Encodings.Web;
using System.Text.Json;
using Nightclash.Shared.Models;
using SoulsFormats;

namespace Nightclash.Tools.GameData;

/// <summary>
/// Writes the names the launcher shows for a loadout's ids. Run it again when a game patch adds weapons, skills, spells or items.
/// </summary>
public static class ItemNamesCommand
{
    /// <summary>
    /// Reads the English names from the unpacked game and writes Source/Nightclash.Launcher/Assets/item-names.json.
    /// </summary>
    public static void Run(string repoRoot, string unpackedDir)
    {
        string bundlePath = Path.Combine(unpackedDir, "msg", "engus", "item_dlc01.msgbnd.dcx");
        if (!File.Exists(bundlePath))
        {
            throw new FileNotFoundException($"original text bundle not found: {bundlePath}");
        }

        BND4 bundle = BND4.Read(bundlePath);
        ItemNames names = new()
        {
            Weapons = GetNames(bundle, "WeaponName"),
            Skills = GetNames(bundle, "ArtsName"),
            Spells = GetNames(bundle, "MagicName"),
            Goods = GetNames(bundle, "GoodsName"),
        };

        string outputPath = Path.Combine(repoRoot, "Source", "Nightclash.Launcher", "Assets", "item-names.json");
        JsonSerializerOptions options = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        File.WriteAllText(outputPath, JsonSerializer.Serialize(names, options));
        Console.WriteLine($"{names.Weapons.Count} weapons, {names.Skills.Count} skills, {names.Spells.Count} spells, {names.Goods.Count} goods: {outputPath}");
    }

    /// <summary>
    /// The names of one table and of its _dlc01 one, which wins, as in the game.
    /// </summary>
    private static SortedDictionary<uint, string> GetNames(BND4 bundle, string tableName)
    {
        SortedDictionary<uint, string> names = [];
        foreach (string fileName in new[] { tableName, tableName + "_dlc01" })
        {
            BinderFile file = bundle.Files.FirstOrDefault(file => file.Name.EndsWith($"\\{fileName}.fmg"))
                ?? throw new InvalidDataException($"{fileName}.fmg is not in the text bundle");
            foreach (FMG.Entry entry in FMG.Read(file.Bytes).Entries)
            {
                if (!string.IsNullOrWhiteSpace(entry.Text))
                {
                    names[(uint)entry.ID] = entry.Text.Trim();
                }
            }
        }
        return names;
    }
}
