using Nightclash.Mod.Game;

namespace Nightclash.Mod.Repositories;

/// <summary>
/// Reads the params the game has loaded (from regulation.bin), straight from memory.
/// </summary>
public static class ParamRepository
{
    /// <summary>
    /// True when the param table holds this row. Each table keeps a list of (row id, row index) sorted by id
    /// right after its file, so this is a binary search over that list.
    /// </summary>
    public static bool HasRow(nint exeBase, int paramIndex, uint rowId)
    {
        nint repository = GameMemory.Read<nint>(exeBase + Offsets.Executable.ParamRepository);
        nint entry = repository + paramIndex * Offsets.ParamRepository.EntrySize;
        if (GameMemory.Read<uint>(entry + Offsets.ParamRepository.IsLoaded) == 0)
            return false;

        nint resource = GameMemory.Read<nint>(entry + Offsets.ParamRepository.Resource);
        nint holder = GameMemory.Read<nint>(resource + Offsets.ParamRepository.FileHolder);
        nint file = GameMemory.Read<nint>(holder + Offsets.ParamRepository.FileHolder);

        int fileSize = GameMemory.Read<int>(file + Offsets.ParamRepository.FileSize);
        int rowCount = GameMemory.Read<int>(file + Offsets.ParamRepository.RowCount);
        if (fileSize is < 0 or > 0x40000000 || rowCount is <= 0 or > 0x100000)
            throw new InvalidOperationException($"param {paramIndex}: invalid table");

        nint sortedRows = file + ((fileSize + 15) & ~15); // the list starts at the next 16-byte boundary after the file
        int first = 0, last = rowCount - 1;
        while (first <= last)
        {
            int middle = first + (last - first) / 2;
            nint row = sortedRows + middle * Offsets.ParamRepository.RowEntrySize;
            int id = GameMemory.Read<int>(row);

            if (id == (int)rowId)
                return GameMemory.Read<int>(row + 4) >= 0; // a negative row index = the row was removed
            if (id < (int)rowId)
                first = middle + 1;
            else
                last = middle - 1;
        }
        return false;
    }
}
