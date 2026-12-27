using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Nightclash.Editor.Models;
using Nightclash.Gfx.Checks;
using Nightclash.Gfx.Files;
using Nightclash.Gfx.Models;
using Nightclash.Gfx.Writing;
using Nightclash.Shared.UI;
using Nightclash.Shared.UI.Models;

namespace Nightclash.Editor.Repositories;

/// <summary>
/// The files of our screens (UI/Screens) and of our changes to the game's (UI/GameChanges). It never writes anywhere else, except the names
/// of their pieces (UI/Names).
/// Throws InvalidDataException with the reason when a screen cannot be saved.
/// </summary>
public sealed partial class ScreenRepository
{
    private const string ScreenFolder = "Screens";
    private const string ChangeFolder = "GameChanges";

    private readonly string uiFolder;
    private readonly TextureRepository textures;
    private readonly GameScreenRepository gameScreens;
    private readonly Lock oneAtATime = new();

    public ScreenRepository(string uiFolder, TextureRepository textures, GameScreenRepository gameScreens)
    {
        this.gameScreens = gameScreens;
        this.uiFolder = uiFolder;
        this.textures = textures;
    }

    /// <summary>
    /// All the files, in the order of their names.
    /// </summary>
    public List<ScreenInfo> GetScreens()
    {
        return [.. UiFolder.GetFiles(uiFolder)
            .Where(file => file.Value is ScreenFile or ChangeFile)
            .Select(file => new ScreenInfo { Name = Path.GetFileNameWithoutExtension(file.Key), File = file.Value.File, IsChange = file.Value is ChangeFile })
            .OrderBy(screen => screen.Name, StringComparer.Ordinal)];
    }

    /// <summary>
    /// Null when there is no such screen.
    /// </summary>
    public OpenScreen? GetScreen(string name)
    {
        string? path = FindPath(name);
        return path != null ? GetScreen(name, File.ReadAllText(GetFullPath(path))) : null;
    }

    /// <summary>
    /// Saves the screen and the names of its pieces. Null when the file is not the one of `change.Version` any more: somebody else changed it.
    /// </summary>
    public OpenScreen? UpdateScreen(string name, ScreenChange change)
    {
        lock (oneAtATime)
        {
            OpenScreen current = GetScreen(name) ?? throw new InvalidDataException($"there is no screen \"{name}\"");
            UiFile screen = GetFile(change.Content);
            UiFile before = GetFile(current.Content);
            if (screen.File != before.File || screen.GetType() != before.GetType())
            {
                throw new InvalidDataException("the name of the game's file cannot be changed here");
            }
            CheckScreen(name, screen);
            if (current.Version != change.Version)
            {
                return null;
            }
            return WriteScreen(name, screen);
        }
    }

    /// <summary>
    /// Makes a file for changes to a screen of the game, or without `content` an empty screen with the next free number in the game's files.
    /// </summary>
    public OpenScreen CreateScreen(string name, JsonElement? content = null)
    {
        lock (oneAtATime)
        {
            if (!IsName(name))
            {
                throw new InvalidDataException("a screen's name has small letters, digits and \"-\", and starts with a letter");
            }
            if (FindPath(name) != null)
            {
                throw new InvalidDataException($"there is already a screen \"{name}\"");
            }
            if (content != null)
            {
                ChangeFile change = GetFile(content.Value) as ChangeFile ?? throw new InvalidDataException("these are not changes to a screen of the game");
                CheckScreen(name, change);
                return WriteScreen(name, change);
            }

            IEnumerable<int> numbers = UiFolder.GetFiles(uiFolder).Values.OfType<ScreenFile>().Select(screen => GetNumber(screen.File));
            int number = numbers.Append(-1).Max() + 1;
            return WriteScreen(name, new ScreenFile { File = $"99_{number:000}_{name.Replace('-', '_')}", Pieces = [] });
        }
    }

    /// <summary>
    /// Throws when the build would stop at it. Changes are really made to the game's file, together with the others to the same screen.
    /// </summary>
    private void CheckScreen(string name, UiFile screen)
    {
        if (screen is ScreenFile ours)
        {
            ScreenChecks.CheckPieces(ours.Pieces, textures.GetSizes());
            return;
        }
        IEnumerable<UiFile> others = UiFolder.GetFiles(uiFolder).Where(file => file.Value.File == screen.File && file.Key != GetPath(name, screen)).Select(file => file.Value);
        UiFileWriter.GetGameFile([.. others, screen], gameScreens.GetFile, textures.GetSizes());
    }

    private OpenScreen WriteScreen(string name, UiFile screen)
    {
        string path = GetPath(name, screen);
        string text = UiFileText.GetText(screen);
        UiFolder.UpdateNames(uiFolder, path, screen); // first: it throws when two names clash, before the file changes
        // The whole file at once: one that is cut in the middle would be lost work.
        string half = GetFullPath(path) + ".tmp";
        File.WriteAllText(half, text.ReplaceLineEndings("\r\n"));
        File.Move(half, GetFullPath(path), overwrite: true);
        return GetScreen(name, text);
    }

    private static OpenScreen GetScreen(string name, string text)
    {
        using JsonDocument json = JsonDocument.Parse(text);
        return new OpenScreen
        {
            Name = name,
            Version = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n")))), // git changes the line endings
            Content = json.RootElement.Clone(),
        };
    }

    private static UiFile GetFile(JsonElement content)
    {
        try
        {
            using var json = new MemoryStream(Encoding.UTF8.GetBytes(content.GetRawText()));
            UiFile file = UiJson.GetFile(json);
            return file is ScreenFile or ChangeFile ? file : throw new InvalidDataException("this is not a screen");
        }
        catch (JsonException error)
        {
            throw new InvalidDataException(error.Message);
        }
    }

    /// <summary>
    /// The number after "99_" in a file of ours.
    /// </summary>
    private static int GetNumber(string file)
    {
        string[] parts = file.Split('_');
        return parts.Length > 1 && int.TryParse(parts[1], out int number) ? number : 0;
    }

    /// <summary>
    /// The file of a screen or of changes, from the folder of all. Null when there is none, or the name is not one.
    /// </summary>
    private string? FindPath(string name)
    {
        if (!IsName(name))
        {
            return null;
        }
        string[] paths = [$"{ScreenFolder}/{name}.json", $"{ChangeFolder}/{name}.json"];
        return paths.FirstOrDefault(path => File.Exists(GetFullPath(path)));
    }

    private static string GetPath(string name, UiFile file)
    {
        return $"{(file is ScreenFile ? ScreenFolder : ChangeFolder)}/{name}.json";
    }

    private string GetFullPath(string path)
    {
        return Path.Combine(uiFolder, path);
    }

    /// <summary>
    /// Also what keeps a request inside the folder.
    /// </summary>
    private static bool IsName(string name)
    {
        return NamePattern().IsMatch(name);
    }

    [GeneratedRegex(@"\A[a-z][a-z0-9]*(-[a-z0-9]+)*\z")]
    private static partial Regex NamePattern();
}
