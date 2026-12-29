namespace Nightclash.Tools.GameData;

/// <summary>
/// One param file (a table of rows, e.g. NightBossMenuParam.param) read and edited as raw bytes.
/// Every row has the same size; a field is an offset inside the row, like the mod's Offsets. Only existing rows can change:
/// the expedition list ignores added row ids anyway (MEMORY_MAP §28).
/// </summary>
public sealed class ParamTable
{
    /// <summary>
    /// The format byte of a Nightreign param: 64-bit row table. Anything else means a layout we have not checked.
    /// </summary>
    const byte Format64Bit = 0x85;
    const int FormatOffset = 0x2D;
    const int RowCountOffset = 0x0A;
    const int RowTableStart = 0x40;
    const int RowTableEntrySize = 0x18; // { i64 id, i64 data offset, i64 name offset }

    readonly Dictionary<int, int> rowOffsets = new(); // row id -> where its data starts in Bytes

    /// <summary>
    /// The row ids in file order (sorted by id). The index in this list is the row's "position".
    /// </summary>
    public List<int> RowIds { get; } = new();

    /// <summary>
    /// The whole file, changed in place by the Write methods.
    /// </summary>
    public byte[] Bytes { get; }

    public string Name { get; }

    /// <summary>
    /// Bytes per row, from the distance between the first two rows (the rows sit one after the other).
    /// </summary>
    public int RowSize => RowIds.Count > 1 ? rowOffsets[RowIds[1]] - rowOffsets[RowIds[0]] : 0;

    public ParamTable(string name, byte[] bytes)
    {
        Name = name;
        Bytes = bytes;

        if (bytes[FormatOffset] != Format64Bit)
            throw new InvalidDataException($"{name}: unexpected param format 0x{bytes[FormatOffset]:X2}");

        int count = BitConverter.ToUInt16(bytes, RowCountOffset);
        for (int index = 0; index < count; index++)
        {
            int entry = RowTableStart + index * RowTableEntrySize;
            int id = (int)BitConverter.ToInt64(bytes, entry);
            RowIds.Add(id);
            rowOffsets[id] = (int)BitConverter.ToInt64(bytes, entry + 8);
        }
    }

    public int ReadInt32(int rowId, int field) => BitConverter.ToInt32(Bytes, RowOffset(rowId) + field);
    public short ReadInt16(int rowId, int field) => BitConverter.ToInt16(Bytes, RowOffset(rowId) + field);

    public void WriteInt32(int rowId, int field, int value) => BitConverter.TryWriteBytes(Bytes.AsSpan(RowOffset(rowId) + field), value);
    public void WriteInt16(int rowId, int field, short value) => BitConverter.TryWriteBytes(Bytes.AsSpan(RowOffset(rowId) + field), value);

    /// <summary>
    /// Fails when a field still holds something else than the 1.03.3 value: a game patch moved the rows, so we stop
    /// instead of writing over the wrong thing.
    /// </summary>
    public void Expect(int rowId, int field, int value)
    {
        int current = ReadInt32(rowId, field);
        if (current != value)
            throw new InvalidDataException($"{Name} row {rowId} +0x{field:X}: is {current}, expected {value} (game patch?)");
    }

    int RowOffset(int rowId) =>
        rowOffsets.TryGetValue(rowId, out int offset) ? offset : throw new InvalidDataException($"{Name}: row {rowId} not found");
}
