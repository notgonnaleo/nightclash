namespace Nightclash.Launcher.Models;

/// <summary>
/// One of the 14 encrypted parts of a save file, opened.
/// </summary>
public class SaveEntry
{
    /// <summary>
    /// Where the part starts in the file.
    /// </summary>
    public required int Offset { get; init; }

    /// <summary>
    /// The first 16 bytes of the part, which its encryption needs.
    /// </summary>
    public required byte[] Iv { get; init; }

    /// <summary>
    /// The decrypted bytes.
    /// </summary>
    public required byte[] Data { get; init; }
}
