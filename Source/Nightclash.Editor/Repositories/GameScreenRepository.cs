using System.Collections.Concurrent;
using Nightclash.Gfx.Files;
using Nightclash.Gfx.Models;
using Nightclash.Gfx.Reading;

namespace Nightclash.Editor.Repositories;

/// <summary>
/// The game's own screens, from the unpacked game. They are only read.
/// </summary>
public sealed class GameScreenRepository
{
    private readonly string unpackedFolder;
    private readonly ConcurrentDictionary<string, GameScreen> screens = []; // the files do not change while the editor is open

    public GameScreenRepository(string unpackedFolder)
    {
        this.unpackedFolder = unpackedFolder;
    }

    /// <summary>
    /// The names of all of them. Empty when the game is not unpacked on this PC.
    /// </summary>
    public List<string> GetNames()
    {
        return UnpackedGame.GetScreenNames(unpackedFolder);
    }

    /// <summary>
    /// The pieces of a screen. Null when there is none with that name.
    /// </summary>
    public GameScreen? GetScreen(string name)
    {
        if (screens.TryGetValue(name, out GameScreen? known))
        {
            return known;
        }
        byte[]? file = GetFile(name);
        return file != null ? screens.GetOrAdd(name, ScreenReader.GetScreen(name, file)) : null;
    }

    /// <summary>
    /// The layout file itself. Null when there is none with that name.
    /// </summary>
    public byte[]? GetFile(string name)
    {
        return UnpackedGame.GetScreen(unpackedFolder, name);
    }
}
