using System.Numerics;
using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// Reads the players the game has loaded and its online session (CSSessionManager).
/// </summary>
public static class SessionRepository
{
    // PlayerIns selects its own manipulator. Its base constructor records the owning
    // character. Never infer controllability from a place in the player list alone.
    static PlayerInputKind ReadInput(nint actor, nint input)
    {
        if (input == 0)
            return PlayerInputKind.Missing;
        var kind = (GameMemory.Read<nint>(input) - GameMemory.ExeBase) switch
        {
            Offsets.Player.Input.PadTable => PlayerInputKind.Gamepad,
            Offsets.Player.Input.NetworkTable => PlayerInputKind.Network,
            Offsets.Player.Input.ReplayTable => PlayerInputKind.Replay,
            Offsets.Player.Input.ComputerTable => PlayerInputKind.Computer,
            _ => PlayerInputKind.Unknown
        };
        if (kind != PlayerInputKind.Unknown && GameMemory.Read<nint>(input + Offsets.Player.Input.Owner) != actor)
            return PlayerInputKind.WrongOwner;
        return kind;
    }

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
            List<(nint Actor, nint Connection, nint Data, nint Input)> bindings = [];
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
                nint data = GameMemory.Read<nint>(actor + Offsets.Player.GameData);
                nint input = GameMemory.Read<nint>(actor + Offsets.Player.Manipulator);
                bindings.Add((actor, connection, data, input));
                int? serial = null;
                if (kind == PlayerSessionKind.Debug && connection == GameMemory.Read<nint>(actor + Offsets.Player.LocalSession) &&
                    data != 0 && GameMemory.Read<nint>(data) == GameMemory.ExeBase + Offsets.Player.GameDataTable)
                {
                    int instance = GameMemory.Read<int>(actor + Offsets.Player.LocalSessionSerial);
                    if (instance >= 0)
                        serial = instance;
                }
                slots.Add(new(i, player.SessionId, kind, data != 0, member, member && key == host, key,
                    false, false, ReadInput(actor, input), serial));
            }

            if (world != GetWorldId() || entries != GameMemory.Read<nint>(world + Offsets.WorldCharacterManager.PlayerListEntries))
                return null;
            for (int i = 0; i < slots.Count; i++)
            {
                var (actor, connection, data, input) = bindings[i];
                PlayerSlot slot = slots[i];
                if (actor != GameMemory.Read<nint>(entries + slot.Index * Offsets.WorldCharacterManager.PlayerListEntrySize) ||
                    input != GameMemory.Read<nint>(actor + Offsets.Player.Manipulator) ||
                    connection != GameMemory.Read<nint>(actor + Offsets.Player.Session) ||
                    data != GameMemory.Read<nint>(actor + Offsets.Player.GameData) ||
                    (slot.LocalSerial is { } serial && (serial != GameMemory.Read<int>(actor + Offsets.Player.LocalSessionSerial) ||
                        connection != GameMemory.Read<nint>(actor + Offsets.Player.LocalSession))) ||
                    slot.SessionId != GameMemory.Read<ulong>(actor + Offsets.Character.SessionId))
                    return null;
                slots[i] = slot with
                {
                    SharedData = data != 0 && bindings.Count(b => b.Data == data) > 1,
                    SharedSession = connection != 0 && bindings.Count(b => b.Connection == connection) > 1
                };
            }
            if (world != GetWorldId() || slots.Count != session.Players.Count ||
                manager != GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.SessionManager) ||
                begin != GameMemory.Read<nint>(manager + Offsets.SessionManager.MembersBegin) ||
                end != GameMemory.Read<nint>(manager + Offsets.SessionManager.MembersEnd))
                return null;
            return new(capacity, [.. members.Order()], slots);
        }
        catch (InvalidOperationException) { return null; }
    }

    public static float? StaminaFraction(Player player)
    {
        try
        {
            nint modules = GameMemory.Read<nint>(player.Address + Offsets.Character.Modules);
            if (modules == 0)
                return null;
            nint data = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Data);
            if (data == 0)
                return null;
            int maximum = GameMemory.Read<int>(data + Offsets.CharacterDataModule.MaxStamina);
            int value = GameMemory.Read<int>(data + Offsets.CharacterDataModule.Stamina);
            if (maximum <= 0 || GameMemory.Read<ulong>(player.Address + Offsets.Character.Handle) != player.Handle)
                return null;
            return Math.Clamp((float)value / maximum, 0, 1);
        }
        catch (InvalidOperationException) { return null; }
    }

    // Snapshot living field enemies in the same coordinate frame as players.
    // The set can stream out between reads. Never retain native entries.
    public static List<Vector3> FieldBossPositions(LocalPlayer local)
    {
        List<Vector3> points = [];
        try
        {
            nint world = (nint)GetWorldId();
            nint set = world + Offsets.WorldCharacterManager.OpenFieldSet;
            if (world == 0 || GameMemory.Read<nint>(set) != GameMemory.ExeBase + Offsets.WorldCharacterManager.OpenFieldTable)
                return points;
            int capacity = GameMemory.Read<int>(set + 0x10);
            nint entries = GameMemory.Read<nint>(set + 0x18);
            if (capacity is <= 0 or > 4096 || entries == 0)
                return points;
            var pairs = new nint[capacity * 2];
            if (!GameMemory.TryReadBytes(entries, MemoryMarshal.AsBytes(pairs.AsSpan())))
                return points;
            var origin = GameMemory.Read<Vector3>(local.Address + Offsets.Character.GridOrigin);
            for (int i = 0; i < pairs.Length; i += 2)
            {
                nint enemy = pairs[i];
                if (enemy == 0)
                    continue;
                try
                {
                    if (GameMemory.Read<nint>(enemy) != GameMemory.ExeBase + Offsets.WorldCharacterManager.EnemyTable)
                        continue;
                    var team = GameMemory.Read<TeamType>(enemy + Offsets.Character.Team);
                    if (team is not (TeamType.Boss or TeamType.Enemy))
                        continue;
                    nint modules = GameMemory.Read<nint>(enemy + Offsets.Character.Modules);
                    if (modules == 0)
                        continue;
                    nint data = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Data);
                    nint physics = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Physics);
                    if (data == 0 || physics == 0 || GameMemory.Read<int>(data + Offsets.CharacterDataModule.Hp) <= 0 ||
                        (team != TeamType.Boss && GameMemory.Read<int>(data + Offsets.CharacterDataModule.MaxHp) <= 1000) ||
                        GameMemory.Read<nint>(physics + Offsets.CharacterModule.Owner) != enemy)
                        continue;
                    var point = GameMemory.Read<Vector3>(physics + Offsets.CharacterPhysicsModule.Position) - origin;
                    if (float.IsFinite(point.LengthSquared()))
                        points.Add(point);
                }
                catch (InvalidOperationException) { /* streamed out */ }
            }
            if (world != GetWorldId())
                points.Clear();
        }
        catch (InvalidOperationException) { points.Clear(); }
        return points;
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
