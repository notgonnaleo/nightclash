using Nightclash.Mod.Game;
using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Services;

/// <summary>
/// Read-only snapshots of the game state involved in the arena transfer. Reads can fail during a world reload.
/// </summary>
internal static class ArenaTransferDiagnostics
{
    // CSSessionManager fields from MEMORY_MAP §25.
    const int ProtocolState = 0x10, MigrationEnabled = 0x1E, HostSteamId = 0xA0, LastEndCode = 0x6BC;
    const int PlayersBegin = 0x78, PlayersEnd = 0x80, PlayerEntrySize = 0xF0, PlayerSteamId = 0x10;
    const int MaxSessionPlayers = 6;

    public static string Capture(nint exeBase, List<Player> players)
    {
        string world = ReadSection(() => $"0x{GameMemory.Read<nint>(exeBase + Offsets.Executable.WorldChrManSlot):X}");
        string session = ReadSection(() => ReadSession(exeBase));
        string lobby = ReadSection(() => ReadLobby(exeBase));
        string warpFlag = ReadSection(() => EventFlagRepository.IsOn(exeBase, GameFlags.Arena.WarpFlag).ToString());
        string characters = string.Join(", ", players.Select(p =>
            $"slot={p.Slot}/steam={p.SteamId}/session=0x{p.SessionId:X}/map=0x{p.MapId:X8}/type={p.CharacterTypeId}/team={p.Team}"));

        return $"world={world} warpFlag={warpFlag} session=({session}) gameLobby=({lobby}) characters=[{characters}]";
    }

    static string ReadSession(nint exeBase)
    {
        nint session = GameMemory.Read<nint>(exeBase + Offsets.Executable.SessionManager);
        if (session == 0)
            return "absent";

        int role = GameMemory.Read<int>(session + Offsets.SessionManager.Role);
        int protocol = GameMemory.Read<int>(session + ProtocolState);
        byte migration = GameMemory.Read<byte>(session + MigrationEnabled);
        ulong host = GameMemory.Read<ulong>(session + HostSteamId);
        uint endCode = GameMemory.Read<uint>(session + LastEndCode);
        string peers = ReadSection(() => ReadPeers(session));
        return $"role={role} protocol={protocol} migration=0x{migration:X2} host={host} lastEndCode=0x{endCode:X8} peers={peers}";
    }

    static string ReadPeers(nint session)
    {
        nint begin = GameMemory.Read<nint>(session + PlayersBegin);
        nint end = GameMemory.Read<nint>(session + PlayersEnd);
        long bytes = end - begin;
        if (bytes == 0)
            return "[]";
        if (begin == 0 || bytes < 0 || bytes > MaxSessionPlayers * PlayerEntrySize || bytes % PlayerEntrySize != 0)
            return "unavailable (invalid session vector)";

        var peers = new List<ulong>();
        for (int offset = 0; offset < bytes; offset += PlayerEntrySize)
            peers.Add(GameMemory.Read<ulong>(begin + offset + PlayerSteamId));
        return $"[{string.Join(", ", peers)}]";
    }

    static string ReadLobby(nint exeBase)
    {
        nint lobby = GameMemory.Read<nint>(exeBase + Offsets.Executable.GameLobby);
        if (lobby == 0)
            return "absent";

        uint active = GameMemory.Read<uint>(lobby + Offsets.GameLobby.Active);
        byte state = GameMemory.Read<byte>(lobby + Offsets.GameLobby.State);
        (_, int members) = GameLobbyRepository.Read(exeBase);
        return $"active={active} state={state} members={members}";
    }

    static string ReadSection(Func<string> read)
    {
        try
        {
            return read();
        }
        catch (Exception error) when (error is InvalidOperationException or DivideByZeroException)
        {
            return "unavailable (memory read failed)";
        }
    }
}
