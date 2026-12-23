using System.Text.Json;
using System.Text.RegularExpressions;
using Nightclash.Mod.Models;

namespace Nightclash.Launcher.Repositories;

/// <summary>
/// What a release up to v0.4.x leaves on the PC: its loadouts, its folders and its own launcher.
/// </summary>
public static class OldModRepository
{
    private static readonly string LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly string OldDataDirectory = Path.Combine(LocalAppData, "NightreignPvP");

    /// <summary>
    /// Copies the old loadouts to the new loadouts.json; the old files stay. The first builds of the new version left a loadouts.json in
    /// the old folder: it is newer than loadouts.toml, so it goes as it is. Does nothing when there is no old file, or when the player
    /// already has loadouts in the new version. Throws InvalidDataException when the old file cannot be understood.
    /// </summary>
    public static void MoveLoadouts()
    {
        string oldJsonPath = Path.Combine(OldDataDirectory, "loadouts.json");
        string oldTomlPath = Path.Combine(OldDataDirectory, "loadouts.toml");
        string newPath = Path.Combine(LocalAppData, "Nightclash", "loadouts.json");
        if (File.Exists(newPath))
        {
            return;
        }

        string text;
        if (File.Exists(oldJsonPath))
        {
            text = File.ReadAllText(oldJsonPath);
        }
        else if (File.Exists(oldTomlPath))
        {
            LoadoutFile loadouts = new(LoadoutFile.CurrentVersion, GetOldLoadouts(File.ReadAllText(oldTomlPath)));
            JsonSerializerOptions options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
            text = JsonSerializer.Serialize(loadouts, options);
        }
        else
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(newPath)!);
        File.WriteAllText(newPath + ".new", text);
        File.Move(newPath + ".new", newPath);
    }

    /// <summary>
    /// Deletes the old mod from the game's folder, with its launcher, and its files in %LOCALAPPDATA%.
    /// </summary>
    public static void RemoveOldMod(string gameDirectory)
    {
        File.Delete(Path.Combine(gameDirectory, "nrpvp_launcher.exe"));
        foreach (string directory in new[] { Path.Combine(gameDirectory, "NightreignPvP"), OldDataDirectory })
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    /// <summary>
    /// The loadouts by slot number. The old mod wrote the file itself, always in the same form, so there is no need for a TOML reader.
    /// </summary>
    private static Dictionary<int, Loadout> GetOldLoadouts(string text)
    {
        const string SlotPattern = @"^\[slots\.(\d+)\.equipment\](.*?)(?=^\[slots\.|\z)";
        const string WeaponPattern = @"slot = (\d+)\s+id = (\d+)\s+custom = (\d+)\s+skill = (\d+)";
        const string QuickItemPattern = @"\[\s*(\d+),\s*(\d+),?\s*\]";

        if (!Regex.IsMatch(text, @"^version = 1\s*$", RegexOptions.Multiline))
        {
            throw new InvalidDataException("the saved loadouts could not be read.");
        }

        Dictionary<int, Loadout> loadouts = [];
        foreach (Match slot in Regex.Matches(text, SlotPattern, RegexOptions.Multiline | RegexOptions.Singleline))
        {
            string equipment = slot.Groups[2].Value;
            loadouts[int.Parse(slot.Groups[1].Value)] = new Loadout
            {
                Weapons = Regex.Matches(equipment, WeaponPattern).Select(weapon => new LoadoutWeapon
                {
                    HandSlot = uint.Parse(weapon.Groups[1].Value),
                    ItemId = uint.Parse(weapon.Groups[2].Value),
                    CustomWeaponRow = uint.Parse(weapon.Groups[3].Value),
                    Skill = uint.Parse(weapon.Groups[4].Value),
                }).ToList(),
                QuickItems = Regex.Matches(equipment, QuickItemPattern).Select(item => new LoadoutQuickItem
                {
                    ItemId = uint.Parse(item.Groups[1].Value),
                    Quantity = uint.Parse(item.Groups[2].Value),
                }).ToList(),
            };
        }
        return loadouts;
    }
}
