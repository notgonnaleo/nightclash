using System.Buffers.Binary;
using System.Security.Cryptography;
using Nightclash.Shared;

namespace Nightclash.Tools.GameData;

/// <summary>
/// The pause menu's Status page as the K/D scoreboard (SCOREBOARD.md §10, mockup re/mockups/scoreboard-status.html), in
/// menu/02_070_status.gfx:
/// - the scoreboard's fields (StatusScoreboardLayout) in the Level clip of the player row. The row is one clip the list places three
///   times (Item_0_0 .. Item_2_0), so each row gets them. They start empty: the mod writes them in a match.
/// - compact rows: the rows stand RowSpacing apart instead of 236 pixels, and the row's frame, highlight, portrait and colour bar
///   are scaled to that height.
/// - no equipment grids: the two grids of slot icons that sit under the rows are moved off the screen (the game still fills them).
/// The page has this shape in and out of a match. Same tag format as ScreenLayoutPatch.
/// </summary>
internal static class StatusScoreboardPatch
{
    const string OriginalSha256 = "FB6F0E9E6FFBF5BE85AE8087A23ACD72AD72AA7B04609299E1F75D03C163EDAD";

    const ushort LevelClip = 65; // the row's "Level": Value_1 (the level) and Text_0 ("Lv."); the row places it at 501, 18
    const ushort RowClip = 76; // the player row: BackFrame, Cursor, PlatformId, Level, PlayerName, HeroIcon, PlayerColorBar
    const ushort ListClip = 110; // places the three rows and the two equipment grids
    const ushort FirstFreeCharacter = 200; // the original uses 1..111
    const ushort FirstFreeDepth = 30; // the Level clip uses depths 1..2

    const int RowSpacing = 74; // a row is 65 pixels high once scaled
    const int OffScreen = -5000;

    /// <summary>A placement's new position and scale.</summary>
    internal readonly record struct Place(int X, int Y, double ScaleX = 1, double ScaleY = 1);

    /// <summary>The row clip's parts, by depth (the same depth in every frame, also in its "Grayout" frames).</summary>
    static readonly Dictionary<ushort, Place> RowParts = new()
    {
        [1] = new(112, 6, 1, 0.75), // BackFrame, 172 x 79 -> 59 high
        [3] = new(106, 0, 1, 0.31), // Cursor, the frame and highlight, 454 x 210 -> 65 high
        [14] = new(118, 9, 0.75, 0.75), // HeroIcon, 62 square -> 47
        [16] = new(100, 8, 1, 0.75), // PlayerColorBar, 3 x 76 -> 57 high
    };

    /// <summary>The list clip's parts, by depth.</summary>
    static readonly Dictionary<ushort, Place> ListParts = new()
    {
        [1] = new(-6, 2 * RowSpacing), // Item_2_0
        [18] = new(-6, RowSpacing), // Item_1_0
        [52] = new(OffScreen, 68), // EquipListBase
        [141] = new(OffScreen, 68), // EquipList
    };

    public static void Apply(string unpackedDir, string targetPath)
    {
        string file = StatusScoreboardLayout.FileName + ".gfx";
        byte[] original = File.ReadAllBytes(Path.Combine(unpackedDir, "menu", file));
        string hash = Convert.ToHexString(SHA256.HashData(original));
        if (hash != OriginalSha256)
            throw new InvalidDataException($"{file} is not the one of game 1.03.3 (SHA-256 {hash}).");

        string menuOut = Directory.CreateDirectory(Path.Combine(targetPath, "menu")).FullName;
        File.WriteAllBytes(Path.Combine(menuOut, file), Build(original));
        Console.WriteLine($"menu/{file}: compact rows with {StatusScoreboardLayout.Fields.Length} scoreboard fields, no equipment grids");
    }

    static byte[] Build(byte[] original)
    {
        using var definitions = new MemoryStream();
        using var placements = new MemoryStream();
        ushort character = FirstFreeCharacter, depth = FirstFreeDepth;
        foreach (TextShape text in StatusScoreboardLayout.Fields)
        {
            ScreenLayoutPatch.WriteTag(definitions, ScreenLayoutPatch.DefineEditText, ScreenLayoutPatch.TextField(character, text));
            ScreenLayoutPatch.WriteTag(placements, ScreenLayoutPatch.PlaceObject2, ScreenLayoutPatch.Placement(character++, depth++, text.Name, text.X, text.Y));
        }

        using var output = new MemoryStream();
        int cursor = 8 + (5 + 4 * (original[8] >> 3) + 7) / 8 + 4; // signature and length, stage rectangle, frame rate and count
        output.Write(original.AsSpan(0, cursor));
        var found = new HashSet<ushort>();
        while (cursor < original.Length)
        {
            int start = cursor;
            (int type, Range range) = ReadTag(original, ref cursor);
            ReadOnlySpan<byte> body = original.AsSpan(range);
            ushort id = type == ScreenLayoutPatch.DefineSprite ? BinaryPrimitives.ReadUInt16LittleEndian(body) : (ushort)0;

            if (type == ScreenLayoutPatch.DefineSprite && id == LevelClip)
            {
                // Clip: id, frame count, then its own tags. Ours go first, so they are there from its first frame on.
                definitions.WriteTo(output);
                ScreenLayoutPatch.WriteTag(output, ScreenLayoutPatch.DefineSprite, [.. body[..4], .. placements.ToArray(), .. body[4..]]);
            }
            else if (type == ScreenLayoutPatch.DefineSprite && id == RowClip)
            {
                ScreenLayoutPatch.WriteTag(output, ScreenLayoutPatch.DefineSprite, MoveParts(body, RowParts));
            }
            else if (type == ScreenLayoutPatch.DefineSprite && id == ListClip)
            {
                ScreenLayoutPatch.WriteTag(output, ScreenLayoutPatch.DefineSprite, MoveParts(body, ListParts));
            }
            else
            {
                output.Write(original.AsSpan(start, cursor - start));
                continue;
            }
            found.Add(id);
        }
        foreach (ushort clip in new[] { LevelClip, RowClip, ListClip })
            if (!found.Contains(clip))
                throw new InvalidDataException($"{StatusScoreboardLayout.FileName}.gfx has no clip {clip}.");

        byte[] movie = output.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(movie.AsSpan(4), movie.Length);
        return movie;
    }

