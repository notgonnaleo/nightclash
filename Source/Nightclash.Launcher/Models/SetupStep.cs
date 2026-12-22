namespace Nightclash.Launcher.Models;

/// <summary>
/// The steps of the setup, in order.
/// </summary>
public enum SetupStep
{
    /// <summary>
    /// Find ELDEN RING NIGHTREIGN.
    /// </summary>
    GameFolder,

    /// <summary>
    /// Install Seamless Co-op from the zip the player downloaded.
    /// </summary>
    SeamlessCoop,

    /// <summary>
    /// Download and install Nightclash.
    /// </summary>
    Nightclash,

    /// <summary>
    /// Choose the save to play with.
    /// </summary>
    Save,

    /// <summary>
    /// Nothing left to do.
    /// </summary>
    Done,
}
