using System.Security.Cryptography;

namespace Nightclash.Gfx.Writing;

/// <summary>
/// The game's own layout files, as they come from the unpacked game.
/// </summary>
internal static class GameFile
{
    /// <summary>
    /// What tells one version of a file from another: its SHA-256.
    /// </summary>
    public static string GetHash(byte[] file)
    {
        return Convert.ToHexString(SHA256.HashData(file));
    }

    /// <summary>
    /// Throws when a file is not the one our UI file was made for: a game patch may have moved everything in it.
    /// </summary>
    public static void CheckOriginal(byte[] file, string name, string original)
    {
        string hash = GetHash(file);
        if (hash != original)
        {
            throw new InvalidDataException($"{name}.gfx is not the one our file was made for (its SHA-256 is {hash}). Check that everything is still in its place, then write this one in the JSON.");
        }
    }
}
