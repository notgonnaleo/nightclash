using Nightclash.Gfx.Checks;
using Nightclash.Gfx.Models;
using Nightclash.Shared.UI.Models;
using SoulsFormats;

namespace Nightclash.Gfx.Writing;

/// <summary>
/// Changes a screen of the game: moves its pieces and adds ours.
/// </summary>
public static class ChangeWriter
{
    /// <summary>
    /// The game's file with all the changes made to it, which may come from several files of ours.
    /// </summary>
    public static byte[] GetFile(IReadOnlyList<ChangeFile> changes, byte[] original, IReadOnlyDictionary<string, TextureSize> textures)
    {
        GFX game = GFX.Read(original);
        var changed = new HashSet<(int Clip, ushort Depth, string Value)>();
        foreach (ChangeFile file in changes)
        {
            GameFile.CheckOriginal(original, file.File, file.Original);
            foreach (PieceChange change in file.Change)
            {
                UpdatePiece(ClipFinder.GetPiece(game, change.Piece), change, changed);
            }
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
    /// Changes the piece in every frame that says where it is. Throws when another change already did the same.
    /// </summary>
    private static void UpdatePiece(ClipPath piece, PieceChange change, HashSet<(int Clip, ushort Depth, string Value)> changed)
    {
        Update("x", change.X, (matrix, value) => matrix.TranslateX = GameTags.GetUnits(value));
        Update("y", change.Y, (matrix, value) => matrix.TranslateY = GameTags.GetUnits(value));
        Update("scaleX", change.ScaleX, (matrix, value) => matrix.ScaleX = GameTags.GetScale(value));
        Update("scaleY", change.ScaleY, (matrix, value) => matrix.ScaleY = GameTags.GetScale(value));

        void Update(string name, double? value, Action<GFX.Matrix, double> update)
        {
            if (value == null)
            {
                return;
            }
            if (!changed.Add((piece.ClipId, piece.Depth, name)))
            {
                throw new InvalidDataException($"two changes set the {name} of \"{change.Piece}\"");
            }
            foreach (GFX.PlaceObject placement in piece.Placements)
            {
                if (name.StartsWith("scale") && !placement.Matrix.HasScale)
                {
                    placement.Matrix.HasScale = true;
                    placement.Matrix.ScaleX = GameTags.GetScale(1);
                    placement.Matrix.ScaleY = GameTags.GetScale(1);
                }
                update(placement.Matrix, value.Value);
            }
        }
    }

    /// <summary>
    /// Adds the pieces to the first frame of the clip, in front of everything it ever shows.
    /// </summary>
    private static void AddPieces(GFX game, AddedPieces added, PieceWriter writer)
    {
        GFX.DefineSprite? parent = null;
        if (added.Parent != null)
        {
            parent = ClipFinder.GetClip(game, ClipFinder.GetPiece(game, added.Parent).Character)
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
