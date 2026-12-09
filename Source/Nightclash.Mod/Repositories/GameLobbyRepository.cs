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
    static readonly byte[] ApplySettingsBytes = [0x40, 0x53, 0x48, 0x83, 0xEC, 0x30, 0x4C, 0x8B];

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
    /// GAME THREAD, while the expedition menu is open (its settings are emptied when it closes). Like the game's own Commence,
    /// copies the menu's settings into the expedition object, only when they hold `targetCard` alone. Returns the expedition
    /// object's cards before and after, for the log.
    /// </summary>
    public static string ApplyMenuSettings(nint exeBase, int targetCard, nint expedition, nint menuSettings, nint snapshot)
    {
        if (expedition == 0 || menuSettings == 0)
            return "no menu objects: expedition not set";
        string menuCards = ReadCards(menuSettings + Offsets.ExpeditionSettings.TargetsBegin);
        if (menuCards != $"[{targetCard}]")
            return $"the menu's settings hold {menuCards}: expedition not set";

        // A copy for the start: the menu's own settings are emptied when it closes. Its card list is pointed elsewhere at use.
        Buffer.MemoryCopy((void*)menuSettings, (void*)snapshot, Offsets.ExpeditionSettings.Size, Offsets.ExpeditionSettings.Size);

        Check(exeBase, Offsets.GameFunctions.ApplySettings, ApplySettingsBytes);
        string before = ReadCards(expedition + Offsets.Expedition.TargetsBegin);
        ((delegate* unmanaged<nint, nint, byte, void>)(exeBase + Offsets.GameFunctions.ApplySettings))(expedition, menuSettings, 0);
        return $"expedition cards {before} -> {ReadCards(expedition + Offsets.Expedition.TargetsBegin)}";
    }

    /// <summary>
    /// The expedition object's cards now ("[]" when none), for the log. Any thread (reads only).
    /// </summary>
    public static string ReadExpeditionCards(nint expedition) =>
        expedition == 0 ? "unknown" : ReadCards(expedition + Offsets.Expedition.TargetsBegin);

    /// <summary>
    /// GAME THREAD. Marks this player ready; with `sendSettings` (the leader) it first sends the settings with `targetCard` as
    /// the expedition's only card and, like the game's own Commence, copies them into the expedition object (from `snapshot`,
    /// the menu's settings copied at the Commence press; skipped when 0 or when the object already holds the card). The host's
    /// expedition object is emptied when the game's lobby is made, and the start takes the host's card from it.
    /// Returns what was done to the expedition object, for the log.
    /// </summary>
    public static string MarkReady(nint exeBase, bool sendSettings, int targetCard, nint expedition, nint snapshot, nint menuSettings)
    {
        string done = "";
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

            string before = ReadExpeditionCards(expedition);
            if (expedition == 0 || snapshot == 0)
                done = "no Commence snapshot: expedition object left alone";
            else if (before == $"[{targetCard}]")
                done = $"expedition cards {before}";
            else
            {
                Check(exeBase, Offsets.GameFunctions.ApplySettings, ApplySettingsBytes);
                *(nint*)(snapshot + Offsets.ExpeditionSettings.TargetsBegin) = (nint)target;
                *(nint*)(snapshot + Offsets.ExpeditionSettings.TargetsEnd) = (nint)(target + 1);
                ((delegate* unmanaged<nint, nint, byte, void>)(exeBase + Offsets.GameFunctions.ApplySettings))(expedition, snapshot, 0);
                done = $"expedition cards {before} -> {ReadExpeditionCards(expedition)}";
            }
            done += "; " + RestoreMenuCards(menuSettings, targetCard);
        }
        ((delegate* unmanaged<nint, byte, void>)(exeBase + Offsets.GameFunctions.SetReady))(party, 1);
        return done;
    }

    /// <summary>
    /// HYPOTHESIS (2026-12-09): the start reads the expedition menu's settings. The Rust zero-click start, which kept the menu
    /// open to the end, started its card; ours, with the menu closed (its card list emptied), started none. Puts `targetCard`
    /// back as the list's only card, in the list's own storage (only when it has room for one).
    /// </summary>
    static string RestoreMenuCards(nint menuSettings, int targetCard)
    {
        if (menuSettings == 0)
            return "no menu settings";
        nint list = menuSettings + Offsets.ExpeditionSettings.TargetsBegin;
        string before = ReadCards(list);
        if (before == $"[{targetCard}]")
            return $"menu cards {before}";
        nint begin = GameMemory.Read<nint>(list);
        nint capacityEnd = GameMemory.Read<nint>(menuSettings + Offsets.ExpeditionSettings.TargetsCapacityEnd);
        if (begin == 0 || capacityEnd - begin < 4)
            return $"menu cards {before}: no room to put the card back";
        *(int*)begin = targetCard;
        *(nint*)(menuSettings + Offsets.ExpeditionSettings.TargetsEnd) = begin + 4;
        return $"menu cards {before} -> {ReadCards(list)}";
    }

    // An i32 vector's contents (begin pointer, end pointer after it) as "[a, b]".
    static string ReadCards(nint vector)
    {
        nint begin = GameMemory.Read<nint>(vector), end = GameMemory.Read<nint>(vector + 8);
        long count = (end - begin) / 4;
        if (begin == 0 || count is < 0 or > 20)
            return "[]";
        var cards = new List<int>();
        for (int index = 0; index < count; index++)
            cards.Add(GameMemory.Read<int>(begin + index * 4));
        return $"[{string.Join(", ", cards)}]";
    }

    static void Check(nint exeBase, int function, byte[] expected)
    {
        for (int index = 0; index < expected.Length; index++)
            if (GameMemory.Read<byte>(exeBase + function + index) != expected[index])
                throw new InvalidOperationException($"exe+0x{function:X} does not match game 1.03.3");
    }
}
