using System.Text.Json;
using System.Text.Json.Serialization;
using Nightclash.Mod.Models;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Repositories;

/// <summary>
/// The saved loadouts on disk: %LOCALAPPDATA%\Nightclash\loadouts.json.
/// Every slot is validated on read, so a broken or hand-edited file never reaches the game.
/// </summary>
public static class LoadoutRepository
{
    const int MaxFileSize = 128 * 1024;

    static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nightclash", "loadouts.json");

    /// <summary>
    /// All slots, index 0 = slot 1. A missing file means every slot is empty.
    /// </summary>
    public static Loadout?[] ReadAll(int slotCount) => ReadAll(slotCount, FilePath);

    /// <summary>
    /// All slots of the loadout file at `path`.
    /// </summary>
    internal static Loadout?[] ReadAll(int slotCount, string path)
    {
        var slots = new Loadout?[slotCount];

        byte[] bytes;
        try
        {
            if (new FileInfo(path).Length > MaxFileSize)
                throw new InvalidDataException("Loadout file is too large.");
            bytes = File.ReadAllBytes(path);
        }
        catch (FileNotFoundException) { return slots; }
        catch (DirectoryNotFoundException) { return slots; }

        LoadoutFile file = JsonSerializer.Deserialize(bytes, LoadoutJsonContext.Default.LoadoutFile)
            ?? throw new InvalidDataException("Invalid loadout file.");

        if (file.Version is not (1 or LoadoutFile.CurrentVersion))
            throw new InvalidDataException($"Unsupported loadout file version {file.Version}.");

        foreach (var (slotNumber, savedLoadout) in file.Slots)
        {
            Loadout loadout = savedLoadout;

            // Version 1 has no spells and the generated reader fills a missing field with 0 (not the default in LoadoutWeapon),
            // so set "the weapon's default spells" here.
            if (file.Version == 1)
                loadout = new Loadout
                {
                    Name = loadout.Name,
                    Weapons = loadout.Weapons.Select(weapon => weapon with { Spell1 = uint.MaxValue, Spell2 = uint.MaxValue }).ToList(),
                    QuickItems = loadout.QuickItems,
                };

            if (slotNumber < 1 || slotNumber > slotCount)
                throw new InvalidDataException($"Invalid loadout slot {slotNumber}.");

            if (!LoadoutService.IsValid(loadout))
                throw new InvalidDataException("Invalid loadout.");
            slots[slotNumber - 1] = loadout;
        }

        return slots;
    }

    /// <summary>
    /// Writes every slot. The new file is written beside the old one first and only then replaces it,
    /// so a crash mid-write never leaves a half file.
    /// </summary>
    public static void WriteAll(Loadout?[] slots) => WriteAll(slots, FilePath);

    /// <summary>
    /// Writes every slot to the loadout file at `path`.
    /// </summary>
    internal static void WriteAll(Loadout?[] slots, string path)
    {
        var saved = new Dictionary<int, Loadout>();
        for (int index = 0; index < slots.Length; index++)
        {
            if (slots[index] is not Loadout loadout)
                continue;

            if (!LoadoutService.IsValid(loadout))
                throw new InvalidDataException("Invalid loadout.");
            saved[index + 1] = loadout;
        }

        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new LoadoutFile(LoadoutFile.CurrentVersion, saved), LoadoutJsonContext.Default.LoadoutFile);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var file = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes);
                file.Flush(true); // really on the disk before the move
            }
            File.Move(temporaryPath, path, true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }
}

/// <summary>
/// The JSON reader and writer for loadouts.json, generated at build time: NativeAOT has no reflection,
/// so System.Text.Json cannot discover the types at run time. Strict on purpose: an unknown field,
/// a missing field or a null list fails the read.
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectRequiredConstructorParameters = true,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(LoadoutFile))]
internal partial class LoadoutJsonContext : JsonSerializerContext;
