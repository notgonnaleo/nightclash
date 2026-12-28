namespace Nightclash.Shared.UI.Models;

/// <summary>
/// A big animated text in the middle of the screen, in the place of one of the game's that no banner plays.
/// </summary>
public sealed class BannerFile : UiFile
{
    /// <summary>
    /// The SHA-256 of the game's file it was made for. With another one the build stops.
    /// </summary>
    public required string Original { get; init; }

    /// <summary>
    /// The game's animation it takes the place of ("TextEffect_100").
    /// </summary>
    public required string Replaces { get; init; }

    /// <summary>
    /// How many frames it has, at 30 a second.
    /// </summary>
    public required int Frames { get; init; }

    /// <summary>
    /// What is in it, the last one in front. The game writes its texts in the ones called Text_0 to Text_2.
    /// </summary>
    public required Piece[] Pieces { get; init; }
}
