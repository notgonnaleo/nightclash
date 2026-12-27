using System.Text.Json;
using Nightclash.Gfx.Models;

namespace Nightclash.Editor.Repositories;

/// <summary>
/// The game's menu textures, from the gallery (Nightclash.Tools uigallery).
/// </summary>
public sealed class TextureRepository
{
    private readonly string listPath;

    public TextureRepository(string galleryFolder)
    {
        GalleryFolder = galleryFolder;
        listPath = Path.Combine(galleryFolder, "textures.js");
    }

    /// <summary>
    /// Where the gallery is.
    /// </summary>
    public string GalleryFolder { get; }

    /// <summary>
    /// The size of each texture, by name. Throws when the gallery was never made on this PC.
    /// </summary>
    public Dictionary<string, TextureSize> GetSizes()
    {
        if (!File.Exists(listPath))
        {
            throw new InvalidDataException("the gallery is not on this PC yet: run \"dotnet run --project Source/Nightclash.Tools -- uigallery\"");
        }
        string script = File.ReadAllText(listPath); // "const textures = [...];"
        string list = script[script.IndexOf('[')..(script.LastIndexOf(']') + 1)];
        var sizes = new Dictionary<string, TextureSize>();
        using JsonDocument json = JsonDocument.Parse(list);
        foreach (JsonElement texture in json.RootElement.EnumerateArray())
        {
            sizes[texture.GetProperty("name").GetString()!] = new TextureSize
            {
                Width = texture.GetProperty("width").GetInt32(),
                Height = texture.GetProperty("height").GetInt32(),
            };
        }
        return sizes;
    }
}
