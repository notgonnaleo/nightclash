using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Nightclash.Shared;

namespace Nightclash.Tools.GameData;

/// <summary>
/// Builds the mod's own screens (ScreenLayouts): new files next to the game's menus, made from the dialogues' side menu with our
/// boxes, pictures and texts added to its "Base" clip, so they fade in and out with it. The game's file itself is not changed.
/// GFx is SWF with another header: tags of (type, length, body), sizes in twips (1/20 pixel). See re/GFX_UI.md §11.
/// </summary>
internal static class ScreenLayoutPatch
{
    const string Original = "03_000_shoptop.gfx";
    const string OriginalSha256 = "9375C8D55FE4964CC133C2D7584019DAA02738424CACBB303BBDF8BD73E6193A";

    const int BaseClip = 21; // the clip named "Base": everything the side menu shows
    const int FirstFreeCharacter = 100; // the original uses 1..21
    const int FirstFreeDepth = 100; // in "Base" the original uses up to 75; a higher depth is drawn in front

    const uint PictureColor = 0xFF333333; // under the icon, never seen: a picture without an icon is hidden

    const int ShowFrame = 1, PlaceObject2 = 26, DefineShape3 = 32, DefineEditText = 37, DefineSprite = 39;

    public static void Apply(string unpackedDir, string targetPath)
    {
        byte[] original = File.ReadAllBytes(Path.Combine(unpackedDir, "menu", Original));
        string hash = Convert.ToHexString(SHA256.HashData(original));
        if (hash != OriginalSha256)
            throw new InvalidDataException($"{Original} is not the one of game 1.03.3 (SHA-256 {hash}).");

        string menuOut = Directory.CreateDirectory(Path.Combine(targetPath, "menu")).FullName;
        foreach (ScreenLayout layout in ScreenLayouts.All)
        {
            string file = layout.FileName + ".gfx";
            if (File.Exists(Path.Combine(unpackedDir, "menu", file)))
                throw new InvalidDataException($"The game has a {file} of its own.");
            File.WriteAllBytes(Path.Combine(menuOut, file), Build(original, layout));
            Console.WriteLine($"menu/{file}: {layout.Boxes.Length} boxes, {layout.Pictures.Length} pictures, {layout.Texts.Length} texts");
        }
    }

    static byte[] Build(byte[] original, ScreenLayout layout)
    {
        CheckNames(layout);
        using var definitions = new MemoryStream(); // the new characters
        using var placements = new MemoryStream(); // where "Base" shows them
        ushort character = FirstFreeCharacter, depth = FirstFreeDepth;
        foreach (BoxShape box in layout.Boxes)
        {
            // Only a clip or a text has a name the game can find, so a box is a clip too: the mod can hide it.
            ushort shape = character++;
            WriteTag(definitions, DefineShape3, Rectangle(shape, box.Width, box.Height, box.Color));
            WriteTag(definitions, DefineSprite, ClipAround(character, shape));
            WriteTag(placements, PlaceObject2, Placement(character++, depth++, box.Name, box.X, box.Y));
        }
        foreach (PictureShape picture in layout.Pictures)
        {
            // The game repaints the shape inside a clip, so a picture is a clip with one rectangle in it.
            ushort shape = character++;
            WriteTag(definitions, DefineShape3, Rectangle(shape, picture.Width, picture.Height, PictureColor));
            WriteTag(definitions, DefineSprite, ClipAround(character, shape));
            WriteTag(placements, PlaceObject2, Placement(character++, depth++, picture.Name, picture.X, picture.Y));
        }
        foreach (TextShape text in layout.Texts)
        {
            WriteTag(definitions, DefineEditText, TextField(character, text));
            WriteTag(placements, PlaceObject2, Placement(character++, depth++, text.Name, text.X, text.Y));
        }

        using var output = new MemoryStream();
        int cursor = 8 + (5 + 4 * (original[8] >> 3) + 7) / 8 + 4; // signature and length, stage rectangle, frame rate and count
        output.Write(original.AsSpan(0, cursor));
        bool found = false;
        while (cursor < original.Length)
        {
            int start = cursor;
            ushort header = BinaryPrimitives.ReadUInt16LittleEndian(original.AsSpan(cursor));
            cursor += 2;
            int length = header & 63;
            if (length == 63)
            {
                length = BinaryPrimitives.ReadInt32LittleEndian(original.AsSpan(cursor));
                cursor += 4;
            }
            ReadOnlySpan<byte> body = original.AsSpan(cursor, length);
            cursor += length;

            if (header >> 6 == DefineSprite && BinaryPrimitives.ReadUInt16LittleEndian(body) == BaseClip)
            {
                // Clip: id, frame count, then its own tags. Ours go first, so they are there from its first frame on.
                found = true;
                definitions.WriteTo(output);
                WriteTag(output, DefineSprite, [.. body[..4], .. placements.ToArray(), .. body[4..]]);
            }
            else
            {
                output.Write(original.AsSpan(start, cursor - start));
            }
        }
        if (!found)
            throw new InvalidDataException($"{Original} has no clip {BaseClip}.");

        byte[] movie = output.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(movie.AsSpan(4), movie.Length);
        return movie;
    }

    /// <summary>
    /// The game finds a part by a path that is also a format string, so a name is letters and digits only.
    /// </summary>
    static void CheckNames(ScreenLayout layout)
    {
        string[] names = [.. layout.Boxes.Select(box => box.Name), .. layout.Pictures.Select(picture => picture.Name), .. layout.Texts.Select(text => text.Name)];
        foreach (string name in names)
            if (name.Length == 0 || !name.All(char.IsAsciiLetterOrDigit))
                throw new InvalidDataException($"{layout.FileName}: \"{name}\" is not a valid part name.");
        if (names.Distinct().Count() != names.Length)
            throw new InvalidDataException($"{layout.FileName}: two parts have the same name.");
    }

