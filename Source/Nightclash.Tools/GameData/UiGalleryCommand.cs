using System.Collections.Concurrent;
using System.Text.Json;
using System.Xml.Linq;
using Nightclash.Gfx.Files;
using Nightclash.Shared.UI.Models;
using Pfim;
using SkiaSharp;
using SoulsFormats;

namespace Nightclash.Tools.GameData;

/// <summary>
/// Builds the UI gallery (UI_GUIDE.md): a page with every menu texture that is always in memory (01_common), its size and the screens
/// that show it, to pick from when making a screen. The pictures are the game's: Build/ is not in git, and they must not be shared.
/// </summary>
internal static class UiGalleryCommand
{
    /// <summary>
    /// Writes Build/ui-gallery: the page of Resources/Gallery, the list of textures it shows (textures.js) and their pictures.
    /// </summary>
    public static void Run(string repoRoot, string unpackedDir)
    {
        string menuDir = Path.Combine(unpackedDir, "menu");
        string layoutsPath = Path.Combine(menuDir, "01_common_h.sblytbnd.dcx");
        string imagesPath = Path.Combine(menuDir, "01_common_h.tpf.dcx");
        if (!File.Exists(layoutsPath) || !File.Exists(imagesPath))
        {
            throw new FileNotFoundException($"the game's common menu textures were not found in {menuDir}");
        }

        string galleryDir = Path.Combine(repoRoot, "Build", "ui-gallery");
        string texturesDir = Directory.CreateDirectory(Path.Combine(galleryDir, "textures")).FullName;
        foreach (string pageFile in Directory.EnumerateFiles(Path.Combine(repoRoot, "Source", "Nightclash.Tools", "Resources", "Gallery")))
        {
            File.Copy(pageFile, Path.Combine(galleryDir, Path.GetFileName(pageFile)), overwrite: true);
        }

        if (!MenuFont.WriteFont(unpackedDir, Path.Combine(galleryDir, "font.ttf")))
        {
            Console.WriteLine("the game's letters were not taken out (no JPEXS): the UI editor shows others");
        }

        Dictionary<string, SortedSet<string>> screens = GetScreensByTexture(repoRoot, menuDir);
        Dictionary<string, byte[]> sheets = TPF.Read(imagesPath).Textures.ToDictionary(sheet => sheet.Name, sheet => sheet.Bytes);
        var textures = new ConcurrentBag<UiTexture>();
        Parallel.ForEach(BND4.Read(layoutsPath).Files, layout =>
        {
            string sheetName = Path.GetFileNameWithoutExtension(layout.Name.Replace('\\', '/'));
            if (!sheets.TryGetValue(sheetName, out byte[]? sheet))
            {
                throw new InvalidDataException($"the texture sheet {sheetName} is missing");
            }
            foreach (UiTexture texture in WriteTextures(layout.Bytes.ToArray(), sheet, texturesDir, screens))
            {
                textures.Add(texture);
            }
        });

        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        string data = JsonSerializer.Serialize(textures.OrderBy(texture => texture.Name, StringComparer.Ordinal), options);
        // A script and not a .json: a page opened from a folder may not read other files.
        File.WriteAllText(Path.Combine(galleryDir, "textures.js"), $"const textures = {data};");
        Console.WriteLine($"{textures.Count} textures: {Path.Combine(galleryDir, "index.html")}");
    }

    /// <summary>
    /// Cuts the textures of one sheet into a picture each.
    /// </summary>
    private static List<UiTexture> WriteTextures(byte[] layout, byte[] sheet, string texturesDir, Dictionary<string, SortedSet<string>> screens)
    {
        using var layoutStream = new MemoryStream(layout);
        XElement root = XDocument.Load(layoutStream).Root!;
        using var sheetStream = new MemoryStream(sheet);
        using IImage image = Pfimage.FromStream(sheetStream);
        if (image.Format != ImageFormat.Rgba32)
        {
            throw new InvalidDataException($"unexpected texture format {image.Format}");
        }

        var textures = new List<UiTexture>();
        foreach (XElement part in root.Elements("SubTexture"))
        {
            string name = Path.GetFileNameWithoutExtension((string)part.Attribute("name")!);
            int width = (int)part.Attribute("width")!;
            int height = (int)part.Attribute("height")!;
            int start = (int)part.Attribute("y")! * image.Stride + (int)part.Attribute("x")! * 4;

            var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
            using var picture = new SKBitmap(info);
            for (int row = 0; row < height; row++)
            {
                image.Data.AsSpan(start + row * image.Stride, width * 4).CopyTo(picture.GetPixelSpan()[(row * picture.RowBytes)..]);
            }
            using (FileStream file = File.Create(Path.Combine(texturesDir, name + ".png")))
            {
                picture.Encode(file, SKEncodedImageFormat.Png, quality: 100);
            }

            textures.Add(new UiTexture
            {
                Name = name,
                Width = (int)part.Attribute("originalWidth")!, // some are stored at half their size
                Height = (int)part.Attribute("originalHeight")!,
                Screens = screens.TryGetValue(name, out SortedSet<string>? shownBy) ? [.. shownBy] : [],
            });
        }
        return textures;
    }

    /// <summary>
    /// The layout files that show each texture: the game's, and our own screens.
    /// </summary>
    private static Dictionary<string, SortedSet<string>> GetScreensByTexture(string repoRoot, string menuDir)
    {
        var screens = new Dictionary<string, SortedSet<string>>();
        foreach (string path in Directory.EnumerateFiles(menuDir, "*.gfx"))
        {
            foreach (GFX.DefineExternalImage2 image in GFX.Read(File.ReadAllBytes(path)).Tags.OfType<GFX.DefineExternalImage2>())
            {
                AddScreen(image.ExportName, Path.GetFileNameWithoutExtension(path));
            }
        }
        foreach (ScreenFile screen in UiFolder.GetFiles(UiFolder.GetPath(repoRoot)).Values.OfType<ScreenFile>())
        {
            foreach (TexturePiece piece in GetTexturePieces(screen.Pieces))
            {
                AddScreen(piece.Texture, screen.File);
            }
        }
        return screens;

        void AddScreen(string texture, string screen)
        {
            if (!screens.TryGetValue(texture, out SortedSet<string>? shownBy))
            {
                shownBy = [];
                screens.Add(texture, shownBy);
            }
            shownBy.Add(screen);
        }
    }

    private static IEnumerable<TexturePiece> GetTexturePieces(Piece[] pieces)
    {
        return pieces.OfType<TexturePiece>().Concat(pieces.OfType<GroupPiece>().SelectMany(group => GetTexturePieces(group.Pieces)));
    }
}
