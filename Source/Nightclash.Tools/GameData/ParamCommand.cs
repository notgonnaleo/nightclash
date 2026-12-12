namespace Nightclash.Tools.GameData;

/// <summary>
/// Prints one param of the original regulation.bin, row by row, so we can see what a row holds before editing it.
/// </summary>
public static class ParamCommand
{
    /// <summary>
    /// One line per row: its position (the order the game reads them), its id, and every 4 bytes as a number
    /// with the field offset in brackets.
    /// </summary>
    public static void Run(string unpackedDir, string paramName)
    {
        ParamTable table = RegulationPatch.ReadParam(unpackedDir, paramName);
        Console.WriteLine($"{paramName}: {table.RowIds.Count} rows of {table.RowSize} bytes");

        for (int position = 0; position < table.RowIds.Count; position++)
        {
            int id = table.RowIds[position];
            var fields = new List<string>();
            for (int field = 0; field + 4 <= table.RowSize; field += 4)
                fields.Add($"[{field:X2}] {table.ReadInt32(id, field)}");

            Console.WriteLine($"pos {position,3} id {id,6}: {string.Join("  ", fields)}");
        }
    }
}
