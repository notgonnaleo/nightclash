using Tomlyn;
using Tomlyn.Model;
using Tomlyn.Serialization;

namespace Nightclash.Mod;

internal readonly record struct SavedWeapon(uint Slot, uint Id, uint Custom, uint Skill);
internal readonly record struct SavedGood(uint Id, uint Quantity);
internal sealed record SavedEquipment(List<SavedWeapon> Weapons, List<SavedGood> Goods)
{
    public void Validate()
    {
        var slots = new HashSet<uint>();
        foreach (var weapon in Weapons)
        {
            if (weapon.Slot >= 6 || weapon.Id is 0 or 110000 or uint.MaxValue || weapon.Id >> 28 != 0 || !slots.Add(weapon.Slot))
                throw new InvalidDataException("Invalid or duplicate weapon slot.");
        }
        var goods = new HashSet<uint>();
        if (Goods.Count > 18) throw new InvalidDataException("Too many quick items.");
        foreach (var item in Goods)
        {
            uint row = item.Id & 0x0fffffff;
            if (item.Id >> 28 != 4 || item.Quantity is 0 or > 999 || row is >= 1000 and <= 1025 || !goods.Add(item.Id))
                throw new InvalidDataException("Invalid quick item.");
        }
    }
}

internal sealed class LoadoutStore
{
    private readonly SavedEquipment?[] slots = new SavedEquipment?[10];
    public SavedEquipment? this[int slot] => slots[slot];

    public void Save(string path, int slot, SavedEquipment equipment)
    {
        if (slot is < 0 or >= 10) throw new ArgumentOutOfRangeException(nameof(slot));
        equipment.Validate();
        var text = new System.Text.StringBuilder("version = 1\n\n[slots]\n");
        for (int index = 0; index < slots.Length; index++)
        {
            var current = index == slot ? equipment : slots[index];
            if (current is null) continue;
            text.Append("\n[slots.").Append(index + 1).Append(".equipment]\nweapons = [\n");
            foreach (var weapon in current.Weapons)
                text.Append("  { slot = ").Append(weapon.Slot).Append(", id = ").Append(weapon.Id)
                    .Append(", custom = ").Append(weapon.Custom).Append(", skill = ").Append(weapon.Skill).Append(" },\n");
            text.Append("]\ngoods = [");
            foreach (var good in current.Goods)
                text.Append('[').Append(good.Id).Append(", ").Append(good.Quantity).Append("], ");
            text.Append("]\n");
        }
        string fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        string temp = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(file, new System.Text.UTF8Encoding(false)))
            {
                writer.Write(text.ToString());
                writer.Flush();
                file.Flush(true);
            }
            File.Move(temp, fullPath, true);
            slots[slot] = equipment;
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    public static LoadoutStore Read(string path)
    {
        var store = new LoadoutStore();
        string text;
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (file.Length > 128 * 1024) throw new InvalidDataException("Loadout file is too large.");
            using var reader = new StreamReader(file, new System.Text.UTF8Encoding(false, true));
            text = reader.ReadToEnd();
            if (file.Position > 128 * 1024) throw new InvalidDataException("Loadout file is too large.");
        }
        catch (FileNotFoundException) { return store; }
        catch (DirectoryNotFoundException) { return store; }
        var root = TomlSerializer.Deserialize(text, LoadoutTomlContext.Default.TomlTable) ?? throw new InvalidDataException("Invalid loadout file.");
        CheckKeys(root, "version", "slots");
        if (Number(root["version"]) != 1) throw new InvalidDataException("Unsupported loadout file version.");
        var savedSlots = (TomlTable)root["slots"]!;
        foreach (var pair in savedSlots)
        {
            if (!int.TryParse(pair.Key, out int slot) || slot is < 1 or > 10 || pair.Key != slot.ToString())
                throw new InvalidDataException("Invalid loadout slot.");
            var preset = (TomlTable)pair.Value!;
            CheckKeys(preset, "equipment", "hero");
            if (preset.TryGetValue("hero", out object? hero) && Number(hero) > byte.MaxValue)
                throw new InvalidDataException("Invalid legacy character metadata.");
            var equipment = (TomlTable)preset["equipment"]!;
            CheckKeys(equipment, "weapons", "goods");
            var weapons = new List<SavedWeapon>();
            var weaponEntries = equipment["weapons"];
            if (weaponEntries is TomlTableArray tables)
            {
                foreach (TomlTable weapon in tables)
                {
                    CheckKeys(weapon, "slot", "id", "custom", "skill");
                    weapons.Add(new(Number(weapon["slot"]), Number(weapon["id"]), Number(weapon["custom"]), Number(weapon["skill"])));
                }
            }
            else if (weaponEntries is TomlArray array)
            {
                foreach (var entry in array)
                {
                    if (entry is not TomlTable weapon) throw new InvalidDataException("Invalid weapon.");
                    CheckKeys(weapon, "slot", "id", "custom", "skill");
                    weapons.Add(new(Number(weapon["slot"]), Number(weapon["id"]), Number(weapon["custom"]), Number(weapon["skill"])));
                }
            }
            else throw new InvalidDataException("Invalid weapon list.");
            var goods = new List<SavedGood>();
            foreach (object? entry in (TomlArray)equipment["goods"]!)
            {
                if (entry is not TomlArray good || good.Count != 2) throw new InvalidDataException("Invalid quick item.");
                goods.Add(new(Number(good[0]), Number(good[1])));
            }
            var result = new SavedEquipment(weapons, goods);
            result.Validate();
            store.slots[slot - 1] = result;
        }
        return store;
    }

    private static uint Number(object? value) => checked((uint)(long)(value ?? throw new InvalidDataException("Missing number.")));

    private static void CheckKeys(TomlTable table, params string[] allowed)
    {
        foreach (string key in table.Keys)
            if (!allowed.Contains(key, StringComparer.Ordinal))
                throw new InvalidDataException($"Unknown loadout field: {key}.");
    }
}

[TomlSerializable(typeof(TomlTable))]
internal partial class LoadoutTomlContext : TomlSerializerContext;

