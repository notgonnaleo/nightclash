using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Nightclash.Editor.Models;
using Nightclash.Gfx.Checks;
using Nightclash.Gfx.Files;
using Nightclash.Gfx.Models;
using Nightclash.Shared.UI;
using Nightclash.Shared.UI.Models;

namespace Nightclash.Editor.Repositories;

/// <summary>
/// The files of our screens (UI/Screens). It never writes anywhere else, except the names of their pieces (UI/Names).
/// Throws InvalidDataException with the reason when a screen cannot be saved.
/// </summary>
public sealed partial class ScreenRepository
{
    private const string Folder = "Screens";

    private readonly string uiFolder;
    private readonly TextureRepository textures;
    private readonly Lock oneAtATime = new();

    public ScreenRepository(string uiFolder, TextureRepository textures)
    {
        this.uiFolder = uiFolder;
        this.textures = textures;
    }

    /// <summary>
    /// The names of all the screens.
    /// </summary>
    public List<string> GetScreenNames()
    {
        return [.. Directory.EnumerateFiles(Path.Combine(uiFolder, Folder), "*.json").Select(path => Path.GetFileNameWithoutExtension(path)).Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Null when there is no such screen.
    /// </summary>
    public OpenScreen? GetScreen(string name)
    {
        if (!IsName(name) || !File.Exists(GetPath(name)))
        {
            return null;
        }
        return GetScreen(name, File.ReadAllText(GetPath(name)));
    }

    /// <summary>
    /// Saves the screen and the names of its pieces. Null when the file is not the one of `change.Version` any more: somebody else changed it.
    /// </summary>
    public OpenScreen? UpdateScreen(string name, ScreenChange change)
    {
        lock (oneAtATime)
        {
            OpenScreen current = GetScreen(name) ?? throw new InvalidDataException($"there is no screen \"{name}\"");
            ScreenFile screen = GetScreenFile(change.Content);
            if (screen.File != GetScreenFile(current.Content).File)
            {
                throw new InvalidDataException("the name of the game's file cannot be changed here");
            }
            ScreenChecks.CheckPieces(screen.Pieces, textures.GetSizes());
            if (current.Version != change.Version)
            {
                return null;
            }
            return WriteScreen(name, screen);
        }
    }

    /// <summary>
    /// Makes an empty screen, with the next free number in the game's files.
    /// </summary>
    public OpenScreen CreateScreen(string name)
    {
        lock (oneAtATime)
        {
            if (!IsName(name))
            {
                throw new InvalidDataException("a screen's name has small letters, digits and \"-\", and starts with a letter");
            }
            if (File.Exists(GetPath(name)))
            {
                throw new InvalidDataException($"there is already a screen \"{name}\"");
            }

            IEnumerable<int> numbers = UiFolder.GetFiles(uiFolder).Values.OfType<ScreenFile>().Select(screen => GetNumber(screen.File));
            int number = numbers.Append(-1).Max() + 1;
            return WriteScreen(name, new ScreenFile { File = $"99_{number:000}_{name.Replace('-', '_')}", Pieces = [] });
        }
    }

    private OpenScreen WriteScreen(string name, ScreenFile screen)
    {
        string path = $"{Folder}/{name}.json";
        string text = UiFileText.GetText(screen);
        UiFolder.UpdateNames(uiFolder, path, screen); // first: it throws when two names clash, before the file changes
        // The whole file at once: one that is cut in the middle would be lost work.
        string half = GetPath(name) + ".tmp";
        File.WriteAllText(half, text.ReplaceLineEndings("\r\n"));
        File.Move(half, GetPath(name), overwrite: true);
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

    private static ScreenFile GetScreenFile(JsonElement content)
    {
        try
        {
            using var json = new MemoryStream(Encoding.UTF8.GetBytes(content.GetRawText()));
            return UiJson.GetFile(json) as ScreenFile ?? throw new InvalidDataException("this is not a screen");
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

    private string GetPath(string name)
    {
        return Path.Combine(uiFolder, Folder, name + ".json");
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
