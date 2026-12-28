using System.Text.Json;
using Nightclash.Gfx.Writing;
using Nightclash.Shared.UI;
using Nightclash.Shared.UI.Models;

namespace Nightclash.Gfx.Files;

/// <summary>
/// Our UI files on disk: Nightclash.Shared/UI (UI_EDITOR.md).
/// </summary>
public static class UiFolder
{
    /// <summary>
    /// The folder, from the repository's root.
    /// </summary>
    public static string GetPath(string repoRoot)
    {
        return Path.Combine(repoRoot, "Source", "Nightclash.Shared", "UI");
    }

    /// <summary>
    /// Every file, by its path from the folder ("Screens/room.json").
    /// </summary>
    public static SortedDictionary<string, UiFile> GetFiles(string uiFolder)
    {
        var files = new SortedDictionary<string, UiFile>(StringComparer.Ordinal);
        foreach (string path in Directory.EnumerateFiles(uiFolder, "*.json", SearchOption.AllDirectories))
        {
            string name = Path.GetRelativePath(uiFolder, path).Replace('\\', '/');
            using FileStream json = File.OpenRead(path);
            try
            {
                files.Add(name, UiJson.GetFile(json));
            }
            catch (JsonException error)
            {
                throw new InvalidDataException($"UI/{name}: {error.Message}");
            }
        }
        return files;
    }

    /// <summary>
    /// Writes the names of a file's pieces as C# constants. False when they are already there: the file is left alone, so the mod is not built
    /// again for nothing.
    /// </summary>
    public static bool UpdateNames(string uiFolder, string path, UiFile file)
    {
        if (!PieceNames.HasNames(file))
        {
            return false;
        }
        string target = Path.Combine(uiFolder, "Names", PieceNames.GetClassName(Path.GetFileNameWithoutExtension(path)) + ".cs");
        string code = PieceNames.GetCode(file, path);
        if (File.Exists(target) && File.ReadAllText(target) == code)
        {
            return false;
        }
        File.WriteAllText(target, code);
        return true;
    }
}
