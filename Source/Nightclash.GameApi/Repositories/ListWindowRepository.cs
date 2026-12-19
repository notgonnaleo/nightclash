using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The rows of an open list window ("CommandSelectDialog" in the game; re/GFX_UI.md §11). Everything here must run inside the
/// window's own update or its own choice: only then is the window sure to exist.
/// </summary>
internal static unsafe class ListWindowRepository
{
    /// <summary>
    /// One place of the list's grid, as the game's own functions take it.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Cell(int Column, int Line);

    /// <summary>
    /// The game functions a list window's rows are drawn with are the ones of game 1.03.3. False (and the log says which one)
    /// when not: then no row text may be changed.
    /// </summary>
    public static bool HasKnownGameFunctions()
    {
        (int Function, byte[] FirstBytes)[] signatures =
        [
            (Offsets.GameFunctions.ListRowInCell, [0x4C, 0x8B, 0xC9, 0x4C, 0x8B, 0xD2, 0x48, 0x81, 0xC1, 0xD8, 0x00, 0x00, 0x00, 0xBA]),
            (Offsets.GameFunctions.FindListCell, [0x48, 0x89, 0x54, 0x24, 0x10, 0x53, 0x48, 0x83, 0xEC, 0x30, 0x48, 0x8B, 0xDA, 0xC7]),
            (Offsets.GameFunctions.DrawListRow, [0x48, 0x89, 0x5C, 0x24, 0x20, 0x48, 0x89, 0x54, 0x24, 0x10, 0x55, 0x56, 0x57, 0x41]),
            (Offsets.GameFunctions.ChooseListRow, [0x40, 0x55, 0x53, 0x56, 0x57, 0x41, 0x54, 0x41, 0x55, 0x41, 0x56, 0x41, 0x57, 0x48]),
        ];

        foreach ((int function, byte[] firstBytes) in signatures)
            for (int index = 0; index < firstBytes.Length; index++)
                if (GameMemory.Read<byte>(GameMemory.ExeBase + function + index) != firstBytes[index])
                {
                    Log.Error($"[SCREEN] exe+0x{function:X} does not match game 1.03.3: list rows stay as the game drew them");
                    return false;
                }
        return true;
    }

    /// <summary>
    /// The row under the cursor, counted from 0.
    /// </summary>
    public static int GetCurrentRow(nint window) => GameMemory.Read<int>(window + Offsets.ListWindow.Grid + Offsets.ListGrid.CurrentRow);

    /// <summary>
    /// Gives a row (from 0) another text and draws it again when it is in view; a row out of view is drawn when it scrolls in.
    /// The game keeps the pointer to the text (utf-16), so it must never be freed. False (and the log says why) when the window
    /// is not the list we think.
    /// </summary>
    public static bool UpdateRowText(nint window, int row, nint text)
    {
        const int PartBuffer = 0x100; // more than the game's part object (0x60 bytes)
        const int MostCells = 64; // more lines or columns than any list of the game shows: past it the window is not what we think

        nint rows = GameMemory.Read<nint>(window + Offsets.ListWindow.Rows);
        long count = (GameMemory.Read<nint>(window + Offsets.ListWindow.RowsEnd) - rows) / Offsets.ListRow.Size;
        if (rows == 0 || row < 0 || row >= count)
        {
            Log.Error($"[SCREEN] the window has {count} rows, not a row {row}");
            return false;
        }

        nint target = rows + row * Offsets.ListRow.Size;
        GameMemory.Write(target + Offsets.ListRow.Text, text);

        nint grid = window + Offsets.ListWindow.Grid;
        int columns = GameMemory.Read<int>(grid + Offsets.ListGrid.Columns), lines = GameMemory.Read<int>(grid + Offsets.ListGrid.Lines);
        if (columns is < 1 or > MostCells || lines is < 1 or > MostCells)
        {
            Log.Error($"[SCREEN] the window's list has {columns} columns and {lines} lines");
            return false;
        }

        byte* part = stackalloc byte[PartBuffer];
        for (int number = 0; number < columns * lines; number++)
        {
            Cell cell = new(number % columns, number / columns);
            if (((delegate* unmanaged<nint, Cell*, int>)(GameMemory.ExeBase + Offsets.GameFunctions.ListRowInCell))(grid, &cell) != row)
                continue;

            new Span<byte>(part, PartBuffer).Clear();
            ((delegate* unmanaged<nint, byte*, Cell*, byte*>)(GameMemory.ExeBase + Offsets.GameFunctions.FindListCell))(grid, part, &cell);
            ((delegate* unmanaged<nint, byte*, void>)(GameMemory.ExeBase + Offsets.GameFunctions.DrawListRow))(target, part); // it releases the part
            break;
        }
        return true; // the text is set; a row out of view is drawn when it scrolls in
    }
}
