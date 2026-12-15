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
    /// <param name="localSteamId">Our Steam id, for the Roundtable, where the game does not fill it (0 = leave it unknown).</param>
    public static Session GetCurrent(ulong localSteamId = 0) => new(PlayerRepository.GetPlayers(localSteamId));

    /// <summary>
    /// Correlate the player list with the actual member vector. Do not use Player.SteamId:
    /// its local fallback is available even before the character has a network session.
    /// A transition during the read invalidates the snapshot.
    /// </summary>
    public static SessionSlots? ReadSlots(Session session)
    {
        try
        {
            nint manager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.SessionManager);
            nint world = (nint)GetWorldId();
            if (manager == 0 || world == 0)
                return null;
            int capacity = GameMemory.Read<int>(world + Offsets.WorldCharacterManager.PlayerListCapacity);
            nint entries = GameMemory.Read<nint>(world + Offsets.WorldCharacterManager.PlayerListEntries);
            nint begin = GameMemory.Read<nint>(manager + Offsets.SessionManager.MembersBegin);
            nint end = GameMemory.Read<nint>(manager + Offsets.SessionManager.MembersEnd);
            const int stride = Offsets.SessionManager.MemberStride;
            if (entries == 0 || capacity is < 1 or > 6 || end < begin || end - begin > capacity * stride ||
                (end - begin) % stride != 0 || (begin == 0 && end != 0))
                return null;

            ulong host = GameMemory.Read<ulong>(manager + Offsets.SessionManager.HostSteamId);
            HashSet<ulong> members = [];
            for (nint member = begin; member < end; member += stride)
            {
                ulong id = GameMemory.Read<ulong>(member + Offsets.SessionManager.MemberSteamId);
                if (id != 0)
                    members.Add(id);
            }

            List<PlayerSlot> slots = [];
            for (int i = 0; i < capacity; i++)
            {
                nint actor = GameMemory.Read<nint>(entries + i * Offsets.WorldCharacterManager.PlayerListEntrySize);
                if (actor == 0)
                    continue;
                Player? player = session.Players.Find(p => p.Slot == i && p.Address == actor);
                if (player == null || GameMemory.Read<ulong>(actor + Offsets.Character.Handle) != player.Handle)
                    return null;
                nint connection = GameMemory.Read<nint>(actor + Offsets.Player.Session);
                PlayerSessionKind kind = connection == 0 ? PlayerSessionKind.Unavailable :
                    (GameMemory.Read<nint>(connection) - GameMemory.ExeBase) switch
                    {
                        Offsets.CharacterSession.DebugTable => PlayerSessionKind.Debug,
                        Offsets.CharacterSession.NetworkTable => PlayerSessionKind.Network,
                        Offsets.CharacterSession.NullTable => PlayerSessionKind.Null,
                        _ => PlayerSessionKind.Unknown
                    };
                ulong key = kind == PlayerSessionKind.Network ?
                    GameMemory.Read<ulong>(connection + Offsets.CharacterSession.SteamId) : 0;
                bool member = members.Contains(key);
                slots.Add(new(i, player.SessionId, kind, GameMemory.Read<nint>(actor + Offsets.Player.GameData) != 0,
                    member, member && key == host));
            }
            if (world != GetWorldId() || slots.Count != session.Players.Count ||
                manager != GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.SessionManager) ||
                begin != GameMemory.Read<nint>(manager + Offsets.SessionManager.MembersBegin) ||
                end != GameMemory.Read<nint>(manager + Offsets.SessionManager.MembersEnd))
                return null;
            return new(capacity, members.Count, slots);
        }
        catch (InvalidOperationException) { return null; }
    }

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