    /// <summary>The tag at `cursor`: its type and where its body is; `cursor` moves past it.</summary>
    internal static (int Type, Range Body) ReadTag(byte[] data, ref int cursor)
    {
        ushort header = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(cursor));
        cursor += 2;
        int length = header & 63;
        if (length == 63)
        {
            length = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(cursor));
            cursor += 4;
        }
        var body = new Range(cursor, cursor + length);
        cursor += length;
        return (header >> 6, body);
    }

    /// <summary>
    /// A clip with the matrix of every placement at a depth in `moves` replaced (in every frame where one is given); the rest of
    /// each tag (character, colour, name) is kept as it is.
    /// </summary>
    internal static byte[] MoveParts(ReadOnlySpan<byte> clip, Dictionary<ushort, Place> moves)
    {
        byte[] tags = clip[4..].ToArray();
        using var body = new MemoryStream();
        body.Write(clip[..4]); // id, frame count
        int cursor = 0;
        int moved = 0;
        while (cursor < tags.Length)
        {
            int start = cursor;
            (int type, Range range) = ReadTag(tags, ref cursor);
            ReadOnlySpan<byte> tag = tags.AsSpan(range);
            const byte HasCharacter = 0x02, HasMatrix = 0x04;
            if (type == ScreenLayoutPatch.PlaceObject2 && (tag[0] & HasMatrix) != 0
                && moves.TryGetValue(BinaryPrimitives.ReadUInt16LittleEndian(tag[1..]), out Place place))
            {
                int matrixAt = 3 + ((tag[0] & HasCharacter) != 0 ? 2 : 0);
                int matrixEnd = matrixAt + MatrixLength(tag[matrixAt..]);
                ScreenLayoutPatch.WriteTag(body, ScreenLayoutPatch.PlaceObject2, [.. tag[..matrixAt], .. Matrix(place), .. tag[matrixEnd..]]);
                moved++;
            }
            else
            {
                body.Write(tags.AsSpan(start, cursor - start));
            }
        }
        if (moved < moves.Count)
            throw new InvalidDataException($"clip {BinaryPrimitives.ReadUInt16LittleEndian(clip)}: only {moved} of {moves.Count} parts found to move.");
        return body.ToArray();
    }

    /// <summary>
    /// SWF MATRIX: has scale (1 bit) [bits (5), x, y as 16.16], has rotation (1) [bits (5), two values], bits (5), x, y in twips;
    /// whole bytes.
    /// </summary>
    internal static byte[] Matrix(Place place)
    {
        int sx = (int)Math.Round(place.ScaleX * 65536), sy = (int)Math.Round(place.ScaleY * 65536);
        int x = place.X * 20, y = place.Y * 20;
        var bits = new ScreenLayoutPatch.BitWriter();
        bool scaled = sx != 65536 || sy != 65536;
        bits.Unsigned(scaled ? 1u : 0u, 1);
        if (scaled)
        {
            int scaleBits = Math.Max(ScreenLayoutPatch.BitWriter.SignedSize(sx), ScreenLayoutPatch.BitWriter.SignedSize(sy));
            bits.Unsigned((uint)scaleBits, 5);
            bits.Signed(sx, scaleBits);
            bits.Signed(sy, scaleBits);
        }
        bits.Unsigned(0, 1); // no rotation
        int size = Math.Max(ScreenLayoutPatch.BitWriter.SignedSize(x), ScreenLayoutPatch.BitWriter.SignedSize(y));
        bits.Unsigned((uint)size, 5);
        bits.Signed(x, size);
        bits.Signed(y, size);
        return bits.ToArray();
    }

    /// <summary>
    /// How many bytes the MATRIX at the start of `data` takes.
    /// </summary>
    internal static int MatrixLength(ReadOnlySpan<byte> data)
    {
        int bit = 0;
        uint Read(ReadOnlySpan<byte> bytes, int count)
        {
            uint value = 0;
            for (int index = 0; index < count; index++, bit++)
                value = value << 1 | (uint)(bytes[bit / 8] >> (7 - bit % 8) & 1);
            return value;
        }
        void Skip(int size) => bit += size; // after reading the size: `bit += Read(..)` would add to the old position
        if (Read(data, 1) == 1)
            Skip(2 * (int)Read(data, 5));
        if (Read(data, 1) == 1)
            Skip(2 * (int)Read(data, 5));
        Skip(2 * (int)Read(data, 5));
        return (bit + 7) / 8;
    }
}
