using System.Text;
using Nightclash.Shared.UI.Models;

namespace Nightclash.Gfx.Writing;

/// <summary>
/// Writes the names of a UI file's pieces as C# constants, so a piece renamed in the file and not in the mod is an error when compiling.
/// </summary>
public static class PieceNames
{
    /// <summary>
    /// The name of the class for a file: "match-clock" is MatchClockNames.
    /// </summary>
    public static string GetClassName(string fileName)
    {
        return string.Concat(fileName.Split('-').Select(word => char.ToUpperInvariant(word[0]) + word[1..])) + "Names";
    }

    /// <summary>
    /// Whether the mod can look for anything in the file. One that only moves pieces of the game needs no class.
    /// </summary>
    public static bool HasNames(UiFile file)
    {
        return file is ScreenFile || GetPieces(file).Any(piece => piece.Name != null);
    }

    /// <summary>
    /// The class's code. `path` is the file from the UI folder ("Screens/room.json"). Throws when two constants would have one name.
    /// </summary>
    public static string GetCode(UiFile file, string path)
    {
        string fileName = Path.GetFileNameWithoutExtension(path);
        var code = new StringBuilder();
        code.Append("// Written by \"Nightclash.Tools gamedata\". Change the JSON, not this file.\n");
        code.Append("namespace Nightclash.Shared.UI.Names;\n\n");
        code.Append($"/// <summary>\n/// The names of the pieces in UI/{path}.\n/// </summary>\n");
        code.Append($"public static class {GetClassName(fileName)}\n{{\n");
        var members = new HashSet<string>();
        if (file is ScreenFile)
        {
            members.Add("File");
            code.Append($"    public const string File = \"{fileName}\";\n");
        }
        foreach (Piece piece in GetPieces(file))
        {
            AddNames(code, members, piece, "", "", isRepeated: false);
        }
        code.Append("}\n");
        return code.ToString().Replace("\n", "\r\n");
    }

    private static IEnumerable<Piece> GetPieces(UiFile file)
    {
        return file switch
        {
            ScreenFile screen => screen.Pieces,
            ChangeFile change => change.Add.SelectMany(added => added.Pieces),
            BannerFile banner => banner.Pieces,
            _ => [],
        };
    }

    /// <summary>
    /// A constant for a piece, or a method that takes the copy's number in a repeated group.
    /// </summary>
    private static void AddNames(StringBuilder code, HashSet<string> members, Piece piece, string member, string path, bool isRepeated)
    {
        if (piece.Name == null)
        {
            return;
        }
        member += piece.Name;
        path += piece.Name;
        if (piece is GroupPiece { Repeat: not null } group)
        {
            isRepeated = true;
            path += "{copy}";
            AddMember($"{member}Count");
            code.Append($"\n    public const int {member}Count = {group.Repeat.Count};\n");
        }
        AddMember(isRepeated ? $"Get{member}" : member);
        code.Append(isRepeated
            ? $"\n    public static string Get{member}(int copy)\n    {{\n        return $\"{path}\";\n    }}\n"
            : $"    public const string {member} = \"{path}\";\n");
        if (piece is GroupPiece parent)
        {
            foreach (Piece child in parent.Pieces)
            {
                AddNames(code, members, child, member, path + "/", isRepeated);
            }
        }

        void AddMember(string name)
        {
            if (!members.Add(name))
            {
                throw new InvalidDataException($"the name \"{path}\" cannot be used: the constant {name} already exists");
            }
        }
    }
}
