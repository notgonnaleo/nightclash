namespace Nightclash.Shared.UI.Models;

/// <summary>
/// The difference to a screen of the game. What it does not say stays as the game has it.
/// </summary>
public sealed class ChangeFile : UiFile
{
    /// <summary>
    /// The SHA-256 of the game's file it was made for. With another one the build stops: a game patch may have moved everything.
    /// </summary>
    public required string Original { get; init; }

    /// <summary>
    /// The game's pieces that move, get another size or are hidden.
    /// </summary>
    public PieceChange[] Change { get; set; } = [];

    /// <summary>
    /// New pieces.
    /// </summary>
    public AddedPieces[] Add { get; set; } = [];
}
