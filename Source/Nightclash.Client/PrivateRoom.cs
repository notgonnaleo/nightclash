using System.Text.RegularExpressions;

namespace Nightclash;

internal static class PrivateRoom
{
    private const string Comment = "# Private room (set in the launcher): players with the same code meet only each other. Empty = public matchmaking.";
    private static readonly Regex Key = new(@"^\s*private_code\s*=", RegexOptions.CultureInvariant);

    public static string Normalize(string code)
    {
        code = code.Trim().ToLowerInvariant();
        if (code.Length > 32 || code.Any(c => !(c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_')))
            throw new ArgumentException("Use up to 32 letters, digits, hyphens or underscores.");
        return code;
    }

    public static string Read(string text)
    {
        foreach (string line in text.Replace("\r\n", "\n").Split('\n'))
        {
            if (line.TrimStart().StartsWith('[')) break;
            if (!Key.IsMatch(line)) continue;
            string value = line[(line.IndexOf('=') + 1)..].Split('#')[0].Trim();
            if (value.Length < 2 || (value[0] != '"' && value[0] != '\'') || value[^1] != value[0]) return "";
            try { return Normalize(value[1..^1]); }
            catch (ArgumentException) { return ""; }
        }
        return "";
    }

    public static string Write(string text, string code)
    {
        code = Normalize(code);
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        if (lines.Count > 0 && lines[^1] == "") lines.RemoveAt(lines.Count - 1);
        int table = lines.FindIndex(line => line.TrimStart().StartsWith('['));
        if (table < 0) table = lines.Count;
        for (int i = table - 1; i >= 0; i--)
        {
            if (Key.IsMatch(lines[i])) lines.RemoveAt(i);
            else if (lines[i].Trim() == Comment)
            {
                lines.RemoveAt(i);
                if (i > 0 && string.IsNullOrWhiteSpace(lines[i - 1])) { lines.RemoveAt(i - 1); i--; }
            }
        }
        table = lines.FindIndex(line => line.TrimStart().StartsWith('['));
        if (table < 0) table = lines.Count;
        int lastKey = table == 0 ? -1 : lines.FindLastIndex(table - 1, table, line => !string.IsNullOrWhiteSpace(line) && !line.TrimStart().StartsWith('#'));
        int insert = lastKey + 1;
        if (insert > 0) lines.Insert(insert++, "");
        lines.Insert(insert++, Comment);
        lines.Insert(insert, $"private_code = \"{code}\"");
        return string.Join('\n', lines) + "\n";
    }
}
