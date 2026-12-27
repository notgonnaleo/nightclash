namespace Nightclash.Shared.UI.Models;

/// <summary>
/// What is different in one copy of a group.
/// </summary>
public sealed class CopyException
{
    /// <summary>
    /// Which copy. The first one is 0.
    /// </summary>
    public required int Copy { get; init; }

    /// <summary>
    /// The name of the text in it.
    /// </summary>
    public required string Piece { get; init; }

    /// <summary>
    /// Its color there.
    /// </summary>
    public required string Color { get; init; }
}
