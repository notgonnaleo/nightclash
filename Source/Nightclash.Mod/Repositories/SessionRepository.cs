using Nightclash.Mod.Game;
using Nightclash.Mod.Models;

namespace Nightclash.Mod.Repositories;

/// <summary>
/// Reads the game's online session (CSSessionManager).
/// </summary>
public static unsafe class SessionRepository
{
    const int HostRole = 3, ClientRole = 6;

    /// <summary>
    /// Whether this game hosts the session, joined one, or is in none. Known on every game as soon as the session exists,
    /// before the other players' characters load.
    /// </summary>
    public static SessionRole GetRole(nint exeBase)
    {
        nint sessionManager = GameMemory.Read<nint>(exeBase + Offsets.Executable.SessionManager);
        if (sessionManager == 0)
            return SessionRole.None;

        return GameMemory.Read<int>(sessionManager + Offsets.SessionManager.Role) switch
        {
            HostRole => SessionRole.Host,
            ClientRole => SessionRole.Client,
            _ => SessionRole.None,
        };
    }
}
