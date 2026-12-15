using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using SoulsFormats;

namespace Nightclash.Tools.GameData;

/// <summary>
/// The Battle Royale hawk crossing line (re/PROJECT_SCOPE.md §2): every start-hawk route of Limveld
/// (map\mapstudio\m60_00_00_99.msb.dcx) gets the same three points, so every player's start ride flies one straight diagonal
/// across the map. The mod (HawkRideService) turns the start ride into a tree-hawk ride that cruises this route and lets the
/// player leave it anywhere. In-place float edits: the file keeps its size. The file is shared by every expedition, so the
/// vanilla cards fly this line too (as in the Rust build).
/// Each start route is an MSB event of type 25 named 出撃ルート ("sortie route"); the ones marked 不使用 ("unused") are left.
/// </summary>
public static class HawkRoutePatch
{
    const string FileName = @"map\mapstudio\m60_00_00_99.msb.dcx";
    const string OriginalSha256 = "7338A794A4FF79C02B65D378607B1F0874BDF2ED1FC4885002432414B5B9EA9C";

    /// <summary>
    /// Start, waypoint, end in the m60_00_00_99 frame: diagonal "B" (Leonardo 2026-10-22: the longer and higher one), heights
    /// over every map variant. 2-point routes (network test) take the start and the end.
    /// </summary>
    static readonly Vector3[] Line = [new(858, 210, 678), new(512, 250, 1024), new(166, 448, 1370)];

    const int RouteEventType = 25;
    const string RouteName = "出撃ルート";
    const string UnusedMark = "不使用";

    public static void Apply(string unpackedDir, string outputDir)
    {
        string input = Path.Combine(unpackedDir, FileName);
        byte[] original = File.ReadAllBytes(input);
        string hash = Convert.ToHexString(SHA256.HashData(original));
        if (!hash.Equals(OriginalSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{FileName}: hash {hash} is not the pinned game 1.03.3 file");

        byte[] raw = DCX.Decompress(original, out DCX.Type compression).ToArray();
        var sections = ReadSections(raw);
        long[] points = sections["POINT_PARAM_ST"];

        var routes = new List<(string Name, List<int> Points)>();
        var uses = new Dictionary<int, int>();
        foreach (long entry in sections["EVENT_PARAM_ST"])
        {
            if (BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan((int)entry + 0x0C)) != RouteEventType)
                continue;

            long typeData = entry + BinaryPrimitives.ReadInt64LittleEndian(raw.AsSpan((int)entry + 0x20));
            var indices = new List<int>();
            for (int k = 0; k < 64; k++)
            {
                short index = BinaryPrimitives.ReadInt16LittleEndian(raw.AsSpan((int)typeData + 0x10 + 2 * k));
                if (index < 0)
                    break;
                indices.Add(index);
                uses[index] = uses.GetValueOrDefault(index) + 1;
            }

            string name = ReadName(raw, entry + BinaryPrimitives.ReadInt64LittleEndian(raw.AsSpan((int)entry)));
            if (name.Contains(RouteName) && !name.Contains(UnusedMark))
                routes.Add((name, indices));
        }

        foreach ((string name, List<int> indices) in routes)
        {
            if (indices.Count is not (2 or 3))
                throw new InvalidDataException($"{FileName}: route {name} has {indices.Count} points, expected 2 or 3");
            if (indices.Any(i => uses[i] > 1))
                throw new InvalidDataException($"{FileName}: route {name} shares a point with another route");

            Vector3[] line = indices.Count == 3 ? Line : [Line[0], Line[2]];
            for (int k = 0; k < indices.Count; k++)
            {
                Span<byte> position = raw.AsSpan((int)points[indices[k]] + 0x14, 12);
                BinaryPrimitives.WriteSingleLittleEndian(position, line[k].X);
                BinaryPrimitives.WriteSingleLittleEndian(position[4..], line[k].Y);
                BinaryPrimitives.WriteSingleLittleEndian(position[8..], line[k].Z);
            }
        }

        string output = Path.Combine(outputDir, FileName);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        ExpeditionBotPatch.Write(unpackedDir, output, DCX.Compress(raw, compression).ToArray());
        Console.WriteLine($"{FileName}: {routes.Count} start routes now fly the crossing line");
    }

    /// <summary>
    /// The MSB's parameter sections by name, each the file offsets of its entries (the last offset of a section's list is the
    /// next section).
    /// </summary>
    static Dictionary<string, long[]> ReadSections(byte[] raw)
    {
        var sections = new Dictionary<string, long[]>();
        long offset = 0x10;
        while (offset != 0 && offset < raw.Length)
        {
            int count = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan((int)offset + 4));
            long nameOffset = BinaryPrimitives.ReadInt64LittleEndian(raw.AsSpan((int)offset + 8));
            var offsets = new long[count];
            for (int k = 0; k < count; k++)
                offsets[k] = BinaryPrimitives.ReadInt64LittleEndian(raw.AsSpan((int)offset + 16 + 8 * k));
            sections[ReadName(raw, nameOffset)] = offsets[..^1];
            offset = offsets[^1];
        }
        return sections;
    }

    static string ReadName(byte[] raw, long offset)
    {
        int end = (int)offset;
        while (raw[end] != 0 || raw[end + 1] != 0)
            end += 2;
        return Encoding.Unicode.GetString(raw, (int)offset, end - (int)offset);
    }
}
