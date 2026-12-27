using System.Text.Json;
using Nightclash.Editor.Models;
using Nightclash.Editor.Repositories;

namespace Nightclash.Mod.Tests;

/// <summary>
/// What the UI editor's server does with the files of our screens.
/// </summary>
public sealed class ScreenRepositoryTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("nightclash-editor").FullName;
    private readonly string screens;
    private readonly GameScreenRepository gameScreens;
    private readonly ScreenRepository repository;

    public ScreenRepositoryTests()
    {
        string gallery = Path.Combine(folder, "gallery");
        screens = Path.Combine(folder, "UI", "Screens");
        Directory.CreateDirectory(gallery);
        Directory.CreateDirectory(screens);
        Directory.CreateDirectory(Path.Combine(folder, "UI", "Names"));
        File.WriteAllText(Path.Combine(gallery, "textures.js"), """const textures = [{"name":"MENU_Line","width":100,"height":8,"screens":[]}];""");
        Directory.CreateDirectory(Path.Combine(folder, "UI", "GameChanges"));
        Directory.CreateDirectory(Path.Combine(folder, "game", "menu"));
        File.WriteAllBytes(Path.Combine(folder, "game", "menu", "01_test.gfx"), GameScreenTests.GetGame());
        gameScreens = new GameScreenRepository(Path.Combine(folder, "game"));
        repository = new ScreenRepository(Path.Combine(folder, "UI"), new TextureRepository(gallery), gameScreens);
    }

    public void Dispose()
    {
        Directory.Delete(folder, recursive: true);
    }

    [Fact]
    public void NewScreensTakeTheNextFreeNumber()
    {
        repository.CreateScreen("room");
        OpenScreen second = repository.CreateScreen("match-found");

        Assert.Equal("99_001_match_found", second.Content.GetProperty("file").GetString());
        Assert.Equal(["match-found", "room"], repository.GetScreens().Select(screen => screen.Name));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Room")]
    [InlineData("match found")]
    [InlineData("..")]
    [InlineData("../room")]
    [InlineData("C:\\room")]
    [InlineData("room\n")]
    public void OnlyAPlainNameMakesAScreen(string name)
    {
        Assert.Throws<InvalidDataException>(() => repository.CreateScreen(name));
        Assert.Null(repository.GetScreen(name));
        Assert.Empty(Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories));
    }

    [Fact]
    public void AScreenIsNotMadeTwice()
    {
        repository.CreateScreen("room");

        Assert.Throws<InvalidDataException>(() => repository.CreateScreen("room"));
    }

    [Fact]
    public void SavingWritesTheScreenAndItsNames()
    {
        OpenScreen screen = repository.CreateScreen("room");

        OpenScreen? saved = Save(screen, """{ "type": "texture", "name": "Top", "texture": "MENU_Line", "width": 100, "height": 8 }""");

        Assert.NotNull(saved);
        Assert.Equal(saved.Version, repository.GetScreen("room")!.Version);
        Assert.NotEqual(screen.Version, saved.Version);
        Assert.Contains("public const string Top", File.ReadAllText(Path.Combine(folder, "UI", "Names", "RoomNames.cs")));
    }

    [Fact]
    public void WhatSomebodyElseWroteIsNotLost()
    {
        const string Piece = """{ "type": "box", "width": 100, "height": 100 }""";

        OpenScreen screen = repository.CreateScreen("room");
        Save(screen, Piece);
        string text = File.ReadAllText(Path.Combine(screens, "room.json"));

        Assert.Null(Save(screen, "")); // still with the version of the empty screen
        Assert.Equal(text, File.ReadAllText(Path.Combine(screens, "room.json")));
    }

    [Fact]
    public void ABigTextCanBeOpened()
    {
        Directory.CreateDirectory(Path.Combine(folder, "UI", "Banners"));
        File.WriteAllText(Path.Combine(folder, "UI", "Banners", "countdown.json"),
            """{ "kind": "banner", "file": "01_test", "original": "00", "replaces": "TextEffect_100", "frames": 90, "pieces": [] }""");

        Assert.Equal(ScreenKind.Banner, Assert.Single(repository.GetScreens()).Kind);
        Assert.Equal(90, repository.GetScreen("countdown")!.Content.GetProperty("frames").GetInt32());
    }

    [Fact]
    public void ChangesToAGameScreenHaveTheirOwnFile()
    {
        OpenScreen made = repository.CreateScreen("list-place", GetChanges("""{ "piece": "List/Row", "x": 12 }"""));
        repository.UpdateScreen("list-place", new ScreenChange { Version = made.Version, Content = GetChanges("""{ "piece": "List/Row", "hidden": true }""") });

        ScreenInfo listed = Assert.Single(repository.GetScreens());
        Assert.Equal(ScreenKind.Change, listed.Kind);
        Assert.Equal("01_test", listed.File);
        Assert.Contains("\"hidden\": true", File.ReadAllText(Path.Combine(folder, "UI", "GameChanges", "list-place.json")));
    }

    [Theory]
    [InlineData("""{ "piece": "List/Row", "x": 2 }""")] // what the other file already does
    [InlineData("""{ "piece": "List/Nothing", "x": 2 }""")]
    public void ChangesTheBuildWouldStopAtAreNotSaved(string change)
    {
        repository.CreateScreen("first", GetChanges("""{ "piece": "List/Row", "x": 1 }"""));

        Assert.Throws<InvalidDataException>(() => repository.CreateScreen("second", GetChanges(change)));
        Assert.Null(repository.GetScreen("second"));
    }

    private JsonElement GetChanges(string change)
    {
        string original = gameScreens.GetScreen("01_test")!.Original;
        return JsonSerializer.Deserialize<JsonElement>($$"""{ "kind": "change", "file": "01_test", "original": "{{original}}", "change": [ {{change}} ] }""");
    }

    [Fact]
    public void OtherLineEndingsAreTheSameVersion()
    {
        OpenScreen screen = repository.CreateScreen("room");
        string path = Path.Combine(screens, "room.json");

        File.WriteAllText(path, File.ReadAllText(path).ReplaceLineEndings("\n"));

        Assert.Equal(screen.Version, repository.GetScreen("room")!.Version);
    }

    [Theory]
    [InlineData("""{ "type": "texture", "texture": "MENU_Nothing", "width": 100, "height": 8 }""")]
    [InlineData("""{ "type": "text", "name": "Low", "width": 100, "height": 20, "size": 30 }""")]
    [InlineData("""{ "type": "box", "name": "9lives", "width": 100, "height": 100 }""")]
    [InlineData("""{ "type": "circle", "width": 100, "height": 100 }""")]
    public void AScreenTheGameCannotShowIsNotSaved(string piece)
    {
        OpenScreen screen = repository.CreateScreen("room");

        Assert.Throws<InvalidDataException>(() => Save(screen, piece));
        Assert.Equal(screen.Version, repository.GetScreen("room")!.Version);
    }

    private OpenScreen? Save(OpenScreen screen, string pieces)
    {
        string file = screen.Content.GetProperty("file").GetString()!;
        using JsonDocument content = JsonDocument.Parse($$"""{ "kind": "screen", "file": "{{file}}", "pieces": [{{pieces}}] }""");
        return repository.UpdateScreen(screen.Name, new ScreenChange { Version = screen.Version, Content = content.RootElement });
    }
}
