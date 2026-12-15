using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The text tables (FMG) the game has loaded, straight from memory.
/// </summary>
public static class TextRepository
{
    /// <summary>
    /// A category count above this is not a real one (a guard against a bad read).
    /// </summary>
    const int MaxCategories = 1024;
    const int MaxGroups = 100000;

    /// <summary>
    /// Writes `replacement` over the text `id`, only while it still reads `expected`. Both have the same length: a text has no
    /// room to grow. False when nothing was written.
    /// </summary>
    public static bool TryReplace(int id, string expected, string replacement)
    {
        if (replacement.Length != expected.Length)
            throw new ArgumentException("the replacement must be as long as the text it replaces", nameof(replacement));

        nint text = FindText(id);
        var current = new char[expected.Length + 1]; // the text and its terminator
        if (text == 0 || !GameMemory.TryReadBytes(text, MemoryMarshal.AsBytes(current.AsSpan())) || current[^1] != '\0')
            return false;
        if (!current.AsSpan(0, expected.Length).SequenceEqual(expected))
            return false;

        for (int index = 0; index < replacement.Length; index++)
            GameMemory.Write(text + index * sizeof(char), replacement[index]);
        return true;
    }

    /// <summary>
    /// Writes `replacement` over the text `id` of table `category`, only while it still starts with `prefix` and is as long as
    /// `replacement`. A text has no room to grow. False when the text is not there or does not match.
    /// </summary>
    public static bool TryRewrite(int category, int id, string prefix, string replacement)
    {
        var (table, offsetSlot) = FindOffsetSlot(category, id);
        if (offsetSlot == 0)
            return false;

        long offset = GameMemory.Read<long>(offsetSlot);
        if (offset <= 0)
            return false;

        nint text = table + (nint)offset;
        var current = new char[replacement.Length + 1]; // the text and its terminator
        if (!GameMemory.TryReadBytes(text, MemoryMarshal.AsBytes(current.AsSpan())) || current[^1] != '\0')
            return false;

        ReadOnlySpan<char> old = current.AsSpan(0, replacement.Length);
        if (!old.StartsWith(prefix, StringComparison.Ordinal))
            return false;
        return old.SequenceEqual(replacement) || GameMemory.TryWriteBytes(text, MemoryMarshal.AsBytes(replacement.AsSpan()));
    }

    /// <summary>
    /// The address of the UTF-16 text `id` in whichever loaded table holds it (the first one found), 0 when none does.
    /// Each table splits its ids into groups (first id, last id, index of the first id's offset), so this is the game's own lookup.
    /// </summary>
    internal static nint FindText(int id)
    {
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
    internal static (nint Table, nint OffsetSlot) FindOffsetSlot(int category, int id)
    {
        nint repository = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.MessageRepository);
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
