using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Nightclash.Shared;

namespace Nightclash.Tools.GameData;

/// <summary>
/// Builds the mod's own screens (ScreenLayouts): new files next to the game's menus, made from the dialogues' side menu with our
/// boxes, textures, pictures and texts added to its "Base" clip, so they fade in and out with it. The game's file itself is not changed.
/// GFx is SWF with another header: tags of (type, length, body), sizes in twips (1/20 pixel). See re/GFX_UI.md §11.
/// </summary>
internal static class ScreenLayoutPatch
{
    const string Original = "03_000_shoptop.gfx";
    const string OriginalSha256 = "9375C8D55FE4964CC133C2D7584019DAA02738424CACBB303BBDF8BD73E6193A";

    // In the pinned movie, sprite 5 draws MENU_In_bg_05 (1588 square) at half size.
    const ushort BackgroundClip = 5;
    const int BackgroundSize = 794;
    const int BaseClip = 21; // the clip named "Base": everything the side menu shows
    const ushort RowText = 12; // the text field of a row
    const int RowTextX = 48; // where a row has it
    const ushort BackgroundDepth = 1, KeyGuideDepth = 5, RowsDepth = 7, TitleDepth = 75; // in "Base"
    const int OffScreen = -5000;
    const int FirstFreeCharacter = 100; // the original uses 1..21
    const int FirstFreeDepth = 100; // in "Base" the original uses up to 75; a higher depth is drawn in front

    const uint PictureColor = 0xFF333333; // under the icon, never seen: a picture without an icon is hidden

