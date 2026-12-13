using Nightclash.Mod.Game;

namespace Nightclash.Mod.Repositories;

/// <summary>
/// Reads the text tables (FMG) the game has loaded, straight from memory.
/// </summary>
public static class TextRepository
{
    /// <summary>
    /// A category count above this is not a real one (a guard against a bad read).
    /// </summary>
    const int MaxCategories = 1024;
    const int MaxGroups = 100000;

    /// <summary>
    /// The address of the UTF-16 text `id` in whichever loaded table holds it (the first one found), 0 when none does.
    /// Each table splits its ids into groups (first id, last id, index of the first id's offset), so this is the game's own lookup.
    /// </summary>
    public static nint FindText(nint exeBase, int id)
    {
        nint repository = GameMemory.Read<nint>(exeBase + Offsets.Executable.MessageRepository);
        if (repository == 0)
            return 0;

        int categories = Math.Min(GameMemory.Read<int>(repository + Offsets.MessageRepository.CategoryCount), MaxCategories);
        nint tables = GameMemory.Read<nint>(GameMemory.Read<nint>(repository + Offsets.MessageRepository.Table));
        if (tables == 0)
            return 0;

        for (int category = 0; category < categories; category++)
        {
            nint table = GameMemory.Read<nint>(tables + category * 8);
            if (table == 0)
                continue;

            nint text = FindTextIn(table, id);
            if (text != 0)
                return text;
        }
        return 0;
    }

    /// <summary>
    /// The text table of `category` and the address of the u64 slot that holds text `id`'s offset from that table's start
    /// (writing the slot makes the game show another text for that id). (0, 0) when the table or the id is not there.
    /// </summary>
    public static (nint Table, nint OffsetSlot) FindOffsetSlot(nint exeBase, int category, int id)
    {
        nint repository = GameMemory.Read<nint>(exeBase + Offsets.Executable.MessageRepository);
        if (repository == 0 || category >= GameMemory.Read<int>(repository + Offsets.MessageRepository.CategoryCount))
            return (0, 0);
        nint tables = GameMemory.Read<nint>(GameMemory.Read<nint>(repository + Offsets.MessageRepository.Table));
        nint table = tables == 0 ? 0 : GameMemory.Read<nint>(tables + category * 8);
        if (table == 0)
            return (0, 0);

        int groups = GameMemory.Read<int>(table + Offsets.TextTable.GroupCount);
        if (groups is <= 0 or > MaxGroups)
            return (0, 0);
        for (int group = 0; group < groups; group++)
        {
            nint entry = table + Offsets.TextTable.Groups + group * Offsets.TextTable.GroupSize;
            int firstOffsetIndex = GameMemory.Read<int>(entry);
            int firstId = GameMemory.Read<int>(entry + 4);
            int lastId = GameMemory.Read<int>(entry + 8);
            if (id >= firstId && id <= lastId)
                return (table, GameMemory.Read<nint>(table + Offsets.TextTable.TextOffsets) + (nint)(firstOffsetIndex + id - firstId) * 8);
        }
        return (0, 0);
    }

    static nint FindTextIn(nint table, int id)
    {
        int groups = GameMemory.Read<int>(table + Offsets.TextTable.GroupCount);
        if (groups is <= 0 or > MaxGroups)
            return 0;

        for (int group = 0; group < groups; group++)
        {
            nint entry = table + Offsets.TextTable.Groups + group * Offsets.TextTable.GroupSize;
            int firstOffsetIndex = GameMemory.Read<int>(entry);
            int firstId = GameMemory.Read<int>(entry + 4);
            int lastId = GameMemory.Read<int>(entry + 8);
            if (id < firstId || id > lastId)
                continue;

            nint offsets = GameMemory.Read<nint>(table + Offsets.TextTable.TextOffsets);
            long offset = GameMemory.Read<long>(offsets + (nint)(firstOffsetIndex + id - firstId) * 8);
            return offset == 0 ? 0 : table + (nint)offset;
        }
        return 0;
    }
}
