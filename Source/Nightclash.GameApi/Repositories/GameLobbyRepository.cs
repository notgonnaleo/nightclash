using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The game's multiplayer lobby (the one Invite Members opens), driven without opening that menu: make one, leave it, send
/// the expedition settings and mark this player ready. Every function marked GAME THREAD must run there (they allocate):
/// call it from GameThread.Enqueue. Each game function's first bytes are checked against game 1.03.3 before it is
/// called; on a mismatch nothing is called, the log says why and the function answers false or null.
/// </summary>
public static unsafe class GameLobbyRepository
{
    /// <summary>
    /// The lobby as it is now, or null when the game has no lobby object (title screen, loading). Any thread (reads only).
    /// </summary>
    public static GameLobby? GetGameLobby()
    {
        const byte HeldStep = 3;

        nint lobby = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.GameLobby);
        if (lobby == 0)
            return null;

        byte step = GameMemory.Read<byte>(lobby + Offsets.GameLobby.State);
        bool active = GameMemory.Read<uint>(lobby + Offsets.GameLobby.Active) != 0;
        long members = (GameMemory.Read<nint>(lobby + Offsets.GameLobby.Members + 8) - GameMemory.Read<nint>(lobby + Offsets.GameLobby.Members)) / Offsets.GameLobby.MemberSize;
        return new GameLobby
        {
            IsHeld = active && step == HeldStep,
            MemberCount = (int)Math.Max(0, members),
            Step = step,
        };
    }

    /// <summary>
    /// GAME THREAD. Makes the game's multiplayer lobby. True = started; false = the game is busy with its lobby (no second
    /// one); null = it cannot be made now (no lobby object, or another game build).
    /// </summary>
    public static bool? CreateLobby()
    {
        byte[] signature = [0x48, 0x89, 0x5C, 0x24, 0x10, 0x48, 0x89, 0x74];
        // The game runs this same test before it starts a lobby: a step with any of these bits set, or step 4, means busy.
        // What each bit means is UNKNOWN.
        const byte BusyBits = 0xF9;
        const byte BusyStep = 4;

        if (!HasExpectedBytes(Offsets.GameFunctions.StartLobbyJob, signature))
            return null;
        nint lobby = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.GameLobby);
        if (lobby == 0)
        {
            Log.Error("[LOBBY] the game has no lobby object: no lobby made");
            return null;
        }

        byte step = GameMemory.Read<byte>(lobby + Offsets.GameLobby.State);
        if ((step & BusyBits) != 0 || step == BusyStep)
            return false;

        ((delegate* unmanaged<nint, byte>)(GameMemory.ExeBase + Offsets.GameFunctions.StartLobbyJob))(lobby);
        return true;
    }

    /// <summary>
    /// GAME THREAD. Leaves the game's lobby. False when none is held or it cannot be left on this game build.
    /// </summary>
    public static bool LeaveLobby()
    {
        byte[] signature = [0x48, 0x89, 0x5C, 0x24, 0x08, 0x57, 0x48, 0x83];

        if (!HasExpectedBytes(Offsets.GameFunctions.LeaveLobby, signature))
            return false;
        if (GetGameLobby() is not { IsHeld: true })
            return false;

        nint lobby = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.GameLobby);
        ((delegate* unmanaged<nint, byte, ulong>)(GameMemory.ExeBase + Offsets.GameFunctions.LeaveLobby))(lobby, 0);
        return true;
    }

    /// <summary>
    /// GAME THREAD. The leader's step before MarkReady: sends the expedition settings with this card as the expedition's
    /// only card. The start does not take that card yet (re/MEMORY_MAP §12): the mode comes from the queue. False when there
    /// is no party or the functions are not the ones we know.
    /// </summary>
    public static bool SendExpeditionSettings(int targetCard)
    {
        byte[] setTargetsSignature = [0x48, 0x89, 0x5C, 0x24, 0x08, 0x57, 0x48, 0x83];
        byte[] sendSettingsSignature = [0x40, 0x53, 0x48, 0x83, 0xEC, 0x50, 0x48, 0x8B];
        const byte AnyNumberOfPlayers = 0; // what the game's own Commence sends

        if (!HasExpectedBytes(Offsets.GameFunctions.SetTargets, setTargetsSignature) ||
            !HasExpectedBytes(Offsets.GameFunctions.SendSettings, sendSettingsSignature))
            return false;
        if (GetParty() is not { } party)
            return false;

        // Only the fields SendSettings reads; the card list is a vector<int> over `target`. Both outlive the calls.
        int* target = stackalloc int[1];
        *target = targetCard;
        byte* settings = stackalloc byte[Offsets.ExpeditionSettings.Size];
        new Span<byte>(settings, Offsets.ExpeditionSettings.Size).Clear();
        settings[Offsets.ExpeditionSettings.NumberOfPlayers] = AnyNumberOfPlayers;
        *(nint*)(settings + Offsets.ExpeditionSettings.TargetsBegin) = (nint)target;
        *(nint*)(settings + Offsets.ExpeditionSettings.TargetsEnd) = (nint)(target + 1);

        ((delegate* unmanaged<nint, byte*, byte, void>)(GameMemory.ExeBase + Offsets.GameFunctions.SetTargets))(0, settings + Offsets.ExpeditionSettings.TargetList, 0);
        ((delegate* unmanaged<nint, byte*, void>)(GameMemory.ExeBase + Offsets.GameFunctions.SendSettings))(party, settings);
        return true;
    }

    /// <summary>
    /// GAME THREAD. Marks this player ready in the party. False when there is no party or the function is not the one we know.
    /// </summary>
    public static bool MarkReady()
    {
        byte[] signature = [0x48, 0x89, 0x74, 0x24, 0x20, 0x57, 0x48, 0x83];

        if (!HasExpectedBytes(Offsets.GameFunctions.SetReady, signature))
            return false;
        if (GetParty() is not { } party)
            return false;

        ((delegate* unmanaged<nint, byte, void>)(GameMemory.ExeBase + Offsets.GameFunctions.SetReady))(party, 1);
        return true;
    }

    /// <summary>
    /// The game's party object, or null (with a log line) when there is none.
    /// </summary>
    private static nint? GetParty()
    {
        nint party = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.Party);
        if (party != 0)
            return party;
        Log.Error("[LOBBY] the game has no party object");
        return null;
    }

    /// <summary>
    /// True when the game function starts with these bytes (the code we know, not another build); otherwise one log line.
    /// </summary>
    private static bool HasExpectedBytes(int function, byte[] bytes)
    {
        for (int index = 0; index < bytes.Length; index++)
        {
            if (GameMemory.Read<byte>(GameMemory.ExeBase + function + index) != bytes[index])
            {
                Log.Error($"[LOBBY] exe+0x{function:X} does not match game 1.03.3: not called");
                return false;
            }
        }
        return true;
    }
}
