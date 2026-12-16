using System.Buffers.Binary;
using System.Security.Cryptography;
using Nightclash.Shared;

namespace Nightclash.Tools.GameData;

/// <summary>
/// The K/D scoreboard's fields (StatusScoreboardLayout) added to the Level clip of the player row of the pause menu's Status page,
/// menu/02_070_status.gfx (SCOREBOARD.md §10). The row is one clip the list places three times (Item_0_0 .. Item_2_0), so each row gets them. The fields
/// start empty: the page looks as the game made it until the mod writes them in a match. Same tag format as ScreenLayoutPatch.
/// </summary>
internal static class StatusScoreboardPatch
{
    const string OriginalSha256 = "FB6F0E9E6FFBF5BE85AE8087A23ACD72AD72AA7B04609299E1F75D03C163EDAD";

    const ushort LevelClip = 65; // the row's "Level": Value_1 (the level) and Text_0 ("Lv."); the row (clip 76) places it at 501, 18
    const ushort FirstFreeCharacter = 200; // the original uses 1..111
    const ushort FirstFreeDepth = 30; // the Level clip uses depths 1..2

    public static void Apply(string unpackedDir, string targetPath)
    {
        string file = StatusScoreboardLayout.FileName + ".gfx";
        byte[] original = File.ReadAllBytes(Path.Combine(unpackedDir, "menu", file));
        string hash = Convert.ToHexString(SHA256.HashData(original));
        if (hash != OriginalSha256)
            throw new InvalidDataException($"{file} is not the one of game 1.03.3 (SHA-256 {hash}).");

        string menuOut = Directory.CreateDirectory(Path.Combine(targetPath, "menu")).FullName;
        File.WriteAllBytes(Path.Combine(menuOut, file), Build(original));
        Console.WriteLine($"menu/{file}: {StatusScoreboardLayout.Fields.Length} scoreboard fields in each player row's Level clip");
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

            if (header >> 6 == ScreenLayoutPatch.DefineSprite && BinaryPrimitives.ReadUInt16LittleEndian(body) == LevelClip)
            {
                // Clip: id, frame count, then its own tags. Ours go first, so they are there from its first frame on.
                found = true;
                definitions.WriteTo(output);
                ScreenLayoutPatch.WriteTag(output, ScreenLayoutPatch.DefineSprite, [.. body[..4], .. placements.ToArray(), .. body[4..]]);
            }
            else
            {
                output.Write(original.AsSpan(start, cursor - start));
            }
        }
        if (!found)
            throw new InvalidDataException($"{StatusScoreboardLayout.FileName}.gfx has no clip {LevelClip}.");

        byte[] movie = output.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(movie.AsSpan(4), movie.Length);
        return movie;
    }
}
