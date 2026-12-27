using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Nightclash.Tools.GameData;

/// <summary>
/// The game's save icon, in menu/01_002_fe_saveicon.gfx: it shows for a moment at the top right, right over Battle Royale's match clock
/// (HudTimerLayout), so it moves down, under the clock. Its size and side stay the game's. Same tag format as ScreenLayoutPatch.
/// </summary>
internal static class SaveIconPatch
{
    const string FileName = "01_002_fe_saveicon.gfx";
    const string OriginalSha256 = "A5AC4EF85F4055071014D02221510AC9D010C790A915971F2B02B2208DAE54C5";

    public static void Apply(string unpackedDir, string targetPath)
    {
        byte[] original = File.ReadAllBytes(Path.Combine(unpackedDir, "menu", FileName));
        string hash = Convert.ToHexString(SHA256.HashData(original));
        if (hash != OriginalSha256)
        {
            throw new InvalidDataException($"{FileName} is not the one of game 1.03.3 (SHA-256 {hash}).");
        }

        string menuOut = Directory.CreateDirectory(Path.Combine(targetPath, "menu")).FullName;
        File.WriteAllBytes(Path.Combine(menuOut, FileName), Build(original));
        Console.WriteLine($"menu/{FileName}: the save icon under the match clock");
    }

    static byte[] Build(byte[] original)
    {
        const ushort IconClip = 34; // "AutoSaveIcon": 160 pixels square, shown at 0.4, so 64
        const int MatrixAt = 5; // in its placement: after the flags, the depth and the character
        var place = new StatusScoreboardPatch.Place(1807, 182, 0.4, 0.4); // the game's: 1807, 129

        using var output = new MemoryStream();
        int cursor = 8 + (5 + 4 * (original[8] >> 3) + 7) / 8 + 4; // signature and length, stage rectangle, frame rate and count
        output.Write(original.AsSpan(0, cursor));
        bool moved = false;
        while (cursor < original.Length)
        {
            int start = cursor;
            (int type, Range range) = StatusScoreboardPatch.ReadTag(original, ref cursor);
            ReadOnlySpan<byte> body = original.AsSpan(range);
            if (type == ScreenLayoutPatch.PlaceObject2 && BinaryPrimitives.ReadUInt16LittleEndian(body[3..]) == IconClip)
            {
                int matrixEnd = MatrixAt + StatusScoreboardPatch.MatrixLength(body[MatrixAt..]);
                ScreenLayoutPatch.WriteTag(output, ScreenLayoutPatch.PlaceObject2,
                    [.. body[..MatrixAt], .. StatusScoreboardPatch.Matrix(place), .. body[matrixEnd..]]);
                moved = true;
            }
            else
            {
                output.Write(original.AsSpan(start, cursor - start));
            }
        }
        if (!moved)
        {
            throw new InvalidDataException($"{FileName} does not place clip {IconClip}.");
        }

        byte[] movie = output.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(movie.AsSpan(4), movie.Length);
        return movie;
    }
}
