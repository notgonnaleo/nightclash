using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The game's texts (names, menus, dialogs), in the game's language, as it loaded them. They come in tables (FMG files); a
/// table's number is its file id in the game's message files (MEMORY_MAP §13), and each text has an id inside its table.
/// </summary>
public static class TextRepository
{
    /// <summary>
    /// The weapon name tables: WeaponName (11) and WeaponName_dlc01 (426) in item_dlc01.msgbnd. The game asks the _dlc01 one
    /// first. Used by GetWeaponName and FindWeaponsByName.
    /// </summary>
    private const int WeaponNameTable = 11, WeaponNameDlcTable = 426;

    /// <summary>
    /// The name the game shows for a weapon (any upgrade level), null when it has none or the texts are not loaded.
    /// </summary>
    public static string? GetWeaponName(uint weaponId)
    {
        const uint UpgradeLevelSpan = 100; // a weapon id ends in its upgrade level; the name belongs to the +0 id

        int textId = (int)(weaponId - weaponId % UpgradeLevelSpan);
        foreach (int category in new[] { WeaponNameDlcTable, WeaponNameTable })
        {
            nint table = GetTable(category);
            nint slot = table == 0 ? 0 : FindOffsetSlotIn(table, textId);
            nint text = slot == 0 ? 0 : GetTextAt(table, slot);
            if (text != 0)
                return ReadText(text);
        }
        return null;
    }

    /// <summary>
    /// Every weapon whose name contains `text` (case ignored), in the game's language. Several weapons can share a name (one per
    /// affinity, or the same weapon of several heroes). Empty when none matches or the texts are not loaded.
    /// </summary>
    public static List<WeaponCatalogEntry> FindWeaponsByName(string text)
    {
        var found = new Dictionary<uint, WeaponCatalogEntry>();
        foreach (int category in new[] { WeaponNameDlcTable, WeaponNameTable })
        {
            nint table = GetTable(category);
            if (table == 0)
                continue;

            foreach ((int id, nint address) in GetAllTexts(table))
            {
                if (found.ContainsKey((uint)id))
                    continue; // the _dlc01 name wins, as in the game

                string name = ReadText(address);
                if (name.Contains(text, StringComparison.OrdinalIgnoreCase))
                    found[(uint)id] = new WeaponCatalogEntry { WeaponId = (uint)id, Name = name };
            }
        }
        return found.Values.OrderBy(weapon => weapon.WeaponId).ToList();
    }

    /// <summary>
    /// Shows `newText` in place of the text `id` of table `category`, only while that text still starts with `prefix` and is as
    /// long as `newText` (a text has no room to grow). False when the text is not there or does not match.
    /// </summary>
    public static bool UpdateText(int category, int id, string prefix, string newText)
    {
        var (table, offsetSlot) = FindOffsetSlot(category, id);
        if (offsetSlot == 0)
            return false;

        nint text = GetTextAt(table, offsetSlot);
        if (text == 0)
            return false;

        var current = new char[newText.Length + 1]; // the text and its terminator
        if (!GameMemory.TryReadBytes(text, MemoryMarshal.AsBytes(current.AsSpan())) || current[^1] != '\0')
            return false;

        ReadOnlySpan<char> old = current.AsSpan(0, newText.Length);
        if (!old.StartsWith(prefix, StringComparison.Ordinal))
            return false;
        return old.SequenceEqual(newText) || GameMemory.TryWriteBytes(text, MemoryMarshal.AsBytes(newText.AsSpan()));
    }

    /// <summary>
    /// Writes `newText` over one of our placeholder texts: a run of '_' that our game data package adds, `length` long. A longer text
    /// is cut, so that the last '_' stays and shows that the text is still our placeholder. False when it is not there.
    /// </summary>
    public static bool UpdatePlaceholderText(int id, string newText, int length)
    {
        try
        {
            nint text = GetTextAddress(id);
            if (text == 0 || GameMemory.Read<char>(text + (length - 1) * sizeof(char)) != '_')
            {
                return false;
            }
            string line = (newText.Length <= length - 2 ? newText : newText[..(length - 2)]) + '\0';
            return GameMemory.TryWriteBytes(text, MemoryMarshal.AsBytes(line.AsSpan()));
        }
        catch (InvalidOperationException)
        {
            return false; // the tables cannot be read yet (a map load)
        }
    }

    /// <summary>
    /// The text is in the game's text tables (false while they are not loaded yet, or when our game data package is missing).
    /// </summary>
    public static bool IsTextLoaded(int id)
    {
        try
        {
            return GetTextAddress(id) != 0;
        }
        catch (InvalidOperationException)
        {
            return false; // the tables cannot be read yet (a map load)
        }
    }

