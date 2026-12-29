using Nightclash.Gfx.Checks;
using Nightclash.Gfx.Models;
using Nightclash.Shared.UI.Models;
using SoulsFormats;

namespace Nightclash.Gfx.Writing;

/// <summary>
/// Changes a screen of the game: moves and hides its pieces and adds ours.
/// </summary>
public static class ChangeWriter
{
    /// <summary>
    /// The game's file with all the changes made to it, which may come from several files of ours.
    /// </summary>
    public static byte[] GetFile(IReadOnlyList<ChangeFile> changes, byte[] file, IReadOnlyDictionary<string, TextureSize> textures)
    {
        GFX game = GFX.Read(file);
        var changed = new HashSet<(int Clip, ushort Depth, ushort Character, string? Name, string Value)>();
        foreach (PieceChange change in changes.SelectMany(file => file.Change))
        {
            UpdatePiece(ClipFinder.GetPiece(game, change.Piece), change, changed);
        }

        var writer = new PieceWriter(game, textures);
        foreach (AddedPieces added in changes.SelectMany(file => file.Add))
        {
            ScreenChecks.CheckPieces(added.Pieces, textures);
            AddPieces(game, added, writer);
        }
        return game.Write();
    }

    /// <summary>
    /// Changes the piece in every frame that says something about it, so one that moves in the game goes on moving, only from another place.
    /// Throws when another change already did the same.
    /// </summary>
    private static void UpdatePiece(ClipPath path, PieceChange change, HashSet<(int Clip, ushort Depth, ushort Character, string? Name, string Value)> changed)
    {
        ClipPart part = path.Part;
        List<GFX.Matrix> matrices = GetMatrices(part);
        (double scaleX, double skewY, double skewX, double scaleY) = GameTags.GetTurn(part.Matrix!);
        if (change.X != null)
        {
            Claim("x");
            int right = GameTags.GetUnits(change.X.Value) - part.Matrix!.TranslateX;
            matrices.ForEach(matrix => matrix.TranslateX += right);
        }
        if (change.Y != null)
        {
            Claim("y");
            int down = GameTags.GetUnits(change.Y.Value) - part.Matrix!.TranslateY;
            matrices.ForEach(matrix => matrix.TranslateY += down);
        }
        if (change.ScaleX != null)
        {
            Claim("scaleX");
            double times = GetTimes(change.ScaleX.Value, scaleX, skewY);
            matrices.ForEach(matrix => GameTags.UpdateScale(matrix, times, 1));
        }
        if (change.ScaleY != null)
        {
            Claim("scaleY");
            double times = GetTimes(change.ScaleY.Value, scaleY, skewX);
            matrices.ForEach(matrix => GameTags.UpdateScale(matrix, 1, times));
        }
        if (change.Hidden)
        {
            Claim("hidden");
            if (part.ClipDepth != null)
            {
                throw new InvalidDataException($"\"{change.Piece}\" cuts other pieces, so it cannot be hidden");
            }
            foreach (GFX.PlaceObject placement in part.Placements)
            {
                placement.ColorTransform = GameTags.GetOpacity(0);
            }
        }

        void Claim(string value)
        {
            if (!changed.Add((path.ClipId, part.Depth, part.Character, part.Name, value)))
            {
                throw new InvalidDataException($"two changes set the {value} of \"{change.Piece}\"");
            }
        }

        double GetTimes(double wanted, double scale, double skew)
        {
            // Along its own side, whatever way it is turned. Not turned, it can also be upside down: less than 0.
            double now = skew == 0 ? scale : double.Hypot(scale, skew);
            if (now == 0)
            {
                throw new InvalidDataException($"\"{change.Piece}\" has no size, so it cannot get another one");
            }
            return wanted / now;
        }
    }

    /// <summary>
    /// Every place the piece has. One that never says any stands at the corner, or where the piece before it was, and gets a place of its own
    /// to change.
    /// </summary>
    private static List<GFX.Matrix> GetMatrices(ClipPart part)
    {
        if (part.Placements[0].Matrix == null)
        {
            part.Matrix = GameTags.GetCopy(part.Matrix);
            part.Placements[0].Matrix = part.Matrix;
        }
        return [.. part.Placements.Where(placement => placement.Matrix != null).Select(placement => placement.Matrix).Distinct()];
    }

    /// <summary>
    /// Adds the pieces to the first frame of the clip, in front of everything it ever shows.
    /// </summary>
    private static void AddPieces(GFX game, AddedPieces added, PieceWriter writer)
    {
        GFX.DefineSprite? parent = null;
        if (added.Parent != null)
        {
            parent = ClipFinder.GetClip(game, ClipFinder.GetPiece(game, added.Parent).Part.Character)
                ?? throw new InvalidDataException($"nothing can be put inside \"{added.Parent}\"");
        }

        List<GFX.Tag> tags = parent?.Tags ?? game.Tags;
        ushort depth = (ushort)(tags.OfType<GFX.PlaceObject>().Max(placement => placement.Depth) + 1);
        tags.InsertRange(tags.FindIndex(tag => tag.Code == GFX.TagCode.ShowFrame), writer.GetPlacements(added.Pieces, depth));
        // What they are made of goes before the clip that shows them, or for the screen itself, before all it shows.
        int definitions = parent != null ? game.Tags.IndexOf(parent) : game.Tags.FindIndex(tag => tag is GFX.PlaceObject);
        game.Tags.InsertRange(definitions, writer.TakeDefinitions());
    }
}
