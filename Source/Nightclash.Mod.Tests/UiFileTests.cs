using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Nightclash.GameApi.Repositories;
using Nightclash.GameApi.UI;
using Nightclash.Gfx.Checks;
using Nightclash.Gfx.Files;
using Nightclash.Gfx.Models;
using Nightclash.Gfx.Writing;
using Nightclash.Shared;
using Nightclash.Shared.UI;
using Nightclash.Shared.UI.Models;
using Nightclash.Shared.UI.Names;

namespace Nightclash.Mod.Tests;

/// <summary>
/// The JSON files of our screens, HUD texts and banners (UI_EDITOR.md).
/// </summary>
public class UiFileTests
{
    private static readonly string Folder = Path.GetFullPath(Path.Combine(GetTestsFolder(), "..", "Nightclash.Shared", "UI"));

    public static TheoryData<string> Files =>
        [.. Directory.EnumerateFiles(Folder, "*.json", SearchOption.AllDirectories).Select(path => Path.GetRelativePath(Folder, path).Replace('\\', '/'))];

    [Theory]
    [MemberData(nameof(Files))]
    public void TheNamesAreTheOnesOfTheFile(string path)
    {
        UiFile file = GetFile(path);
        string names = Path.Combine(Folder, "Names", PieceNames.GetClassName(Path.GetFileNameWithoutExtension(path)) + ".cs");

        string? written = File.Exists(names) ? File.ReadAllText(names).ReplaceLineEndings() : null;

        Assert.Equal(PieceNames.HasNames(file) ? PieceNames.GetCode(file, path).ReplaceLineEndings() : null, written);
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void TheBuildAcceptsThePieces(string path)
    {
        Piece[] pieces = GetPieces(GetFile(path));

        ScreenChecks.CheckPieces(pieces, GetTexturesOf(pieces));
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void SavingAFileAsItIsChangesNothing(string path)
    {
        string text = File.ReadAllText(Path.Combine(Folder, path)).ReplaceLineEndings("\n");

        Assert.Equal(text, UiFileText.GetText(GetFile(path)).ReplaceLineEndings("\n"));
    }

    [Fact]
    public void TwoPiecesWithTheSameConstantAreAnError()
    {
        const string Json = """
            { "kind": "screen", "file": "99_900_test", "pieces": [
              { "type": "picture", "name": "RowName", "width": 10, "height": 10 },
              { "type": "group", "name": "Row", "pieces": [{ "type": "picture", "name": "Name", "width": 10, "height": 10 }] }
            ] }
            """;
        using var json = new MemoryStream(Encoding.UTF8.GetBytes(Json));
        UiFile file = UiJson.GetFile(json);

        Assert.Throws<InvalidDataException>(() => PieceNames.GetCode(file, "Screens/test.json"));
    }

    [Fact]
    public void AWordTheFormatDoesNotHaveIsAnError()
    {
        Assert.Throws<JsonException>(() => GetPiece("""{ "type": "text", "size": 20, "colour": "#FFFFFF" }"""));
    }

    [Fact]
    public void WhatAFileDoesNotSayHasItsUsualValue()
    {
        var text = (TextPiece)GetPiece("""{ "size": 20, "type": "text" }""");
        var texture = (TexturePiece)GetPiece("""{ "type": "texture", "texture": "MENU_In_bg_00" }""");

        Assert.Equal("#C4C9CE", text.Color);
        Assert.Equal(1, texture.Opacity);
    }

    [Theory]
    [InlineData("""{ "type": "text", "name": "Two words", "width": 10, "height": 10, "size": 20 }""")]
    [InlineData("""{ "type": "text", "name": "Title", "size": 20 }""")]
    [InlineData("""{ "type": "texture", "name": "Line", "width": 10, "height": 10, "texture": "MENU_not_in_the_game" }""")]
    [InlineData("""{ "type": "group", "name": "Row", "repeat": { "count": 2 }, "exceptions": [ { "copy": 2, "piece": "Name", "color": "#FFFFFF" } ], "pieces": [] }""")]
    [InlineData("""{ "type": "fill", "width": 10, "height": 10, "color": "#000000", "animate": { "opacity": [ { "frame": 5, "value": 0 }, { "frame": 5, "value": 1 } ] } }""")]
    public void TheBuildStopsAtAMistake(string piece)
    {
        Assert.Throws<InvalidDataException>(() => ScreenChecks.CheckPieces([GetPiece(piece)], new Dictionary<string, TextureSize>()));
    }

    [Theory]
    [InlineData(MarkEase.Steady, 0.5)]
    [InlineData(MarkEase.Out, 0.75)]
    [InlineData(MarkEase.In, 0.25)]
    [InlineData(MarkEase.Hold, 0)]
    public void TheFramesBetweenTwoMarksFollowTheEase(MarkEase ease, double halfway)
    {
        AnimationMark[] marks = [new AnimationMark { Frame = 10, Value = 0 }, new AnimationMark { Frame = 20, Value = 1, Ease = ease }];

        Assert.Equal(0, AnimationFrames.GetValue(marks, 0, still: 9));
        Assert.Equal(halfway, AnimationFrames.GetValue(marks, 15, still: 9));
        Assert.Equal(1, AnimationFrames.GetValue(marks, 30, still: 9));
        Assert.Equal(9, AnimationFrames.GetValue([], 15, still: 9));
    }

    [Fact]
    public void EveryPartOfTheScoreboardIsOnTheScreen()
    {
        ScreenFile scoreboard = ScreenFileRepository.GetScreenFile(ScoreboardNames.File);
        GroupPiece rows = scoreboard.Pieces.OfType<GroupPiece>().Single();
        PieceRepeat repeat = rows.Repeat!;

        Assert.All(scoreboard.Pieces.Where(piece => piece is not GroupPiece), piece => AssertIsOnTheScreen(piece.X, piece.Y, piece.Width, piece.Height));
        foreach (Piece piece in rows.Pieces)
        {
            AssertIsOnTheScreen(rows.X + piece.X, rows.Y + piece.Y, piece.Width, piece.Height);
            AssertIsOnTheScreen(rows.X + piece.X, rows.Y + (repeat.Count - 1) * repeat.Y + piece.Y, piece.Width, piece.Height);
        }
        AssertIsOnTheScreen(scoreboard.Rows!.X, scoreboard.Rows.Y, RowsPlace.RowWidth, RowsPlace.RowHeight);
    }

    [Fact]
    public void AScreenHasAPartForEachCopyOfARow()
    {
        var screen = new Screen(ScoreboardNames.File, "");

        Part first = screen.Find(ScoreboardNames.GetRow(0));
        Part last = screen.Find(ScoreboardNames.GetRow(ScoreboardNames.RowCount - 1));

        Assert.Equal("Row5/Hero", screen.Picture(ScoreboardNames.GetRowHero(5)).Name);
        Assert.Equal(first.X, last.X);
        Assert.Equal(first.Y + 5 * 94, last.Y);
    }

    [Fact]
    public void WhatTheModPlaysIsNotSeenBeforeAndAfter()
    {
        ScreenFile test = ScreenFileRepository.GetScreenFile(AnimationTestNames.File);
        AnimationMark[] opacity = test.Pieces.Single(piece => piece.Name == AnimationTestNames.Point).Animate!.Opacity;

        Assert.Equal(0, opacity[0].Value);
        Assert.Equal(0, opacity[^1].Value);
    }

    /// <summary>
    /// The mod plays a banner by the number in its name, and Arena waits for the score as long as it is told to.
    /// </summary>
    [Fact]
    public void TheArenaPlaysOurBanners()
    {
        const int MsPerSecond = 1000;

        var countdown = (BannerFile)GetFile("Banners/countdown.json");
        var score = (BannerFile)GetFile("Banners/round-score.json");
        var freeForAllScore = (BannerFile)GetFile("Banners/free-for-all-score.json");

        Assert.Equal($"TextEffect_{ArenaCountdown.Style}", countdown.Replaces);
        Assert.Equal($"TextEffect_{ArenaScoreScreen.Style}", score.Replaces);
        Assert.Equal($"TextEffect_{FreeForAllScoreScreen.Style}", freeForAllScore.Replaces);
        Assert.True(score.Frames * MsPerSecond / PieceAnimation.FramesPerSecond > ArenaScoreScreen.ShownMs);
        Assert.Equal(score.Frames, freeForAllScore.Frames);
    }

    private static void AssertIsOnTheScreen(int x, int y, int width, int height)
    {
        Assert.InRange(x, 0, 1920 - width);
        Assert.InRange(y, 0, 1080 - height);
    }

    private static UiFile GetFile(string path)
    {
        using FileStream json = File.OpenRead(Path.Combine(Folder, path));
        return UiJson.GetFile(json);
    }

    private static Piece GetPiece(string json)
    {
        using var file = new MemoryStream(System.Text.Encoding.UTF8.GetBytes($$"""{ "kind": "screen", "file": "test", "pieces": [ {{json}} ] }"""));
        return ((ScreenFile)UiJson.GetFile(file)).Pieces.Single();
    }

    private static Piece[] GetPieces(UiFile file)
    {
        return file switch
        {
            ScreenFile screen => screen.Pieces,
            ChangeFile change => [.. change.Add.SelectMany(added => added.Pieces)],
            BannerFile banner => banner.Pieces,
            _ => [],
        };
    }

    /// <summary>
    /// The textures the pieces name, as if the game had them all: the game's own files are not here.
    /// </summary>
    private static Dictionary<string, TextureSize> GetTexturesOf(Piece[] pieces)
    {
        IEnumerable<Piece> all = pieces.Concat(pieces.OfType<GroupPiece>().SelectMany(group => group.Pieces));
        return all.OfType<TexturePiece>().DistinctBy(piece => piece.Texture).ToDictionary(piece => piece.Texture, _ => new TextureSize { Width = 1, Height = 1 });
    }

    private static string GetTestsFolder([CallerFilePath] string file = "")
    {
        return Path.GetDirectoryName(file)!;
    }
}
