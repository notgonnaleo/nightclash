using Nightclash.Mod.Game;
using Nightclash.Mod.Models;

namespace Nightclash.Mod.Repositories;

/// <summary>
/// Reads and prepares the game's online session (CSSessionManager).
/// </summary>
public static unsafe class SessionRepository
{
    const int HostRole = 3, ClientRole = 6;
    const int RoundtableProtocol = 5, MapReentryReadyProtocol = 7;
    // Native initializer writes protocol 7 and clears the map reentry counter at +0x74C.
    static ReadOnlySpan<byte> PrepareMapReentryBytes =>
        [0xC7, 0x41, 0x10, 0x07, 0x00, 0x00, 0x00, 0xC7, 0x81, 0x4C, 0x07, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xC3];

    public static bool IsRoundtableProtocol(nint exeBase) => ReadProtocol(exeBase) == RoundtableProtocol;
    public static bool IsMapReentryReady(nint exeBase) => ReadProtocol(exeBase) == MapReentryReadyProtocol;

    static int ReadProtocol(nint exeBase)
    {
        nint session = GameMemory.Read<nint>(exeBase + Offsets.Executable.SessionManager);
        return session == 0 ? 0 : GameMemory.Read<int>(session + Offsets.SessionManager.Protocol);
    }

    /// <summary>Game thread. Prepares the matched two-player session for the map loader without starting an expedition.</summary>
    public static bool PrepareArenaMapReentry(nint exeBase, bool isHost, ulong localId, ulong opponentId)
    {
        nint session = GameMemory.Read<nint>(exeBase + Offsets.Executable.SessionManager);
        if (session == 0 || GameMemory.Read<int>(session + Offsets.SessionManager.Role) != (isHost ? HostRole : ClientRole) ||
            GameMemory.Read<int>(session + Offsets.SessionManager.Protocol) != RoundtableProtocol)
            return false;

        nint begin = GameMemory.Read<nint>(session + Offsets.SessionManager.PeersBegin);
        nint end = GameMemory.Read<nint>(session + Offsets.SessionManager.PeersEnd);
        if (begin == 0 || end - begin != 2 * Offsets.SessionManager.PeerSize)
            return false;
        ulong first = GameMemory.Read<ulong>(begin + Offsets.SessionManager.PeerSteamId);
        ulong second = GameMemory.Read<ulong>(begin + Offsets.SessionManager.PeerSize + Offsets.SessionManager.PeerSteamId);
        if (!((first == localId && second == opponentId) || (first == opponentId && second == localId)))
            return false;

        nint function = exeBase + Offsets.GameFunctions.PrepareMapReentry;
        ReadOnlySpan<byte> expected = PrepareMapReentryBytes;
        Span<byte> actual = stackalloc byte[expected.Length];
        if (!GameMemory.TryReadBytes(function, actual) || !actual.SequenceEqual(expected))
            throw new InvalidOperationException($"exe+0x{Offsets.GameFunctions.PrepareMapReentry:X} does not match the native map reentry initializer");

        ((delegate* unmanaged<nint, void>)function)(session);
        return GameMemory.Read<int>(session + Offsets.SessionManager.Protocol) == MapReentryReadyProtocol;
    }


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