    /// <summary>
    /// A clip of one frame that shows `shape` at its top left corner.
    /// </summary>
    static byte[] ClipAround(ushort character, ushort shape)
    {
        using var body = new MemoryStream();
        Write16(body, character);
        Write16(body, 1); // frames
        using var place = new MemoryStream();
        place.WriteByte(0x06); // has a position and a character
        Write16(place, 1); // depth
        Write16(place, shape);
        place.WriteByte(0); // at 0, 0
        WriteTag(body, PlaceObject2, place.ToArray());
        WriteTag(body, ShowFrame, []);
        Write16(body, 0); // end
        return body.ToArray();
    }

    static byte[] Rectangle(ushort character, int widthPixels, int heightPixels, uint color)
    {
        int width = widthPixels * 20, height = heightPixels * 20;
        using var body = new MemoryStream();
        Write16(body, character);
        body.Write(Bounds(width, height));
        body.WriteByte(1); // one fill style
        body.WriteByte(0); // solid
        WriteColor(body, color);
        body.WriteByte(0); // no line style

        var bits = new BitWriter();
        bits.Unsigned(1, 4); // bits of a fill style number
        bits.Unsigned(0, 4); // bits of a line style number
        bits.Unsigned(0b000010, 6); // style change: fill style 0, no move (the pen starts at 0, 0)
        bits.Unsigned(1, 1);
        Edge(bits, vertical: false, width);
        Edge(bits, vertical: true, height);
        Edge(bits, vertical: false, -width);
        Edge(bits, vertical: true, -height);
        bits.Unsigned(0, 6); // end
        body.Write(bits.ToArray());
        return body.ToArray();
    }

    static void Edge(BitWriter bits, bool vertical, int length)
    {
        int size = Math.Max(2, BitWriter.SignedSize(length));
        bits.Unsigned(0b11, 2); // a straight edge
        bits.Unsigned((uint)(size - 2), 4);
        bits.Unsigned(0, 1); // along one axis
        bits.Unsigned(vertical ? 1u : 0u, 1);
        bits.Signed(length, size);
    }

    static byte[] TextField(ushort character, TextShape text)
    {
        using var body = new MemoryStream();
        Write16(body, character);
        body.Write(Bounds(text.Width * 20, text.Height * 20));
        body.WriteByte(0xEC); // has a text and a color; wraps, several lines, read only
        body.WriteByte(0xB1); // font by class name, has a layout, not selectable, the font's outlines
        WriteName(body, "MenuFont_01");
        Write16(body, (ushort)(text.Size * 20));
        WriteColor(body, text.Color);
        body.WriteByte((byte)text.Align);
        body.Write(new byte[8]); // margins, indent, leading
        WriteName(body, ""); // variable
        WriteName(body, ""); // the text: the mod writes it
        return body.ToArray();
    }

    static byte[] Placement(ushort character, ushort depth, string name, int x, int y)
    {
        using var body = new MemoryStream();
        body.WriteByte(0x26); // has a name, a position and a character
        Write16(body, depth);
        Write16(body, character);
        int size = Math.Max(BitWriter.SignedSize(x * 20), BitWriter.SignedSize(y * 20));
        var bits = new BitWriter();
        bits.Unsigned(0, 2); // no scale, no rotation
        bits.Unsigned((uint)size, 5);
        bits.Signed(x * 20, size);
        bits.Signed(y * 20, size);
        body.Write(bits.ToArray());
        WriteName(body, name);
        return body.ToArray();
    }

    static byte[] Bounds(int width, int height)
    {
        int size = Math.Max(BitWriter.SignedSize(width), BitWriter.SignedSize(height));
        var bits = new BitWriter();
        bits.Unsigned((uint)size, 5);
        bits.Signed(0, size);
        bits.Signed(width, size);
        bits.Signed(0, size);
        bits.Signed(height, size);
        return bits.ToArray();
    }

    static void WriteTag(Stream output, int type, byte[] body)
    {
        Write16(output, (ushort)(type << 6 | 63));
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, body.Length);
        output.Write(length);
        output.Write(body);
    }

    static void Write16(Stream output, ushort value)
    {
        output.WriteByte((byte)value);
        output.WriteByte((byte)(value >> 8));
    }

    static void WriteName(Stream output, string name)
    {
        output.Write(Encoding.ASCII.GetBytes(name));
        output.WriteByte(0);
    }

    static void WriteColor(Stream output, uint argb)
    {
        output.WriteByte((byte)(argb >> 16));
        output.WriteByte((byte)(argb >> 8));
        output.WriteByte((byte)argb);
        output.WriteByte((byte)(argb >> 24));
    }

    /// <summary>
    /// SWF's bit fields: highest bit first, and the last byte filled with zeros.
    /// </summary>
    sealed class BitWriter
    {
        readonly List<byte> bytes = [];
        int used;

        public static int SignedSize(int value) => 33 - System.Numerics.BitOperations.LeadingZeroCount((uint)(value < 0 ? ~value : value));

        public void Signed(int value, int size) => Unsigned((uint)value, size);

        public void Unsigned(uint value, int size)
        {
            for (int bit = size - 1; bit >= 0; bit--)
            {
                if (used++ % 8 == 0)
                    bytes.Add(0);
                if ((value >> bit & 1) != 0)
                    bytes[^1] |= (byte)(0x80 >> (used - 1) % 8);
            }
        }

        public byte[] ToArray() => [.. bytes];
    }
}
