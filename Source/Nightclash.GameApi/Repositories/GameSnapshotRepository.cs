using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// Builds the GameSnapshot: the players the game has loaded, our role in the online session (CSSessionManager) and which
/// world is loaded.
/// </summary>
public static class GameSnapshotRepository
{
    /// <summary>
    /// What the game looks like now. The modules get this tick's from the mod thread; a job on the game thread runs later, so
    /// it asks for its own.
    /// </summary>
    public static GameSnapshot GetGameSnapshot() => new()
    {
        Players = PlayerRepository.GetPlayers(),
        Role = GetSessionRole(),
        WorldId = GetWorldId(),
    };

    private static long GetWorldId() => GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);

    /// <summary>
    /// Whether this game hosts the session, joined one, or is in none. Known on every game as soon as the session exists,
    /// before the other players' characters load.
    /// </summary>
    private static SessionRole GetSessionRole()
    {
        // The game's own role numbers; any other number counts as no session (what the others mean is not known).
        const int HostRole = 3, ClientRole = 6;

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
