using System.Text.Json;
using Nightclash.Gfx.Models;
using Nightclash.Gfx.Writing;
using Nightclash.Shared.UI;
using Nightclash.Shared.UI.Models;

namespace Nightclash.Tools.GameData;

/// <summary>
/// Our UI files (Nightclash.Shared/UI, UI_EDITOR.md): makes the game's layout files from them, and the names the mod uses.
/// </summary>
internal static class UiFiles
{
    /// <summary>
    /// Every file, by its path from the UI folder ("Screens/room.json").
    /// </summary>
    public static SortedDictionary<string, UiFile> GetAll(string repoRoot)
    {
        string uiDir = GetFolder(repoRoot);
        var files = new SortedDictionary<string, UiFile>(StringComparer.Ordinal);
        foreach (string path in Directory.EnumerateFiles(uiDir, "*.json", SearchOption.AllDirectories))
        {
            string name = Path.GetRelativePath(uiDir, path).Replace('\\', '/');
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

    public static void Apply(string repoRoot, string unpackedDir, string targetPath)
    {
        string menuDir = Path.Combine(unpackedDir, "menu");
        string menuOut = Directory.CreateDirectory(Path.Combine(targetPath, "menu")).FullName;
        SortedDictionary<string, UiFile> files = GetAll(repoRoot);
        Dictionary<string, TextureSize> textures = CommonTextures.GetSizes(menuDir);

        // Several of our files can change the same file of the game.
        Parallel.ForEach(files.GroupBy(file => file.Value.File), group =>
        {
            string[] names = [.. group.Select(file => file.Key)];
            string shown = string.Join(", ", names.Select(name => $"UI/{name}"));
            try
            {
                byte[] made = GetGameFile([.. group.Select(file => file.Value)], menuDir, textures);
                File.WriteAllBytes(Path.Combine(menuOut, group.Key + ".gfx"), made);
            }
            catch (InvalidDataException error)
            {
                throw new InvalidDataException($"{shown}: {error.Message}");
            }
            Console.WriteLine($"menu/{group.Key}.gfx: {shown}");
        });
        WriteNames(repoRoot, files);
    }

    private static byte[] GetGameFile(UiFile[] files, string menuDir, IReadOnlyDictionary<string, TextureSize> textures)
    {
        string name = files[0].File;
        string original = Path.Combine(menuDir, name + ".gfx");
        if (files[0] is ScreenFile screen)
        {
            if (File.Exists(original) || files.Length > 1)
            {
                throw new InvalidDataException($"the name {name} is taken");
            }
            return ScreenWriter.GetFile(screen, File.ReadAllBytes(Path.Combine(menuDir, ScreenWriter.Template + ".gfx")), textures);
        }

        byte[] game = File.ReadAllBytes(original);
        if (files.All(file => file is ChangeFile))
        {
            return ChangeWriter.GetFile([.. files.Cast<ChangeFile>()], game, textures);
        }
        if (files.All(file => file is BannerFile))
        {
            return BannerWriter.GetFile([.. files.Cast<BannerFile>()], game, textures);
        }
        throw new InvalidDataException($"only files of one kind can change {name}");
    }

    /// <summary>
    /// The names of the pieces as C# constants. A file that did not change is left alone, so the mod is not built again for nothing.
    /// </summary>
    private static void WriteNames(string repoRoot, SortedDictionary<string, UiFile> files)
    {
        string namesDir = Path.Combine(GetFolder(repoRoot), "Names");
        foreach ((string path, UiFile file) in files.Where(file => PieceNames.HasNames(file.Value)))
        {
            string target = Path.Combine(namesDir, PieceNames.GetClassName(Path.GetFileNameWithoutExtension(path)) + ".cs");
            string code = PieceNames.GetCode(file, path);
            if (!File.Exists(target) || File.ReadAllText(target) != code)
            {
                File.WriteAllText(target, code);
                Console.WriteLine($"names: {Path.GetFileName(target)}");
            }
        }
    }

    private static string GetFolder(string repoRoot)
    {
        return Path.Combine(repoRoot, "Source", "Nightclash.Shared", "UI");
    }
}
