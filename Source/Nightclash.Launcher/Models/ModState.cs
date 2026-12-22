namespace Nightclash.Launcher.Models;

/// <summary>
/// What stands between the player and a match, in the order it has to be solved.
/// </summary>
public enum ModState
{
    /// <summary>
    /// ELDEN RING NIGHTREIGN is in none of this PC's Steam libraries.
    /// </summary>
    GameNotFound,

    /// <summary>
    /// The game is there, Seamless Co-op is not.
    /// </summary>
    SeamlessCoopNotInstalled,

    /// <summary>
    /// The game and Seamless Co-op are there, Nightclash is not.
    /// </summary>
    ModNotInstalled,

    /// <summary>
    /// Nightclash is installed, but some of its files are gone.
    /// </summary>
    FilesMissing,

    /// <summary>
    /// The game is open right now.
    /// </summary>
    GameRunning,

    /// <summary>
    /// Everything is in place.
    /// </summary>
    Ready,
}
