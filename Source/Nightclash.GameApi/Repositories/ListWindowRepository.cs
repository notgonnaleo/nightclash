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
    /// More than the game's part object (0x60 bytes).
    /// </summary>
    const int PartBuffer = 0x100;

    /// <summary>
    /// More lines or columns than any list of the game shows: past it the window is not what we think.
    /// </summary>
    const int MostCells = 64;

    static readonly (int Function, byte[] FirstBytes)[] Signatures =
    [
        (Offsets.GameFunctions.ListRowInCell, [0x4C, 0x8B, 0xC9, 0x4C, 0x8B, 0xD2, 0x48, 0x81, 0xC1, 0xD8, 0x00, 0x00, 0x00, 0xBA]),
        (Offsets.GameFunctions.FindListCell, [0x48, 0x89, 0x54, 0x24, 0x10, 0x53, 0x48, 0x83, 0xEC, 0x30, 0x48, 0x8B, 0xDA, 0xC7]),
        (Offsets.GameFunctions.DrawListRow, [0x48, 0x89, 0x5C, 0x24, 0x20, 0x48, 0x89, 0x54, 0x24, 0x10, 0x55, 0x56, 0x57, 0x41]),
        (Offsets.GameFunctions.ChooseListRow, [0x40, 0x55, 0x53, 0x56, 0x57, 0x41, 0x54, 0x41, 0x55, 0x41, 0x56, 0x41, 0x57, 0x48]),
    ];

    [StructLayout(LayoutKind.Sequential)]
    readonly record struct Cell(int Column, int Line);

    /// <summary>
    /// Throws when the functions are not the ones of game 1.03.3.
    /// </summary>
    public static void EnsureGameFunctions() => MenuRepository.Ensure(Signatures);

    /// <summary>
    /// The row under the cursor, counted from 0.
    /// </summary>
    public static int CurrentRow(nint window) => GameMemory.Read<int>(window + Offsets.ListWindow.Grid + Offsets.ListGrid.CurrentRow);

    /// <summary>
    /// Gives a row (from 0) another text and draws it again when it is in view; a row out of view is drawn when it scrolls in.
    /// The game keeps the pointer to the text (utf-16), so it must never be freed.
    /// </summary>
    public static void SetRowText(nint window, int row, nint text)
    {
        nint rows = GameMemory.Read<nint>(window + Offsets.ListWindow.Rows);
        long count = (GameMemory.Read<nint>(window + Offsets.ListWindow.RowsEnd) - rows) / Offsets.ListRow.Size;
        if (rows == 0 || row < 0 || row >= count)
            throw new InvalidOperationException($"the window has {count} rows, not a row {row}");
        nint target = rows + row * Offsets.ListRow.Size;
        GameMemory.Write(target + Offsets.ListRow.Text, text);

        nint grid = window + Offsets.ListWindow.Grid;
        int columns = GameMemory.Read<int>(grid + Offsets.ListGrid.Columns), lines = GameMemory.Read<int>(grid + Offsets.ListGrid.Lines);
        if (columns is < 1 or > MostCells || lines is < 1 or > MostCells)
            throw new InvalidOperationException($"the window's list has {columns} columns and {lines} lines");

        byte* part = stackalloc byte[PartBuffer];
        for (int number = 0; number < columns * lines; number++)
        {
            Cell cell = new(number % columns, number / columns);
            if (((delegate* unmanaged<nint, Cell*, int>)(GameMemory.ExeBase + Offsets.GameFunctions.ListRowInCell))(grid, &cell) != row)
                continue;
            new Span<byte>(part, PartBuffer).Clear();
            ((delegate* unmanaged<nint, byte*, Cell*, byte*>)(GameMemory.ExeBase + Offsets.GameFunctions.FindListCell))(grid, part, &cell);
            ((delegate* unmanaged<nint, byte*, void>)(GameMemory.ExeBase + Offsets.GameFunctions.DrawListRow))(target, part); // it releases the part
            return;
        }
    }
}
