using Nightclash.Mod.Game;

namespace Nightclash.Mod.Repositories;

/// <summary>
/// The game's own multiplayer lobby and expedition start, called from the mod with no menu open, so a found match needs no
/// click: the lobby the Invite Members item makes (without its Steam window), leaving that lobby, and what the Commence button
/// does in a party (the leader sends the settings, every player marks itself ready; all ready = the game departs).
/// Every function marked GAME THREAD must run there (they allocate): call it from GameThreadService.Enqueue.
/// Each game function's first bytes are checked against game 1.03.3 first; a mismatch throws.
/// </summary>
public static unsafe class GameLobbyRepository
{
    static readonly byte[] StartLobbyJobBytes = [0x48, 0x89, 0x5C, 0x24, 0x10, 0x48, 0x89, 0x74];
    static readonly byte[] LeaveLobbyBytes = [0x48, 0x89, 0x5C, 0x24, 0x08, 0x57, 0x48, 0x83];
    static readonly byte[] SetTargetsBytes = [0x48, 0x89, 0x5C, 0x24, 0x08, 0x57, 0x48, 0x83];
    static readonly byte[] SendSettingsBytes = [0x40, 0x53, 0x48, 0x83, 0xEC, 0x50, 0x48, 0x8B];
    static readonly byte[] SetReadyBytes = [0x48, 0x89, 0x74, 0x24, 0x20, 0x57, 0x48, 0x83];

    const byte HeldState = 3;
    const byte AnyNumberOfPlayers = 0; // what the game's own Commence sends

    /// <summary>
    /// Whether the game holds a lobby now, and how many members it has. Any thread (reads only).
    /// </summary>
    public static (bool Held, int Members) Read(nint exeBase)
    {
        nint lobby = GameMemory.Read<nint>(exeBase + Offsets.Executable.GameLobby);
        if (lobby == 0)
            return (false, 0);
        bool held = GameMemory.Read<uint>(lobby + Offsets.GameLobby.Active) != 0 && GameMemory.Read<byte>(lobby + Offsets.GameLobby.State) == HeldState;
        long members = (GameMemory.Read<nint>(lobby + Offsets.GameLobby.Members + 8) - GameMemory.Read<nint>(lobby + Offsets.GameLobby.Members)) / Offsets.GameLobby.MemberSize;
        return (held, (int)Math.Max(0, members));
    }

    /// <summary>
    /// GAME THREAD. Makes the game's multiplayer lobby. False when the game is busy with its lobby (`state` says how).
    /// </summary>
    public static bool StartLobbyJob(nint exeBase, out byte state)
    {
        Check(exeBase, Offsets.GameFunctions.StartLobbyJob, StartLobbyJobBytes);
        nint lobby = GameMemory.Read<nint>(exeBase + Offsets.Executable.GameLobby);
        if (lobby == 0)
            throw new InvalidOperationException("no game lobby object");

        // The game's own check before a new job.
        state = GameMemory.Read<byte>(lobby + Offsets.GameLobby.State);
        if ((state & 0xF9) != 0 || state == 4)
            return false;

        ((delegate* unmanaged<nint, byte>)(exeBase + Offsets.GameFunctions.StartLobbyJob))(lobby);
        return true;
    }

    /// <summary>
    /// GAME THREAD. Leaves the game's lobby. False when none is held.
    /// </summary>
    public static bool Leave(nint exeBase)
    {
        Check(exeBase, Offsets.GameFunctions.LeaveLobby, LeaveLobbyBytes);
        if (!Read(exeBase).Held)
            return false;

        nint lobby = GameMemory.Read<nint>(exeBase + Offsets.Executable.GameLobby);
        ((delegate* unmanaged<nint, byte, ulong>)(exeBase + Offsets.GameFunctions.LeaveLobby))(lobby, 0);
        return true;
    }

    /// <summary>
    /// GAME THREAD. Marks this player ready; with `sendSettings` (the leader) it first sends the settings with `targetCard` as
    /// the expedition's only card. The start does not take that card yet (re/MEMORY_MAP §12): the mode comes from the queue.
    /// </summary>
    public static void MarkReady(nint exeBase, bool sendSettings, int targetCard)
    {
        Check(exeBase, Offsets.GameFunctions.SendSettings, SendSettingsBytes);
        Check(exeBase, Offsets.GameFunctions.SetReady, SetReadyBytes);
        Check(exeBase, Offsets.GameFunctions.SetTargets, SetTargetsBytes);
        nint party = GameMemory.Read<nint>(exeBase + Offsets.Executable.Party);
        if (party == 0)
            throw new InvalidOperationException("no party object");

        if (sendSettings)
        {
            // Only the fields SendSettings reads; the card list is a vector<int> over `target`. Both outlive the calls.
            int* target = stackalloc int[1];
            *target = targetCard;
            byte* settings = stackalloc byte[Offsets.ExpeditionSettings.Size];
            new Span<byte>(settings, Offsets.ExpeditionSettings.Size).Clear();
            settings[Offsets.ExpeditionSettings.NumberOfPlayers] = AnyNumberOfPlayers;
            *(nint*)(settings + Offsets.ExpeditionSettings.TargetsBegin) = (nint)target;
            *(nint*)(settings + Offsets.ExpeditionSettings.TargetsEnd) = (nint)(target + 1);

            ((delegate* unmanaged<nint, byte*, byte, void>)(exeBase + Offsets.GameFunctions.SetTargets))(0, settings + Offsets.ExpeditionSettings.TargetList, 0);
            ((delegate* unmanaged<nint, byte*, void>)(exeBase + Offsets.GameFunctions.SendSettings))(party, settings);
        }
        ((delegate* unmanaged<nint, byte, void>)(exeBase + Offsets.GameFunctions.SetReady))(party, 1);
    }

    static void Check(nint exeBase, int function, byte[] expected)
    {
        for (int index = 0; index < expected.Length; index++)
            if (GameMemory.Read<byte>(exeBase + function + index) != expected[index])
                throw new InvalidOperationException($"exe+0x{function:X} does not match game 1.03.3");
    }
}
