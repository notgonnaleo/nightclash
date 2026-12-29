using Nightclash.Gfx.Models;
using Nightclash.Gfx.Reading;
using Nightclash.Gfx.Writing;
using Nightclash.Shared.UI.Models;
using SoulsFormats;

namespace Nightclash.Mod.Tests;

/// <summary>
/// Reading a screen of the game for the editor, and our changes to it.
/// </summary>
public class GameScreenTests
{
    private const string Name = "01_test";

    [Fact]
    public void TheEditorShowsAClipAsItRests()
    {
        GameScreen screen = ScreenReader.GetScreen(Name, GetGame());

        GamePart list = Assert.Single(screen.Parts, part => part.Piece == "List");
        GamePart[] inside = screen.Clips[list.Clip!.Value];
        GamePart row = Assert.Single(inside, part => part.Piece == "Row");
        Assert.True(row.IsShown);
        Assert.True(row.Moves);
        Assert.Equal([1, 0, 0, 1, 100, 20], row.Matrix); // at "Loop", not in the first frame
        Assert.False(Assert.Single(inside, part => part.Piece == "Off").IsShown);
    }

    [Fact]
    public void AShapeIsItsOutline()
    {
        GameScreen screen = ScreenReader.GetScreen(Name, GetGame());

        GamePart shape = Assert.Single(screen.Clips.Values.SelectMany(parts => parts), part => part.Type == GamePartType.Shape && part.CutsTo == null);
        GameOutline outline = Assert.Single(shape.Outlines!);
        Assert.Equal("#102030FF", outline.Color);
        Assert.Equal("M40 0L0 0L0 10L40 10L40 0Z", outline.Path);
    }

    [Fact]
    public void AMovedPieceKeepsItsOwnMovement()
    {
        List<ClipPart> parts = GetChangedList(new PieceChange { Piece = "List/Row", X = 130, ScaleX = 2 });

        ClipPart row = ClipReader.GetPart(parts, "Row")!;
        Assert.Equal([30, 130], row.Placements.Select(placement => placement.Matrix.TranslateX / GameTags.PerPixel)); // it was 0, then 100
        Assert.All(row.Placements, placement => Assert.Equal(2, GameTags.GetTurn(placement.Matrix).ScaleX));
    }

    [Fact]
    public void AHiddenPieceIsNotSeenInAnyFrame()
    {
        List<ClipPart> parts = GetChangedList(new PieceChange { Piece = "List/Row", Hidden = true });

        Assert.All(ClipReader.GetPart(parts, "Row")!.Placements, placement => Assert.Equal(0, placement.ColorTransform.AlphaMult));
        Assert.All(ClipReader.GetPart(parts, "On")!.Placements, placement => Assert.Null(placement.ColorTransform));
    }

    [Fact]
    public void PiecesThatTakeTurnsInOnePlaceChangeOneByOne()
    {
        List<ClipPart> parts = GetChangedList(new PieceChange { Piece = "List/On", X = 5 }, new PieceChange { Piece = "List/Off", X = 7 });

        Assert.Equal(5 * GameTags.PerPixel, ClipReader.GetPart(parts, "On")!.Matrix!.TranslateX);
        Assert.Equal(7 * GameTags.PerPixel, ClipReader.GetPart(parts, "Off")!.Matrix!.TranslateX);
    }

    [Theory]
    [InlineData("List/Mask", "cuts other pieces")]
    [InlineData("List/Nothing", "there is no")]
    [InlineData("List/Row/Shape/More", "nothing can be inside")]
    public void WhatCannotBeHiddenIsAnError(string piece, string message)
    {
        InvalidDataException error = Assert.Throws<InvalidDataException>(() => GetChangedList(new PieceChange { Piece = piece, Hidden = true }));

        Assert.Contains(message, error.Message);
    }

    [Fact]
    public void TwoChangesToTheSameThingAreAnError()
    {
        Assert.Throws<InvalidDataException>(() => GetChangedList(new PieceChange { Piece = "List/Row", X = 1 }, new PieceChange { Piece = "[1]/Row", X = 2 }));
    }

    /// <summary>
    /// The pieces of "List" after the changes.
    /// </summary>
    private static List<ClipPart> GetChangedList(params PieceChange[] changes)
    {
        byte[] game = GetGame();
        var file = new ChangeFile { File = Name, Original = GameFile.GetHash(game), Change = changes };
        GFX changed = GFX.Read(UiFileWriter.GetGameFile([file], name => name == Name ? game : null, new Dictionary<string, TextureSize>()));
        return ClipReader.GetParts(ClipFinder.GetClip(changed, ClipFinder.GetPiece(changed, "List").Part.Character)!.Tags);
    }

    /// <summary>
    /// A screen as the game makes them: "List" fades in and then rests at "Loop". In it, "Row" goes from 0 to 100, "Off" gives its place to "On"
    /// and "Mask" cuts them.
    /// </summary>
    internal static byte[] GetGame()
    {
        const ushort Shape = 1, Row = 2, List = 3;

        GFX.DefineSprite row = GameTags.GetClip(Row, 1, [GameTags.GetPlacement(1, Shape, "Shape", 0, 0), GameTags.GetFrameEnd()]);
        GFX.DefineSprite list = GameTags.GetClip(List, 2,
        [
            GameTags.GetPlacement(1, Shape, "Mask", 0, 0, clipDepth: 5),
            GameTags.GetPlacement(2, Row, "Row", 0, 20),
            GameTags.GetPlacement(3, Row, "Off", 0, 0),
            GameTags.GetFrameEnd(),
            new GFX.FrameLabel { Code = GFX.TagCode.FrameLabel, Name = "Loop", Extra = [] },
            new GFX.PlaceObject { Code = GFX.TagCode.PlaceObject2, Move = true, Depth = 2, Matrix = new GFX.Matrix { TranslateX = 100 * GameTags.PerPixel, TranslateY = 20 * GameTags.PerPixel } },
            new GFX.RemoveObject2 { Code = GFX.TagCode.RemoveObject2, Depth = 3 },
            GameTags.GetPlacement(3, Row, "On", 0, 0),
            GameTags.GetFrameEnd(),
        ]);
        var game = new GFX
        {
            Signature = "GFX",
            Version = 8,
            FrameSize = new GFX.Rect { XMax = 1920 * GameTags.PerPixel, YMax = 1080 * GameTags.PerPixel },
            FrameRate = 30 << 8,
            FrameCount = 1,
            Tags =
            [
                GameTags.GetRectangle(Shape, 40, 10, GameTags.GetColor("#102030")), row, list, GameTags.GetPlacement(1, List, "List", 0, 0), GameTags.GetFrameEnd(),
                new GFX.Tag { Code = GFX.TagCode.End, Data = [] },
            ],
        };
        return game.Write();
    }
}
