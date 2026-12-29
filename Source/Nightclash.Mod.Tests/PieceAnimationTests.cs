using Nightclash.Gfx.Checks;
using Nightclash.Gfx.Models;
using Nightclash.Gfx.Writing;
using Nightclash.Shared.UI;
using Nightclash.Shared.UI.Models;
using SoulsFormats;

namespace Nightclash.Mod.Tests;

/// <summary>
/// What moves, turns and changes color, as it goes into the game's file.
/// </summary>
public class PieceAnimationTests
{
    private const int Pixel = GameTags.PerPixel;
    private const int Full = 65536; // a scale of 1 in the game's file

    [Fact]
    public void ATurnedPieceTurnsAroundItsMiddle()
    {
        var piece = new FillPiece { X = 100, Y = 50, Width = 40, Height = 20, Rotation = 90, Color = "#FFFFFF" };

        GFX.Matrix matrix = GetPlacements(piece)[0].Matrix;

        // The top left corner goes to the top right: the middle, 120, 60, stays.
        Assert.Equal((130 * Pixel, 40 * Pixel), (matrix.TranslateX, matrix.TranslateY));
        Assert.Equal((0, Full, -Full, 0), (matrix.ScaleX, matrix.RotateSkew0, matrix.RotateSkew1, matrix.ScaleY));
    }

    [Fact]
    public void AGroupTurnsAroundTheMiddleOfWhatIsInIt()
    {
        var group = new GroupPiece
        {
            Name = "Row",
            Pieces = [new FillPiece { X = 10, Width = 10, Height = 10, Color = "#FFFFFF" }, new FillPiece { X = 90, Y = 30, Width = 10, Height = 10, Color = "#FFFFFF" }],
        };

        Assert.Equal((55, 20), PieceShape.GetMiddle(group));
    }

    [Fact]
    public void ATurnGoesOnTopOfThePiecesOwn()
    {
        var piece = new FillPiece
        {
            Width = 40, Height = 20, Rotation = 45, Color = "#FFFFFF",
            Animate = new PieceAnimation { Rotation = [new AnimationMark { Frame = 0, Value = 0 }, new AnimationMark { Frame = 2, Value = 90 }] },
        };

        int[] turns = [.. GetPlacementsByFrame(piece).Select(placement => (int)Math.Round(double.RadiansToDegrees(Math.Atan2(placement.Matrix.RotateSkew0, placement.Matrix.ScaleX))))];

        Assert.Equal([45, 90, 135], turns);
    }

    [Fact]
    public void AColorIsAGlassOverAWhiteText()
    {
        var piece = new TextPiece
        {
            Width = 100, Height = 40, Size = 20, Color = "#112233",
            Animate = new PieceAnimation { Color = [new ColorMark { Frame = 0, Value = "#FF0000" }, new ColorMark { Frame = 2, Value = "#0000FF" }] },
        };
        GFX game = GFX.Read(GameScreenTests.GetGame());
        var writer = new PieceWriter(game, new Dictionary<string, TextureSize>());

        GFX.ColorTransform halfway = writer.GetPlacementsByFrame([piece], 1, 0, 3)[1].OfType<GFX.PlaceObject>().Single().ColorTransform;

        Assert.Equal((129, 0, 129), (halfway.RedMult, halfway.GreenMult, halfway.BlueMult)); // half of 256
        Assert.Equal(System.Drawing.Color.White.ToArgb(), writer.TakeDefinitions().OfType<GFX.DefineEditText>().Single().TextColor!.Value.ToArgb());
    }

    [Theory]
    [InlineData("red")]
    [InlineData("#12345")]
    public void AMarkWithoutAColorIsAnError(string color)
    {
        var piece = new FillPiece { Width = 10, Height = 10, Color = "#FFFFFF", Animate = new PieceAnimation { Color = [new ColorMark { Frame = 0, Value = color }] } };

        Assert.Throws<InvalidDataException>(() => ScreenChecks.CheckPieces([piece], new Dictionary<string, TextureSize>()));
    }

    private static List<GFX.PlaceObject> GetPlacements(Piece piece)
    {
        return [.. GetWriter().GetPlacements([piece], 1).OfType<GFX.PlaceObject>()];
    }

    private static List<GFX.PlaceObject> GetPlacementsByFrame(Piece piece)
    {
        return [.. GetWriter().GetPlacementsByFrame([piece], 1, 0, piece.Animate!.FrameCount).SelectMany(frame => frame).OfType<GFX.PlaceObject>()];
    }

    private static PieceWriter GetWriter()
    {
        return new PieceWriter(GFX.Read(GameScreenTests.GetGame()), new Dictionary<string, TextureSize>());
    }
}
