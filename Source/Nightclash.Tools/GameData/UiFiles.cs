using Nightclash.Gfx.Files;
using Nightclash.Gfx.Models;
using Nightclash.Gfx.Writing;
using Nightclash.Shared.UI.Models;

namespace Nightclash.Tools.GameData;

/// <summary>
/// Our UI files (Nightclash.Shared/UI, UI_EDITOR.md): makes the game's layout files from them, and the names the mod uses.
/// </summary>
internal static class UiFiles
{
    public static void Apply(string repoRoot, string unpackedDir, string targetPath)
    {
        string menuDir = Path.Combine(unpackedDir, "menu");
        string menuOut = Directory.CreateDirectory(Path.Combine(targetPath, "menu")).FullName;
        string uiFolder = UiFolder.GetPath(repoRoot);
        SortedDictionary<string, UiFile> files = UiFolder.GetFiles(uiFolder);
        Dictionary<string, TextureSize> textures = CommonTextures.GetSizes(menuDir);

        // Several of our files can change the same file of the game.
        Parallel.ForEach(files.GroupBy(file => file.Value.File), group =>
        {
            string[] names = [.. group.Select(file => file.Key)];
            string shown = string.Join(", ", names.Select(name => $"UI/{name}"));
            try
            {
                byte[] made = UiFileWriter.GetGameFile([.. group.Select(file => file.Value)], name => UnpackedGame.GetScreen(unpackedDir, name), textures);
                File.WriteAllBytes(Path.Combine(menuOut, group.Key + ".gfx"), made);
            }
            catch (InvalidDataException error)
            {
                throw new InvalidDataException($"{shown}: {error.Message}");
            }
            Console.WriteLine($"menu/{group.Key}.gfx: {shown}");
        });
        foreach ((string path, UiFile file) in files)
        {
            if (UiFolder.UpdateNames(uiFolder, path, file))
            {
                Console.WriteLine($"names of UI/{path} written");
            }
        }
    }
}
