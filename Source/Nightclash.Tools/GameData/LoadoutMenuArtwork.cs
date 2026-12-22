using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Nightclash.Shared;

namespace Nightclash.Tools.GameData;

/// <summary>Adds a text field beneath the side menu title, inside its existing fade animation.</summary>
internal static class LoadoutMenuArtwork
{
    const string Movie = "03_000_shoptop.gfx";
    const string OriginalHash = "9375C8D55FE4964CC133C2D7584019DAA02738424CACBB303BBDF8BD73E6193A";
    const ushort BaseSprite = 21;
    const ushort SummaryCharacter = 256;
    const ushort SummaryDepth = 256;

    internal static void Apply(string unpacked, string target)
    {
        byte[] source = File.ReadAllBytes(Path.Combine(unpacked, "menu", Movie));
        if (Convert.ToHexString(SHA256.HashData(source)) != OriginalHash)
            throw new InvalidDataException($"{Movie} differs from the pinned Nightreign movie.");

        int tagStart = 8 + (5 + 4 * (source[8] >> 3) + 7) / 8 + 4;
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write(source.AsSpan(0, tagStart));
        int cursor = tagStart;
        bool patched = false;
        while (cursor < source.Length)
        {
            int start = cursor;
            var (tag, length) = ReadTag(source, ref cursor);
            ReadOnlySpan<byte> body = source.AsSpan(cursor, length);
            cursor += length;
            if (tag == 39 && BinaryPrimitives.ReadUInt16LittleEndian(body) == BaseSprite)
            {
                WriteTag(writer, 37, SummaryText());
                WriteTag(writer, 39, PlaceSummary(body));
                patched = true;
            }
            else
                writer.Write(source.AsSpan(start, cursor - start));
        }

        if (!patched)
            throw new InvalidDataException($"Base sprite missing from {Movie}.");

        output.Position = 4;
        writer.Write((uint)output.Length);
        string menu = Directory.CreateDirectory(Path.Combine(target, "menu")).FullName;
        File.WriteAllBytes(Path.Combine(menu, Movie), output.ToArray());
    }

    static byte[] PlaceSummary(ReadOnlySpan<byte> sprite)
    {
        int cursor = 4;
        while (cursor < sprite.Length)
        {
            int start = cursor;
            var (tag, length) = ReadTag(sprite, ref cursor);
            if (tag == 1)
            {
                using var result = new MemoryStream();
                using var writer = new BinaryWriter(result);
                writer.Write(sprite[..start]);
                using var placement = new MemoryStream();
                using (var fields = new BinaryWriter(placement, Encoding.UTF8, leaveOpen: true))
                {
                    fields.Write((byte)0x26); // Character ID, transform, instance name.
                    fields.Write(SummaryDepth);
                    fields.Write(SummaryCharacter);
                    fields.Write(PackBits((0, 1), (0, 1), (15, 5), (40 * 20, 15), (196 * 20, 15)));
                    WriteString(fields, LoadoutMenuText.SummaryField);
                }
                WriteTag(writer, 26, placement.ToArray());
                writer.Write(sprite[start..]);
                return result.ToArray();
            }
            cursor += length;
        }
        throw new InvalidDataException($"{Movie} base has no frame.");
    }

    static byte[] SummaryText()
    {
        using var result = new MemoryStream();
        using var writer = new BinaryWriter(result);
        writer.Write(SummaryCharacter);
        writer.Write(PackBits((15, 5), (0, 15), (475 * 20, 15), (0, 15), (27 * 20, 15)));
        writer.Write((byte)0x8C); // Text, read-only, color.
        writer.Write((byte)0xB1); // Imported font class, layout, no selection, outlines.
        WriteString(writer, "MenuFont_01");
        writer.Write((ushort)(20 * 20));
        writer.Write(new byte[] { 0xD6, 0xCA, 0xA8, 0xFF });
        writer.Write(new byte[9]); // Left alignment, no margins, indent or leading.
        WriteString(writer, "");
        WriteString(writer, " ");
        return result.ToArray();
    }

    static (int Tag, int Length) ReadTag(ReadOnlySpan<byte> source, ref int cursor)
    {
        ushort header = BinaryPrimitives.ReadUInt16LittleEndian(source[cursor..]);
        cursor += 2;
        int length = header & 63;
        if (length == 63)
        {
            length = BinaryPrimitives.ReadInt32LittleEndian(source[cursor..]);
            cursor += 4;
        }
        return (header >> 6, length);
    }

    static void WriteTag(BinaryWriter writer, int tag, byte[] body)
    {
        writer.Write((ushort)((tag << 6) | 63));
        writer.Write(body.Length);
        writer.Write(body);
    }

    static void WriteString(BinaryWriter writer, string value)
    {
        writer.Write(Encoding.UTF8.GetBytes(value));
        writer.Write((byte)0);
    }

    static byte[] PackBits(params (int Value, int Width)[] fields)
    {
        var bytes = new byte[(fields.Sum(field => field.Width) + 7) / 8];
        int offset = 0;
        foreach (var (value, width) in fields)
            for (int bit = width - 1; bit >= 0; bit--, offset++)
                bytes[offset / 8] |= (byte)(((value >> bit) & 1) << (7 - offset % 8));

        return bytes;
    }
}
