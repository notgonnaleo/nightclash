using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// Reads the game's data tables (params: weapons, upgrades, effects, ...) as the game loaded them from regulation.bin.
/// </summary>
public static class ParamRepository
{
    /// <summary>
    /// A weapon id ends in its upgrade level (last two digits); the hundreds are the affinity. Used by GetMaxUpgradeWeaponId
    /// and GetWeaponReinforceType.
    /// </summary>
    private const uint UpgradeLevelSpan = 100;

    /// <summary>
    /// This game build has the weapon (a loadout saved on another build may name one it does not).
    /// </summary>
    public static bool WeaponExists(uint weaponId) =>
        HasRow(Offsets.ParamRepository.EquipParamWeapon, weaponId) || HasRow(Offsets.ParamRepository.EquipParamCustomWeapon, weaponId);

    /// <summary>
    /// The weapon id at the highest upgrade its rarity allows: the weapon's reinforce type names a set of ReinforceParamWeapon
    /// rows (type + level), and the highest existing row is the maximum (common +3 ... legendary +0, Nightfarer weapons +14).
    /// The id comes back unchanged when anything is missing.
    /// </summary>
    public static uint GetMaxUpgradeWeaponId(uint weaponId)
    {
        const int MaxUpgradeLevel = 25;

        uint plainId = weaponId - weaponId % UpgradeLevelSpan;
        short reinforceType = GetWeaponReinforceType(weaponId);
        if (reinforceType < 0)
            return weaponId;

        for (int level = MaxUpgradeLevel; level >= 0; level--)
            if (HasRow(Offsets.ParamRepository.ReinforceParamWeapon, (uint)(reinforceType + level)))
                return plainId + (uint)level;

        return weaponId;
    }

    /// <summary>
    /// True when the table holds this row.
    /// </summary>
    internal static bool HasRow(int paramIndex, uint rowId) => GetRowAddress(paramIndex, rowId) != 0;

    /// <summary>
    /// Where a row's data is, 0 when the table is not loaded, cannot be read or has no such row. Each table keeps a list of
    /// (row id, row index) sorted by id right after its file, so this is a binary search over that list; the row index then
    /// gives where the data is.
    /// </summary>
    internal static nint GetRowAddress(int paramIndex, uint rowId)
    {
        const int MaxFileSize = 0x40000000, MaxRowCount = 0x100000; // anything past these is not a table
        const int RowIndexInEntry = 4; // each sorted entry is { int row id, int row index }

        try
        {
            nint tables = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.ParamRepository);
            nint entry = tables + paramIndex * Offsets.ParamRepository.EntrySize;
            if (GameMemory.Read<uint>(entry + Offsets.ParamRepository.IsLoaded) == 0)
                return 0;

            nint resource = GameMemory.Read<nint>(entry + Offsets.ParamRepository.Resource);
            nint holder = GameMemory.Read<nint>(resource + Offsets.ParamRepository.FileHolder);
            nint file = GameMemory.Read<nint>(holder + Offsets.ParamRepository.FileHolder);

            int fileSize = GameMemory.Read<int>(file + Offsets.ParamRepository.FileSize);
            int rowCount = GameMemory.Read<int>(file + Offsets.ParamRepository.RowCount);
            if (fileSize is < 0 or > MaxFileSize || rowCount is <= 0 or > MaxRowCount)
                return 0;

            nint sortedRows = file + ((fileSize + 15) & ~15); // the list starts at the next 16-byte boundary after the file
            int first = 0, last = rowCount - 1;
            while (first <= last)
            {
                int middle = first + (last - first) / 2;
                nint row = sortedRows + middle * Offsets.ParamRepository.RowEntrySize;
                int id = GameMemory.Read<int>(row);

                if (id == (int)rowId)
                {
                    int rowIndex = GameMemory.Read<int>(row + RowIndexInEntry);
                    if (rowIndex < 0)
                        return 0; // a negative row index = the row was removed

                    long dataOffset = GameMemory.Read<long>(file + Offsets.ParamRepository.RowDataTable + rowIndex * Offsets.ParamRepository.RowDataEntrySize);
                    return file + (nint)dataOffset;
                }
                if (id < (int)rowId)
                    first = middle + 1;
                else
                    last = middle - 1;
            }
            return 0;
        }
        catch (InvalidOperationException)
        {
            return 0; // past the last table, or one whose memory cannot be read
        }
    }

    /// <summary>
    /// The index of the first loaded table whose `rowId` row starts with `firstInt`, -1 when none. For a table whose index we
    /// do not know: a row with a known value tells it apart.
    /// </summary>
    internal static int FindParamIndex(uint rowId, int firstInt) =>
        FindParamIndex(rowId, row => GameMemory.Read<int>(row) == firstInt);

    /// <summary>
    /// The index of the first loaded table whose `rowId` row passes `matches` (given where the row is), -1 when none.
    /// </summary>
    internal static int FindParamIndex(uint rowId, Func<nint, bool> matches)
    {
        const int MaxParamIndex = 0x200;

        for (int paramIndex = 0; paramIndex < MaxParamIndex; paramIndex++)
        {
            nint row = GetRowAddress(paramIndex, rowId);
            if (row == 0)
                continue;

            try
            {
                if (matches(row))
                    return paramIndex;
            }
            catch (InvalidOperationException)
            {
                // a table past the last one can point anywhere: try the next index
            }
        }
        return -1;
    }

    /// <summary>
    /// The weapon's reinforce type (EquipParamWeapon.reinforceTypeId of its +0 row), -1 when unknown.
    /// </summary>
    private static short GetWeaponReinforceType(uint weaponId)
    {
        nint weaponRow = GetRowAddress(Offsets.ParamRepository.EquipParamWeapon, weaponId - weaponId % UpgradeLevelSpan);
        return weaponRow == 0 ? (short)-1 : GameMemory.Read<short>(weaponRow + Offsets.ParamRepository.WeaponReinforceTypeId);
    }
}
