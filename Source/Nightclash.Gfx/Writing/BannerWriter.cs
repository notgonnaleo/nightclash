using Nightclash.Gfx.Checks;
using Nightclash.Gfx.Models;
using Nightclash.Shared.UI.Models;
using SoulsFormats;

namespace Nightclash.Gfx.Writing;

/// <summary>
/// Puts our banners in the game's file with the big texts in the middle of the screen (re/GFX_UI.md §12). Each banner of the game is a clip:
/// its first frame is empty, and the game plays it from the label "Normal" to the last frame, where the clip's own script stops it.
/// </summary>
public static class BannerWriter
{
    /// <summary>
    /// The game's file with our banners in it.
    /// </summary>
    public static byte[] GetFile(IReadOnlyList<BannerFile> banners, byte[] original, IReadOnlyDictionary<string, TextureSize> textures)
    {
        byte[] file = [.. original];
        foreach (BannerFile banner in banners)
        {
            UpdateStopFrame(file, banner);
        }

        GFX game = GFX.Read(file);
        var writer = new PieceWriter(game, textures);
        foreach (BannerFile banner in banners)
        {
            ScreenChecks.CheckPieces(banner.Pieces, textures);
            foreach (GroupPiece group in banner.Pieces.OfType<GroupPiece>().Where(HasMovement))
            {
                throw new InvalidDataException($"\"{group.Name}\": in a banner a group can move, but not one piece inside it");
            }
            WriteBanner(game, banner, writer);
        }
        return game.Write();
    }

    /// <summary>
    /// Whether something inside a group has an animation of its own. The game would play it over and over, and not with the banner.
    /// </summary>
    private static bool HasMovement(GroupPiece group)
    {
        return group.Pieces.Any(piece => piece.Animate != null || (piece is GroupPiece inside && HasMovement(inside)));
    }

    /// <summary>
    /// The script of a banner stops it on its last frame. That frame, counted from 0, is one byte of the original file.
    /// </summary>
    private static void UpdateStopFrame(byte[] file, BannerFile banner)
    {
        const int LongestBanner = 127; // the byte has a sign

        (int At, byte Original) stopFrame = banner.Replaces switch
        {
            "TextEffect_100" => (0x2849F, 74),
            "TextEffect_6" => (0x28D10, 79),
            "TextEffect_9" => (0x29348, 89),
            _ => throw new InvalidDataException($"where the script of {banner.Replaces} stops is not known: only TextEffect_100, TextEffect_6 and TextEffect_9 can be replaced"),
        };
        if (file[stopFrame.At] != stopFrame.Original)
        {
            throw new InvalidDataException($"two banners take the place of {banner.Replaces}");
        }
        if (banner.Frames is < 1 or > LongestBanner)
        {
            throw new InvalidDataException($"a banner has 1 to {LongestBanner} frames, not {banner.Frames}");
        }
        file[stopFrame.At] = (byte)banner.Frames;
    }

    private static void WriteBanner(GFX game, BannerFile banner, PieceWriter writer)
    {
        const int FirstFrame = -1; // the one before "Normal": the game stands there until it plays the banner

        // The game keeps all its banners in one clip.
        ushort id = game.AllTags().OfType<GFX.PlaceObject>().First(placement => placement.Name == banner.Replaces && placement.CharacterId != null).CharacterId!.Value;
        int clip = game.Tags.FindIndex(tag => tag is GFX.DefineSprite sprite && sprite.Id == id);
        List<GFX.Tag>[] frames = writer.GetPlacementsByFrame(banner.Pieces, 1, FirstFrame, banner.Frames + 1);
        frames[1].Insert(0, new GFX.FrameLabel { Code = GFX.TagCode.FrameLabel, Name = "Normal", Extra = [] });

        game.Tags[clip] = GameTags.GetClip(id, frames.Length, [.. frames.SelectMany(frame => frame.Append(GameTags.GetFrameEnd()))]);
        game.Tags.InsertRange(clip, writer.TakeDefinitions());
    }
}
