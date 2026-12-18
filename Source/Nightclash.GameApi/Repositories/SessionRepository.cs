using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// Reads the players the game has loaded and its online session (CSSessionManager).
/// </summary>
public static class SessionRepository
{
    const int HostRole = 3, ClientRole = 6;

    /// <summary>
    /// The session now. The modules get this tick's from the mod thread; a job on the game thread runs later, so it asks for its own.
    /// </summary>
    public static Session GetCurrent() => new(PlayerRepository.GetPlayers());

    internal static long GetWorldId() => GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);

    /// <summary>
    /// Whether this game hosts the session, joined one, or is in none. Known on every game as soon as the session exists,
    /// before the other players' characters load.
    /// </summary>
    internal static SessionRole GetRole()
    {
        nint sessionManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.SessionManager);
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
