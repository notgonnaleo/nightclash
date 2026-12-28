using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;

namespace Nightclash.Tools.GameData;

/// <summary>
/// The letters of the game's menus, as a font file a browser can use. JPEXS takes them out of the game's font file.
/// </summary>
internal static class MenuFont
{
    /// <summary>
    /// Where JPEXS is on this PC (Documentation/Tools/jpexs-ffdec.md).
    /// </summary>
    private const string JpexsPath = @"Z:\Tools\FFDJPEXS\ffdec-cli.exe";

    /// <summary>
    /// Writes the font to `target`. False without JPEXS: only the editor's preview needs it.
    /// </summary>
    public static bool WriteFont(string unpackedDir, string target)
    {
        const int LongestMs = 60_000;

        if (!File.Exists(JpexsPath))
        {
            return false;
        }
        string font = Path.Combine(unpackedDir, "font", "eu_std", "font.gfx");
        string output = Directory.CreateTempSubdirectory("nightclash-font").FullName;
        try
        {
            var start = new ProcessStartInfo(JpexsPath) { CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in (string[])["-format", "font:ttf", "-export", "font", output, font])
            {
                start.ArgumentList.Add(argument);
            }
            using Process jpexs = Process.Start(start)!;
            jpexs.OutputDataReceived += (_, _) => { }; // read, so it never waits for us
            jpexs.ErrorDataReceived += (_, _) => { };
            jpexs.BeginOutputReadLine();
            jpexs.BeginErrorReadLine();
            if (!jpexs.WaitForExit(LongestMs))
            {
                jpexs.Kill(entireProcessTree: true);
                return false;
            }
            string? written = Directory.EnumerateFiles(output, "*.ttf", SearchOption.AllDirectories).FirstOrDefault();
            if (written == null)
            {
                return false;
            }
            byte[] letters = File.ReadAllBytes(written);
            UpdateLetterList(letters);
            File.WriteAllBytes(target, letters);
            return true;
        }
        finally
        {
            Directory.Delete(output, recursive: true);
        }
    }

    /// <summary>
    /// Writes the font's list of letters ("cmap": which drawing is each letter) in another form, in the same place. JPEXS writes it in a form
    /// that holds 64 KB at most, and this font's is larger, so browsers refuse the file.
    /// </summary>
    private static void UpdateLetterList(byte[] font)
    {
        const int TableEntrySize = 16; // name, checksum, place, length: 4 bytes each, from byte 12 on
        const int UnicodeStart = 12; // one list only, right after the table's header
        const int GroupSize = 12;

        int tables = ReadShort(font, 4);
        int entry = Enumerable.Range(0, tables).Select(index => 12 + index * TableEntrySize).First(at => Encoding.ASCII.GetString(font, at, 4) == "cmap");
        int table = BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(entry + 8));
        int length = BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(entry + 12));
        int list = table + BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(table + 8));
        if (ReadShort(font, table + 2) != 1 || ReadShort(font, list) != 4)
        {
            return; // another JPEXS, which writes it in another way
        }

        // The old form: parts of the alphabet, each with its first and last letter and where its drawings' numbers are.
        List<(int Letter, int Drawing)> letters = [];
        int parts = ReadShort(font, list + 6) / 2;
        int lasts = list + 14;
        int firsts = lasts + parts * 2 + 2;
        int steps = firsts + parts * 2;
        int places = steps + parts * 2;
        for (int part = 0; part < parts; part++)
        {
            int first = ReadShort(font, firsts + part * 2);
            int step = ReadShort(font, steps + part * 2);
            int place = ReadShort(font, places + part * 2);
            for (int letter = first; letter <= ReadShort(font, lasts + part * 2) && letter < 0xFFFF; letter++)
            {
                int drawing = place == 0 ? letter + step : ReadShort(font, places + part * 2 + place + (letter - first) * 2);
                if (drawing != 0)
                {
                    letters.Add((letter, drawing & 0xFFFF));
                }
            }
        }

        // The new form (12): a group for each letter.
        int newLength = UnicodeStart + 16 + letters.Count * GroupSize;
        if (newLength > length)
        {
            throw new InvalidDataException("the game's font has more letters than expected");
        }
        Span<byte> bytes = font.AsSpan(table, length);
        bytes.Clear();
        BinaryPrimitives.WriteUInt16BigEndian(bytes[2..], 1);
        BinaryPrimitives.WriteUInt16BigEndian(bytes[4..], 3); // Windows, all of Unicode
        BinaryPrimitives.WriteUInt16BigEndian(bytes[6..], 10);
        BinaryPrimitives.WriteInt32BigEndian(bytes[8..], UnicodeStart);
        BinaryPrimitives.WriteUInt16BigEndian(bytes[12..], 12);
        BinaryPrimitives.WriteInt32BigEndian(bytes[16..], 16 + letters.Count * GroupSize);
        BinaryPrimitives.WriteInt32BigEndian(bytes[24..], letters.Count);
        for (int index = 0; index < letters.Count; index++)
        {
            Span<byte> group = bytes[(28 + index * GroupSize)..];
            BinaryPrimitives.WriteInt32BigEndian(group, letters[index].Letter);
            BinaryPrimitives.WriteInt32BigEndian(group[4..], letters[index].Letter);
            BinaryPrimitives.WriteInt32BigEndian(group[8..], letters[index].Drawing);
        }
        BinaryPrimitives.WriteInt32BigEndian(font.AsSpan(entry + 12), newLength);
    }

    private static int ReadShort(byte[] bytes, int at)
    {
        return BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(at));
    }
}
