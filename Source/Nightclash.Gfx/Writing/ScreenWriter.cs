using System.Drawing;
using Nightclash.Gfx.Checks;
using Nightclash.Gfx.Models;
using Nightclash.Shared.UI.Models;
using SoulsFormats;

namespace Nightclash.Gfx.Writing;

/// <summary>
/// Makes the layout file of a screen of ours: the dialogues' side menu with our pieces added to its "Base" clip, so they fade in and out with
/// it (re/GFX_UI.md §11).
/// </summary>
public static class ScreenWriter
{
    /// <summary>
    /// The game's file every screen of ours is made from.
    /// </summary>
    public const string Template = "03_000_shoptop";

    /// <summary>
    /// The screen's file, from the game's Template.
    /// </summary>
    public static byte[] GetFile(ScreenFile screen, byte[] template, IReadOnlyDictionary<string, TextureSize> textures)
    {
        const string TemplateOriginal = "9375C8D55FE4964CC133C2D7584019DAA02738424CACBB303BBDF8BD73E6193A"; // game 1.03.3
        const ushort Background = 5; // a clip with the menu's background at half size, 794 pixels square

        GameFile.CheckOriginal(template, Template, TemplateOriginal);
        ScreenChecks.CheckPieces(screen.Pieces, textures);

        GFX game = GFX.Read(template);
        GFX.DefineSprite menu = ClipFinder.GetClip(game, ClipFinder.GetPiece(game, "Base").Part.Character)!;
        var writer = new PieceWriter(game, textures, Background);
        ushort depth = (ushort)(menu.Tags.OfType<GFX.PlaceObject>().Max(placement => placement.Depth) + 1);
        menu.Tags.InsertRange(0, writer.GetPlacements(screen.Pieces, depth)); // first, so they are there from its first frame on
        game.Tags.InsertRange(game.Tags.IndexOf(menu), writer.TakeDefinitions());
        if (screen.Rows != null)
        {
            MoveSideMenu(game, screen.Rows);
        }
        return game.Write();
    }

    /// <summary>
    /// The rows at their own place with their text in the middle, the rows and the key guide in front of our pieces, and the side menu's
    /// title and background off the screen: the game still fills them.
    /// </summary>
    private static void MoveSideMenu(GFX game, RowsPlace rows)
    {
        const int OffScreen = -5000;
        const int InFront = 10000;
        const ushort RowText = 12; // the text field of a row
        const int RowTextX = 48; // where a row has it
        const int RowTextHeight = 36, RowTextSize = 24;

        MoveTo("Base/BG", OffScreen, 0);
        MoveTo("Base/MenuTitle", OffScreen, 0);
        MoveTo("Base/ItemList", rows.X, rows.Y);
        ClipPart list = ClipFinder.GetPiece(game, "Base/ItemList").Part;
        ClipPart keyGuide = ClipFinder.GetPiece(game, "Base/StatusBar").Part;
        foreach (GFX.PlaceObject placement in list.Placements.Concat(keyGuide.Placements).ToList())
        {
            placement.Depth += InFront;
        }

        int text = game.Tags.FindIndex(tag => tag is GFX.DefineEditText field && field.Id == RowText);
        game.Tags[text] = GameTags.GetText(RowText, RowsPlace.RowWidth - 2 * RowTextX, RowTextHeight, RowTextSize, Color.FromArgb(0xC4, 0xC9, 0xCE), TextAlign.Center, "");

        void MoveTo(string piece, int x, int y)
        {
            foreach (GFX.PlaceObject placement in ClipFinder.GetPiece(game, piece).Part.Placements.Where(placement => placement.Matrix != null))
            {
                placement.Matrix.TranslateX = GameTags.GetUnits(x);
                placement.Matrix.TranslateY = GameTags.GetUnits(y);
            }
        }
    }
}