    internal const int ShowFrame = 1, PlaceObject2 = 26, DefineShape3 = 32, DefineEditText = 37, DefineSprite = 39, DefineExternalImage2 = 1009;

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
            Console.WriteLine($"menu/{file}: {layout.Boxes.Length} boxes, {layout.Textures.Length} textures, {layout.Pictures.Length} pictures, {layout.Texts.Length} texts, {layout.Animations.Length} animations");
        }
    }

    static byte[] Build(byte[] original, ScreenLayout layout)
    {
        CheckNames(layout);
        using var definitions = new MemoryStream(); // the new characters
        using var placements = new MemoryStream(); // where "Base" shows them
        ushort character = FirstFreeCharacter, depth = FirstFreeDepth;
        ushort halfMask = character++, panel = character++;
        WriteTag(definitions, DefineShape3, Rectangle(halfMask, BackgroundSize, BackgroundSize / 2, 0xFFFFFFFF));
        WriteTag(definitions, DefineSprite, PanelClip(panel, halfMask));
        foreach (BoxShape box in layout.Boxes)
        {
            WriteTag(placements, PlaceObject2, Placement(panel, depth++, box.Name, box.X, box.Y, box));
        }
        var images = new Dictionary<MenuTexture, ushort>();
        foreach (TextureShape shape in layout.Textures)
        {
            if (!images.TryGetValue(shape.Texture, out ushort image))
            {
                image = character++;
                images.Add(shape.Texture, image);
                WriteTag(definitions, DefineExternalImage2, ExternalImage(image, shape.Texture));
            }
            // Only a clip or a text has a name the game finds.
            WriteTag(definitions, DefineSprite, TextureClip(character, image, shape));
            WriteTag(placements, PlaceObject2, Placement(character++, depth++, shape.Name, shape.X, shape.Y));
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
        foreach (AnimatedText text in layout.Animations)
        {
            ushort field = character++;
            ushort still = character++;
            var shape = new TextShape(text.Name, 0, 0, text.Width, text.Size * 3 / 2, text.Size, text.Color, TextAlign.Center);
            WriteTag(definitions, DefineEditText, TextField(field, shape, text.Text));
            WriteTag(definitions, DefineSprite, ArenaBannersPatch.TextClip(still, field, text.Width, text.Size));
            WriteTag(definitions, DefineSprite, AnimationClip(character, still, text));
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
                ReadOnlySpan<byte> clip = layout.Rows == null ? body : MoveSideMenu(body, layout.Rows);
                WriteTag(output, DefineSprite, [.. clip[..4], .. placements.ToArray(), .. clip[4..]]);
            }
            else if (layout.Rows != null && header >> 6 == DefineEditText && BinaryPrimitives.ReadUInt16LittleEndian(body) == RowText)
            {
                var text = new TextShape("", 0, 0, RowsPlace.RowWidth - 2 * RowTextX, 36, 24, Align: TextAlign.Center);
                WriteTag(output, DefineEditText, TextField(RowText, text));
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
    /// "Base" with the rows at their own place, the rows and the key guide in front of our parts, and the side menu's title and background
    /// off the screen: the game still fills them.
    /// </summary>
    static byte[] MoveSideMenu(ReadOnlySpan<byte> clip, RowsPlace rows)
    {
        const ushort InFront = 10000;

        byte[] moved = StatusScoreboardPatch.MoveParts(clip, new Dictionary<ushort, StatusScoreboardPatch.Place>
        {
            [BackgroundDepth] = new(OffScreen, 0),
            [RowsDepth] = new(rows.X, rows.Y),
            [TitleDepth] = new(OffScreen, 0),
        });

        int cursor = 4; // after the clip's id and frame count
        while (cursor < moved.Length)
        {
            (int type, Range range) = StatusScoreboardPatch.ReadTag(moved, ref cursor);
            Span<byte> tag = moved.AsSpan(range);
            if (type != PlaceObject2)
            {
                continue;
            }
            ushort depth = BinaryPrimitives.ReadUInt16LittleEndian(tag[1..]);
            if (depth == KeyGuideDepth || depth == RowsDepth)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(tag[1..], (ushort)(InFront + depth));
            }
        }
        return moved;
    }

    /// <summary>
    /// The game finds a part by a path that is also a format string, so a name is letters and digits only.
    /// </summary>
    static void CheckNames(ScreenLayout layout)
    {
        string[] names = [.. layout.Boxes.Select(box => box.Name), .. layout.Textures.Select(texture => texture.Name), .. layout.Pictures.Select(picture => picture.Name), .. layout.Texts.Select(text => text.Name), .. layout.Animations.Select(text => text.Name)];
        foreach (string name in names)
            if (name.Length == 0 || !name.All(char.IsAsciiLetterOrDigit))
                throw new InvalidDataException($"{layout.FileName}: \"{name}\" is not a valid part name.");
        if (names.Distinct().Count() != names.Length)
            throw new InvalidDataException($"{layout.FileName}: two parts have the same name.");
    }

    // The menu texture has a hard top edge. Show its lower half twice, reflected
    // across the middle. Each mask clips only the next depth inside this sprite.
    static byte[] PanelClip(ushort character, ushort halfMask)
    {
        using var body = new MemoryStream();
        Write16(body, character);
        Write16(body, 1);
        WriteTag(body, PlaceObject2, Placement(halfMask, 1, null, 0, 0, clipDepth: 2));
        WriteTag(body, PlaceObject2, Placement(BackgroundClip, 2, null, 0, BackgroundSize, flipY: true));
        WriteTag(body, PlaceObject2, Placement(halfMask, 3, null, 0, BackgroundSize / 2, clipDepth: 4));
        WriteTag(body, PlaceObject2, Placement(BackgroundClip, 4, null, 0, 0));
        WriteTag(body, ShowFrame, []);
        Write16(body, 0);
        return body.ToArray();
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

    /// <summary>
    /// A clip of one frame that shows a texture at its top left corner, with the shape's size and opacity.
    /// </summary>
    static byte[] TextureClip(ushort character, ushort image, TextureShape shape)
    {
        using var place = new MemoryStream();
        place.WriteByte(0x0E); // has a position, a character and a color change
        Write16(place, 1); // depth
        Write16(place, image);
        place.Write(StatusScoreboardPatch.Matrix(new(0, 0, (double)shape.Width / shape.Texture.Width, (double)shape.Height / shape.Texture.Height)));
        place.Write(Opacity(shape.Opacity));

        using var body = new MemoryStream();
        Write16(body, character);
        Write16(body, 1); // frames
        WriteTag(body, PlaceObject2, place.ToArray());
        WriteTag(body, ShowFrame, []);
        Write16(body, 0); // end
        return body.ToArray();
    }

    /// <summary>
    /// A clip with a frame for each one of the animation, that shows `still` as the marks say. Without a script of its own the game plays it
    /// over and over; the mod stops the ones it plays itself (Nightclash.GameApi.UI.Animation).
    /// </summary>
    static byte[] AnimationClip(ushort character, ushort still, AnimatedText text)
    {
        using var body = new MemoryStream();
        Write16(body, character);
        Write16(body, (ushort)text.FrameCount);
        for (int frame = 0; frame < text.FrameCount; frame++)
        {
            AnimationMark look = GetLook(text.Marks, frame);
            ushort? shown = frame == 0 ? still : null; // after the first frame it only changes
            WriteTag(body, PlaceObject2, ArenaBannersPatch.Placement(1, shown, null, look.MoveX, 0, look.Scale, look.Opacity));
            WriteTag(body, ShowFrame, []);
        }
        Write16(body, 0); // end
        return body.ToArray();
    }

    /// <summary>
    /// How a part looks at a frame: on a mark, or between two.
    /// </summary>
    static AnimationMark GetLook(AnimationMark[] marks, int frame)
    {
        AnimationMark before = marks.Last(mark => mark.Frame <= frame);
        AnimationMark? after = marks.FirstOrDefault(mark => mark.Frame > frame);
        if (after == null)
        {
            return before;
        }
        double part = (double)(frame - before.Frame) / (after.Frame - before.Frame);
        return new AnimationMark
        {
            Frame = frame,
            MoveX = (int)Math.Round(before.MoveX + (after.MoveX - before.MoveX) * part),
            Scale = before.Scale + (after.Scale - before.Scale) * part,
            Opacity = before.Opacity + (after.Opacity - before.Opacity) * part,
        };
    }

    /// <summary>
    /// A texture the game finds by its name, as in the game's own layouts.
    /// </summary>
    static byte[] ExternalImage(ushort character, MenuTexture texture)
    {
        const ushort Tga = 0x0D;

        using var body = new MemoryStream();
        Write16(body, character);
        Write16(body, 0); // the character is a 32-bit number here
        Write16(body, Tga);
        Write16(body, (ushort)texture.Width);
        Write16(body, (ushort)texture.Height);
        WriteCountedName(body, texture.Name);
        WriteCountedName(body, texture.Name + ".tga");
        return body.ToArray();
    }

    /// <summary>
    /// A color change that only makes a part see-through. 1 = as it is.
    /// </summary>
    internal static byte[] Opacity(double opacity)
    {
        const int Size = 10, AsItIs = 256;

        var bits = new BitWriter();
        bits.Unsigned(0b01, 2); // factors only: red, green, blue, opacity
        bits.Unsigned(Size, 4);
        bits.Signed(AsItIs, Size);
        bits.Signed(AsItIs, Size);
        bits.Signed(AsItIs, Size);
        bits.Signed((int)Math.Round(opacity * AsItIs), Size);
        return bits.ToArray();
    }

    internal static byte[] Rectangle(ushort character, int widthPixels, int heightPixels, uint color)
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
        const int LongestSize = 17; // its length is written in 4 bits, less 2: an edge has at most 3276 pixels

        int size = Math.Max(2, BitWriter.SignedSize(length));
        if (size > LongestSize)
        {
            throw new InvalidDataException($"A shape's edge of {Math.Abs(length) / 20} pixels is too long for the file format.");
        }
        bits.Unsigned(0b11, 2); // a straight edge
        bits.Unsigned((uint)(size - 2), 4);
        bits.Unsigned(0, 1); // along one axis
        bits.Unsigned(vertical ? 1u : 0u, 1);
        bits.Signed(length, size);
    }

    internal static byte[] TextField(ushort character, TextShape text, string initialText = "")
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
        WriteName(body, initialText); // empty: the mod writes it
        return body.ToArray();
    }

    internal static byte[] Placement(ushort character, ushort depth, string? name, int x, int y,
        BoxShape? background = null, ushort clipDepth = 0, bool flipY = false)
    {
        using var body = new MemoryStream();
        body.WriteByte((byte)(0x06 | (name is null ? 0 : 0x20) | (clipDepth == 0 ? 0 : 0x40)));
        Write16(body, depth);
        Write16(body, character);
        int size = Math.Max(BitWriter.SignedSize(x * 20), BitWriter.SignedSize(y * 20));
        var bits = new BitWriter();
        int sx = background is null ? 65536 : (int)Math.Round(background.Width * 65536.0 / BackgroundSize);
        int sy = background is null ? 65536 : (int)Math.Round(background.Height * 65536.0 / BackgroundSize);
        if (flipY)
            sy = -sy;
        bool scaled = sx != 65536 || sy != 65536;
        bits.Unsigned(scaled ? 1u : 0u, 1);
        if (scaled)
        {
            int scaleBits = Math.Max(BitWriter.SignedSize(sx), BitWriter.SignedSize(sy));
            bits.Unsigned((uint)scaleBits, 5);
            bits.Signed(sx, scaleBits);
            bits.Signed(sy, scaleBits);
        }
        bits.Unsigned(0, 1); // no rotation
        bits.Unsigned((uint)size, 5);
        bits.Signed(x * 20, size);
        bits.Signed(y * 20, size);
        body.Write(bits.ToArray());
        if (name is not null)
            WriteName(body, name);
        if (clipDepth != 0)
            Write16(body, clipDepth);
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

    internal static void WriteTag(Stream output, int type, byte[] body)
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

    static void WriteCountedName(Stream output, string name)
    {
        output.WriteByte((byte)name.Length);
        output.Write(Encoding.ASCII.GetBytes(name));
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
    internal sealed class BitWriter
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
