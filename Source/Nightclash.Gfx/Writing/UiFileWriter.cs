using Nightclash.Gfx.Models;
using Nightclash.Shared.UI.Models;

namespace Nightclash.Gfx.Writing;

/// <summary>
/// Makes a layout file of the game from ours. Several of our files can change the same one.
/// </summary>
public static class UiFileWriter
{
    /// <summary>
    /// `files`: all of ours with the same `File`. `getOriginal`: a layout file of the unpacked game by its name, null when there is none.
    /// Throws InvalidDataException when they do not go together or have a mistake.
    /// </summary>
    public static byte[] GetGameFile(IReadOnlyList<UiFile> files, Func<string, byte[]?> getOriginal, IReadOnlyDictionary<string, TextureSize> textures)
    {
        string name = files[0].File;
        byte[]? original = getOriginal(name);
        if (files.OfType<ScreenFile>().FirstOrDefault() is ScreenFile screen)
        {
            if (original != null || files.Count > 1)
            {
                throw new InvalidDataException($"the name {name} is taken");
            }
            byte[] template = getOriginal(ScreenWriter.Template) ?? throw new InvalidDataException($"the game's file {ScreenWriter.Template} was not found");
            return ScreenWriter.GetFile(screen, template, textures);
        }

        if (original == null)
        {
            throw new InvalidDataException($"the game has no file {name}");
        }
        BannerFile[] banners = [.. files.OfType<BannerFile>()];
        ChangeFile[] changes = [.. files.OfType<ChangeFile>()];
        foreach (string madeFor in banners.Select(banner => banner.Original).Concat(changes.Select(change => change.Original)))
        {
            GameFile.CheckOriginal(original, name, madeFor);
        }

        // The banners first: they also change a byte at its place in the original.
        byte[] game = banners.Length > 0 ? BannerWriter.GetFile(banners, original, textures) : original;
        return changes.Length > 0 ? ChangeWriter.GetFile(changes, game, textures) : game;
    }
}
