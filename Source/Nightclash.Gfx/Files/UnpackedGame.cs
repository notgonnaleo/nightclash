namespace Nightclash.Gfx.Files;

/// <summary>
/// The game's own files, unpacked on this PC. They are never in the repository.
/// </summary>
public static class UnpackedGame
{
    /// <summary>
    /// Where they are, unless a program is told another folder with --unpacked.
    /// </summary>
    // TODO: Change this to appsettings or user-secrets maybe will be easier for setting up.
    public const string DefaultFolder = @"Z:\Tools\nr-unpacked\1.03.3";

    /// <summary>
    /// The names of the game's screens, without ".gfx". Empty when the game is not unpacked on this PC.
    /// </summary>
    public static List<string> GetScreenNames(string folder)
    {
        string menu = Path.Combine(folder, "menu");
        if (!Directory.Exists(menu))
        {
            return [];
        }
        return [.. Directory.EnumerateFiles(menu, "*.gfx").Select(path => Path.GetFileNameWithoutExtension(path)).Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// The layout file of a screen. Null when the game has none with that name.
    /// </summary>
    public static byte[]? GetScreen(string folder, string name)
    {
        return GetScreenNames(folder).Contains(name) ? File.ReadAllBytes(Path.Combine(folder, "menu", name + ".gfx")) : null;
    }
}
