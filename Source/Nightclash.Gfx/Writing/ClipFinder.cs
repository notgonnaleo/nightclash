using Nightclash.Gfx.Models;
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
            GFX.DefineSprite? clip = found == null ? null : GetClip(game, found.Character)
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

    private static ClipPath? GetPiece(GFX game, GFX.DefineSprite? clip, string name)
    {
        List<GFX.PlaceObject> placements = [.. (clip?.Tags ?? game.Tags).OfType<GFX.PlaceObject>()];
        GFX.PlaceObject? first = name.StartsWith('[') && name.EndsWith(']') && ushort.TryParse(name[1..^1], out ushort number)
            ? placements.FirstOrDefault(placement => placement.Depth == number && placement.CharacterId != null)
            : placements.FirstOrDefault(placement => placement.Name == name && placement.CharacterId != null);
        if (first == null)
        {
            return null;
        }
        // Later frames change the piece by its depth, without its name. Another piece can take the same depth later.
        return new ClipPath
        {
            Clip = clip,
            Depth = first.Depth,
            Character = first.CharacterId!.Value,
            Placements = [.. placements.Where(placement => placement.Depth == first.Depth && placement.Matrix != null && (placement.Name == null || placement.Name == first.Name))],
        };
    }
}