    /// <summary>
    /// Where the text `id` is, in whichever loaded table holds it (the first one found), 0 when none does.
    /// </summary>
    internal static nint GetTextAddress(int id)
    {
        const int MaxCategories = 1024; // a count above this is a bad read, not real tables

        nint repository = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.MessageRepository);
        if (repository == 0)
            return 0;

        int categories = Math.Min(GameMemory.Read<int>(repository + Offsets.MessageRepository.CategoryCount), MaxCategories);
        nint tables = GameMemory.Read<nint>(GameMemory.Read<nint>(repository + Offsets.MessageRepository.Table));
        if (tables == 0)
            return 0;

        for (int category = 0; category < categories; category++)
        {
            nint table = GameMemory.Read<nint>(tables + category * 8);
            nint slot = table == 0 ? 0 : FindOffsetSlotIn(table, id);
            nint text = slot == 0 ? 0 : GetTextAt(table, slot);
            if (text != 0)
                return text;
        }
        return 0;
    }

    /// <summary>
    /// The table of `category` and where it keeps text `id`'s position (writing that slot makes the game show another text for
    /// that id). (0, 0) when the table or the id is not there.
    /// </summary>
    internal static (nint Table, nint OffsetSlot) FindOffsetSlot(int category, int id)
    {
        nint table = GetTable(category);
        nint slot = table == 0 ? 0 : FindOffsetSlotIn(table, id);
        return slot == 0 ? (0, 0) : (table, slot);
    }

    /// <summary>
    /// The loaded table of `category`, 0 when there is none.
    /// </summary>
    private static nint GetTable(int category)
    {
        nint repository = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.MessageRepository);
        if (repository == 0 || category < 0 || category >= GameMemory.Read<int>(repository + Offsets.MessageRepository.CategoryCount))
            return 0;

        nint tables = GameMemory.Read<nint>(GameMemory.Read<nint>(repository + Offsets.MessageRepository.Table));
        return tables == 0 ? 0 : GameMemory.Read<nint>(tables + category * 8);
    }

    /// <summary>
    /// Where `table` keeps text `id`'s position, 0 when it has no such id. A table splits its ids into groups (first id, last id,
    /// index of the first id's position), so this is the game's own lookup.
    /// </summary>
    private static nint FindOffsetSlotIn(nint table, int id)
    {
        foreach ((int firstOffsetIndex, int firstId, int lastId) in GetGroups(table))
        {
            if (id >= firstId && id <= lastId)
                return GameMemory.Read<nint>(table + Offsets.TextTable.TextOffsets) + (nint)(firstOffsetIndex + id - firstId) * 8;
        }
        return 0;
    }

    /// <summary>
    /// Every text of `table` with its id.
    /// </summary>
    private static IEnumerable<(int Id, nint Address)> GetAllTexts(nint table)
    {
        nint offsets = GameMemory.Read<nint>(table + Offsets.TextTable.TextOffsets);
        foreach ((int firstOffsetIndex, int firstId, int lastId) in GetGroups(table))
        {
            for (int id = firstId; id <= lastId; id++)
            {
                nint text = GetTextAt(table, offsets + (nint)(firstOffsetIndex + id - firstId) * 8);
                if (text != 0)
                    yield return (id, text);
            }
        }
    }

    /// <summary>
    /// The groups of ids of `table`, none when the count is a bad read.
    /// </summary>
    private static List<(int FirstOffsetIndex, int FirstId, int LastId)> GetGroups(nint table)
    {
        const int MaxGroups = 100000; // a count above this is a bad read

        var groups = new List<(int, int, int)>();
        int count = GameMemory.Read<int>(table + Offsets.TextTable.GroupCount);
        if (count is <= 0 or > MaxGroups)
            return groups;

        for (int group = 0; group < count; group++)
        {
            nint entry = table + Offsets.TextTable.Groups + group * Offsets.TextTable.GroupSize;
            groups.Add((GameMemory.Read<int>(entry), GameMemory.Read<int>(entry + 4), GameMemory.Read<int>(entry + 8)));
        }
        return groups;
    }

    /// <summary>
    /// The text a position slot points at, 0 when the id has no text (an empty position).
    /// </summary>
    private static nint GetTextAt(nint table, nint offsetSlot)
    {
        long offset = GameMemory.Read<long>(offsetSlot);
        return offset <= 0 ? 0 : table + (nint)offset;
    }

    /// <summary>
    /// The UTF-16 text at `address`, up to its terminator.
    /// </summary>
    private static string ReadText(nint address)
    {
        const int MaxLength = 512; // longer than any name: a guard against a bad address

        var text = new System.Text.StringBuilder();
        for (int index = 0; index < MaxLength; index++)
        {
            char character = GameMemory.Read<char>(address + index * sizeof(char));
            if (character == '\0')
                break;
            text.Append(character);
        }
        return text.ToString();
    }
}
