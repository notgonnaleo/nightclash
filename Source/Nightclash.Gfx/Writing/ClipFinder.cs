using Nightclash.Gfx.Models;
using Nightclash.Gfx.Reading;
using SoulsFormats;

namespace Nightclash.Gfx.Writing;

/// <summary>
/// Finds the pieces of a game screen by their paths: "ItemList/Item_0_0", or "[18]" for one without a name (its depth).
/// </summary>
internal static class ClipFinder
{
    /// <summary>
    /// Throws when the screen has no such piece.
    /// </summary>
    public static ClipPath GetPiece(GFX game, string path)
    {
        ClipPath? found = null;
        foreach (string name in path.Split('/'))
        {
            GFX.DefineSprite? clip = found == null ? null : GetClip(game, found.Part.Character)
                ?? throw new InvalidDataException($"\"{path}\": nothing can be inside the piece before \"{name}\"");
            found = GetPiece(game, clip, name) ?? throw new InvalidDataException($"\"{path}\": there is no \"{name}\"");
        }
        return found!;
    }

    /// <summary>
    /// A clip by its number. Null when that number is a text, a texture or a shape.
    /// </summary>
    public static GFX.DefineSprite? GetClip(GFX game, int id)
    {
        return game.Tags.OfType<GFX.DefineSprite>().FirstOrDefault(clip => clip.Id == id);
    }

    private static ClipPath? GetPiece(GFX game, GFX.DefineSprite? clip, string piece)
    {
        ClipPart? part = ClipReader.GetPart(ClipReader.GetParts(clip?.Tags ?? game.Tags), piece);
        return part != null ? new ClipPath { Clip = clip, Part = part } : null;
    }
}
