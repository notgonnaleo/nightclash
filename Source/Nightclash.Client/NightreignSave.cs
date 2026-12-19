using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Nightclash;

internal sealed record SaveCharacter(int Slot, string Name)
{
    public override string ToString() => $"{Slot + 1}: {Name}";
}

internal sealed class NightreignSave
{
    private static readonly byte[] Key = [0x18, 0xf6, 0x32, 0x66, 0x05, 0xbd, 0x17, 0x8a, 0x55, 0x24, 0x52, 0x3a, 0xc0, 0xa0, 0xc6, 0x09];
    private readonly byte[] raw;
    private readonly List<Entry> entries;
    private sealed record Entry(int Offset, byte[] Iv, byte[] Data);
    private NightreignSave(byte[] raw, List<Entry> entries) { this.raw = raw; this.entries = entries; }
    public static bool ValidAccount(ulong id) => id is >= 0x0110000100000000 and <= 0x01100001ffffffff;

    private static uint ReadUInt32(ReadOnlySpan<byte> bytes, int offset)
    {
        if (offset < 0 || offset > bytes.Length - 4) throw new InvalidDataException("Truncated save data.");
        return BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(offset, 4));
    }

    public static NightreignSave Parse(byte[] source)
    {
        if (source.Length < 512 || !source.AsSpan(0, 4).SequenceEqual("BND4"u8) || ReadUInt32(source, 12) != 14)
            throw new InvalidDataException("Unsupported Nightreign save container.");
        var entries = new List<Entry>();
        long end = 64 + 14 * 32;
        for (int i = 0; i < 14; i++)
        {
            uint size = ReadUInt32(source, 64 + i * 32 + 8);
            uint offset = ReadUInt32(source, 64 + i * 32 + 16);
            if (size < 48 || size % 16 != 0 || offset < end || (long)offset + size > source.Length)
                throw new InvalidDataException("Invalid save entry bounds.");
            end = (long)offset + size;
            byte[] iv = source.AsSpan((int)offset, 16).ToArray();
            using var aes = Aes.Create(); aes.Key = Key;
            byte[] data = aes.DecryptCbc(source.AsSpan((int)offset + 16, (int)size - 16), iv, PaddingMode.None);
            int checksum = data.Length - 28;
            if (!CryptographicOperations.FixedTimeEquals(MD5.HashData(data.AsSpan(4, checksum - 4)), data.AsSpan(checksum, 16)))
                throw new InvalidDataException($"Save checksum failed in entry {i}.");
            entries.Add(new Entry((int)offset, iv, data));
        }
        var save = new NightreignSave((byte[])source.Clone(), entries);
        if (!ValidAccount(save.Owner)) throw new InvalidDataException("The save has no valid Steam owner.");
        return save;
    }

    public ulong Owner => BinaryPrimitives.ReadUInt64LittleEndian(entries[10].Data.AsSpan(8, 8));

    public void Rebind(ulong id)
    {
        if (!ValidAccount(id)) throw new ArgumentException("Invalid Steam account.");
        Span<byte> old = stackalloc byte[8]; Span<byte> replacement = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(old, Owner); BinaryPrimitives.WriteUInt64LittleEndian(replacement, id);
        foreach (var entry in entries)
        {
            int end = entry.Data.Length - 28;
            for (int cursor = 4; cursor + 8 <= end;)
            {
                if (entry.Data.AsSpan(cursor, 8).SequenceEqual(old)) { replacement.CopyTo(entry.Data.AsSpan(cursor, 8)); cursor += 8; }
                else cursor++;
            }
        }
    }

    private static int NameOffset(byte[] data)
    {
        int cursor = 0x14;
        for (int i = 0; i < 5120; i++)
        {
            uint tag = ReadUInt32(data, cursor) & 0xf0000000;
            cursor += tag switch { 0x80000000 => 88, 0x90000000 => 16, 0xc0000000 => 80, 0 or 0xb0000000 => 8, _ => throw new InvalidDataException("Unsupported character layout.") };
        }
        int offset = cursor + 0x94;
        if (offset > data.Length - 32 || ReadUInt32(data, offset + 0x5b8) > 3065) throw new InvalidDataException("Unsupported character layout.");
        return offset;
    }

    public IReadOnlyList<SaveCharacter> Characters()
    {
        var result = new List<SaveCharacter>();
        for (int slot = 0; slot < 10; slot++)
        {
            try
            {
                byte[] data = entries[slot].Data;
                int offset = NameOffset(data), length = 0;
                while (length < 32 && BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset + length, 2)) != 0) length += 2;
                string name = new UnicodeEncoding(false, false, true).GetString(data, offset, length);
                if (name.Length > 0 && !name.Any(char.IsControl)) result.Add(new SaveCharacter(slot, name));
            }
            catch (Exception ex) when (ex is InvalidDataException or DecoderFallbackException) { }
        }
        return result;
    }

    public void Rename(int slot, string name)
    {
        name = name.Trim();
        if (name.Length is < 1 or > 16 || name.Any(char.IsControl)) throw new ArgumentException("Use 1 to 16 characters and no control characters.");
        if (!Characters().Any(character => character.Slot == slot)) throw new ArgumentException("Choose a supported character slot.");
        var data = entries[slot].Data;
        int offset = NameOffset(data);
        data.AsSpan(offset, 32).Clear();
        new UnicodeEncoding(false, false, true).GetBytes(name.AsSpan(), data.AsSpan(offset, 32));
    }

    public byte[] Encode()
    {
        byte[] result = (byte[])raw.Clone();
        foreach (var entry in entries)
        {
            int checksum = entry.Data.Length - 28;
            MD5.HashData(entry.Data.AsSpan(4, checksum - 4)).CopyTo(entry.Data.AsSpan(checksum, 16));
            using var aes = Aes.Create(); aes.Key = Key;
            byte[] encrypted = aes.EncryptCbc(entry.Data, entry.Iv, PaddingMode.None);
            encrypted.CopyTo(result.AsSpan(entry.Offset + 16));
        }
        return result;
    }
}
