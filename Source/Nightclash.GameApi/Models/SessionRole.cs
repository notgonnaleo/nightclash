namespace Nightclash.GameApi.Models;

/// <summary>
/// Our place in the game's online session with other players (CSSessionManager).
/// </summary>
public enum SessionRole
{
    /// <summary>
    /// No session (playing alone, at the title screen), or a state of the session we do not know.
    /// </summary>
    None,

    /// <summary>
    /// This game opened the session; the others joined it.
    /// </summary>
    Host,

    /// <summary>
    /// This game joined someone else's session.
    /// </summary>
    Client,
}
