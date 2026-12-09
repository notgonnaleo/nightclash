using System.Runtime.InteropServices;
using Nightclash.Mod.Game;
using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Steam matchmaking for a 1v1 Arena: Commence on the Arena card finds an opponent and starts the match with no other click.
/// There is no server of ours. The players who search meet in a hidden Steam lobby (the queue lobby) that the mod creates and
/// tags, so other copies of the mod find it through Steam's lobby search:
/// 1. Searching: every SearchEveryMs a search for our lobbies; join the lowest id found, else create one. A player alone in its
///    lobby who finds a lower one moves there, so two lobbies made at the same time end up as one.
/// 2. The lobby is full: its owner closes it and writes itself as the host (host, roster, state=go).
/// 3. Matched: the host's game makes its own multiplayer lobby (the one Invite Members makes, taken over by Seamless Co-op) and
///    publishes its id on the queue lobby (sc_lobby); the opponent's game joins it through a steam://joinlobby link (and, if that
///    did not bring it in after InviteAfterMs, a Steam invite from the host).
/// 4. Both in that lobby and in the world: the queue lobby is left, each game marks itself ready (the host sends the settings with
///    the Arena card first) and the game departs by itself.
/// 5. Back at the Roundtable after the match: each game leaves that match's lobby (the opponent was a stranger), the queue is idle.
/// The status is shown in toasts; the Commence dialog says what a press did (CommenceService).
/// </summary>
public static partial class MatchmakingModule
{
    const int Need = 2;

    // Queue lobby data. `proto` changes whenever this format changes, so different builds never meet.
    const string KeyTag = "nrpvp", KeyProto = "proto", KeyMode = "mode", KeyNeed = "need";
    const string KeyHost = "host", KeyRoster = "roster", KeyState = "state", KeyGameLobby = "sc_lobby";
    const string Proto = "cs1", Mode = "arena1v1", Go = "go";
    const string SeamlessLobbyKey = "nrsc_lobby_type"; // Seamless Co-op's mark on the game's lobby

    const long SearchEveryMs = 5000;
    const long LobbyJobEveryMs = 5000;
    const int LobbyJobTries = 3;
    const long InviteAfterMs = 25000;

    // An emulated Steam (gbe_fork, the steam_settings folder next to the game: two instances on one PC) reports the overlay on, but
    // a steam:// link goes to the real Steam, which starts the game a second time (seen 2026-12-09). There the host invites at once.
    static readonly bool EmulatedSteam = Directory.Exists(Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? "", "steam_settings"));
    const long GiveUpAfterMs = 120000;
    const long ReadyAfterMs = 2000, ReadyAgainMs = 10000;
    const int ReadyTries = 3;

    enum Step { Off, Idle, Searching, Matched, InMatch }
    enum Call { None, Search, Create, Join }

    static Step step = Step.Off;

    /// <summary>
    /// The mode of the match this game was matched into (the queue's mode, the same for both players), from MATCH READY until
    /// back at the Roundtable; None otherwise. The match starts the game's expedition without our card (the game's own card
    /// value is not set by our start yet), so this is how both games know the mode.
    /// </summary>
    public static MatchMode MatchedMode => step is Step.Matched or Step.InMatch ? MatchMode.Arena : MatchMode.None;
    static bool unavailable; // Steam's matchmaking is not there: Commence stays vanilla for this run
    static ulong ownId;

    // Searching
    static ulong queueLobby;
    static ulong pendingCall;
    static Call pendingKind;
    static ulong joinTarget;
    static long lastSearchMs;
    static int lastMemberCount;

    // Matched
    static ulong host, opponent;
    static long matchedAtMs;
    static ulong gameLobby; // the host's game lobby (Seamless Co-op's)
    static long gameLobbyKnownAtMs;
    static int lobbyJobTries;
    static long lastLobbyJobMs;
    static bool linkOpened, invited;
    static long presentAtMs;
    static int readyTries;

    // What the game's lobby and session looked like last tick (logged on a change: a held lobby sends Commence down the party path).
    static string lastLobbyState = "";

    // The lobbies this game entered (newest last), from Steam's LobbyEnter_t.
    static readonly List<ulong> enteredLobbies = [];

    public static void Update(nint exeBase, List<Player> players)
    {
        Player? local = players.FirstOrDefault(p => p.IsLocalPlayer);
        
        if (unavailable)
            return;

        if (step == Step.Off)
        {
            if (local is null || !Start())
                return;
        }

        while (SteamService.EnteredLobbies.TryDequeue(out ulong entered))
        {
            enteredLobbies.Remove(entered);
            enteredLobbies.Add(entered);
            if (enteredLobbies.Count > 16)
                enteredLobbies.RemoveAt(0);
            Log.Info($"[MATCHMAKING] Steam: this game entered lobby {entered}");
        }

        if (local is not null)
        {
            CommenceService.Update(exeBase);
            LogLobbyState(exeBase);
        }

        switch (CommenceService.TakeRequest())
        {
            case CommenceService.Request.StartSearch:
                StartSearch(exeBase, local);
                break;
            case CommenceService.Request.StopSearch:
                StopSearch("Commence pressed again");
                ToastService.Show("Stopped searching");
                break;
        }

        long now = Environment.TickCount64;
        switch (step)
        {
            case Step.Searching:
                if (local is not null && !local.IsPlayerAtRoundtable)
                {
                    StopSearch("left the Roundtable");
                    break;
                }
                Search(now);
                break;
            case Step.Matched:
                Match(exeBase, local, players.Count, now);
                break;
            case Step.InMatch:
                if (local is { IsPlayerAtRoundtable: true })
                {
                    step = Step.Idle;
                    Log.Info("[MATCHMAKING] back at the Roundtable: the match is over, the queue is idle");
                    LeaveGameLobby(exeBase, "back from a matchmade match (the opponent is not a party member)");
                }
                break;
        }

        CommenceService.CurrentPhase = step switch
        {
            Step.Searching => CommenceService.Phase.Searching,
            Step.Matched or Step.InMatch => CommenceService.Phase.Matched,
            _ => CommenceService.Phase.Idle,
        };
    }

    static bool Start()
    {
        if (!SteamService.Init())
        {
            Log.Error("[MATCHMAKING] Steam's matchmaking interface is not there: no matchmaking, Commence stays vanilla");
            unavailable = true;
            return false;
        }
        ownId = SteamService.GetLocalInstanceSteamId();
        step = Step.Idle;
        Log.Info($"[MATCHMAKING] ready (Steam id {ownId}, app {SteamService.AppId}, {Need} players per match)");
        return true;
    }

    static void StartSearch(nint exeBase, Player? local)
    {
        if (step != Step.Idle)
            return;
        if (local is null || !local.IsPlayerAtRoundtable)
        {
            ToastService.Show("Search only from the Roundtable");
            return;
        }
        // Never online without Seamless Co-op: the game's own servers (and their anti-cheat) are never used with mods.
        if (GetModuleHandleW("nrsc.dll") == 0)
        {
            Log.Error("[MATCHMAKING] Seamless Co-op (nrsc.dll) is not loaded: no search");
            ToastService.Show("Matchmaking needs Seamless Co-op");
            return;
        }
        (bool held, int members) = GameLobbyRepository.Read(exeBase);
        if (held && members > 1)
        {
            ToastService.Show("Leave your Seamless Co-op party to search");
            Log.Info($"[MATCHMAKING] not searching: the game's lobby holds {members} members (a party)");
            return;
        }
        if (held)
            LeaveGameLobby(exeBase, "a lobby left over from an earlier match, alone in it");

        // The game's own Commence copies the menu's settings into the expedition object; ours is taken over, so do it here,
        // on the next frame, while the menu (and the dialog our Commence opened) is still up.
        GameThreadService.Enqueue(() =>
        {
            try
            {
                string cards = GameLobbyRepository.ApplyMenuSettings(exeBase, CommenceService.ArenaCardRow, CommenceService.MenuExpedition, CommenceService.MenuSettings, SettingsSnapshot);
                snapshotTaken = cards.Contains("->");
                Log.Info($"[MATCHMAKING] menu settings: {cards}");
            }
            catch (Exception error)
            {
                Log.Error($"[MATCHMAKING] menu settings not copied: {error.Message}");
            }
        });

        step = Step.Searching;
        lastSearchMs = 0;
        lastMemberCount = 0;
        Log.Info("[MATCHMAKING] searching (Arena 1v1)");
        ToastService.Show("Searching for an opponent...");
    }

    static void StopSearch(string why)
    {
        LeaveQueueLobby();
        pendingCall = 0;
        pendingKind = Call.None;
        step = Step.Idle;
        Log.Info($"[MATCHMAKING] search stopped: {why}");
    }

    static void LeaveQueueLobby()
    {
        if (queueLobby == 0)
            return;
        SteamService.LeaveLobby(queueLobby);
        Log.Info($"[MATCHMAKING] left the queue lobby {queueLobby}");
        queueLobby = 0;
    }

    static void Search(long now)
    {
        if (pendingCall != 0)
        {
            PollCall(now);
            return;
        }

        if (queueLobby == 0)
        {
            if (now - lastSearchMs >= SearchEveryMs)
                RequestSearch(now);
            return;
        }

        List<ulong> members = SteamService.GetMembers(queueLobby);
        if (!members.Contains(ownId))
        {
            Log.Info($"[MATCHMAKING] no longer in the queue lobby {queueLobby}: searching again");
            queueLobby = 0;
            return;
        }
        if (members.Count != lastMemberCount)
        {
            lastMemberCount = members.Count;
            Log.Info($"[MATCHMAKING] queue lobby {queueLobby}: {members.Count}/{Need} ({string.Join(", ", members)})");
        }

        if (SteamService.GetData(queueLobby, KeyState) == Go)
        {
            ulong.TryParse(SteamService.GetData(queueLobby, KeyHost), out ulong hostId);
            EnterMatched(hostId, members, now);
        }
        else if (SteamService.GetOwner(queueLobby) == ownId && members.Count >= Need)
        {
            SteamService.SetJoinable(queueLobby, false);
            SteamService.SetData(queueLobby, KeyHost, ownId.ToString());
            SteamService.SetData(queueLobby, KeyRoster, string.Join(",", members));
            SteamService.SetData(queueLobby, KeyState, Go);
            EnterMatched(ownId, members, now);
        }
        else if (members.Count == 1 && now - lastSearchMs >= SearchEveryMs)
        {
            RequestSearch(now); // alone: a lower lobby means two were made at once, and this one moves there
        }
    }

    static void RequestSearch(long now)
    {
        lastSearchMs = now;
        pendingKind = Call.Search;
        pendingCall = SteamService.RequestLobbyList([(KeyTag, "1"), (KeyProto, Proto), (KeyMode, Mode), (KeyNeed, Need.ToString())], freeSlots: 1);
    }

    static void PollCall(long now)
    {
        switch (pendingKind)
        {
            case Call.Search:
            {
                int? count = SteamService.TryGetLobbyListResult(pendingCall);
                if (count is null)
                    return;
                pendingCall = 0;
                ulong lowest = 0;
                for (int index = 0; index < count; index++)
                {
                    ulong lobby = SteamService.GetLobbyByIndex(index);
                    if (lobby != 0 && lobby != queueLobby && (lowest == 0 || lobby < lowest))
                        lowest = lobby;
                }

                if (queueLobby == 0)
                {
                    if (lowest != 0)
                        Join(lowest, $"found {count} lobby(ies)");
                    else
                    {
                        pendingKind = Call.Create;
                        pendingCall = SteamService.CreateLobby(SteamService.LobbyTypeInvisible, Need);
                        Log.Info("[MATCHMAKING] no queue lobby found: creating one");
                    }
                }
                else if (lowest != 0 && lowest < queueLobby)
                {
                    Log.Info($"[MATCHMAKING] a lower queue lobby {lowest} exists: moving there from {queueLobby}");
                    LeaveQueueLobby();
                    Join(lowest, "merge");
                }
                break;
            }
            case Call.Create:
            {
                ulong? lobby = SteamService.TryGetCreateResult(pendingCall);
                if (lobby is null)
                    return;
                pendingCall = 0;
                if (lobby == 0)
                {
                    Log.Error("[MATCHMAKING] Steam did not create the queue lobby: trying again");
                    lastSearchMs = now;
                    break;
                }
                queueLobby = lobby.Value;
                SteamService.SetData(queueLobby, KeyTag, "1");
                SteamService.SetData(queueLobby, KeyProto, Proto);
                SteamService.SetData(queueLobby, KeyMode, Mode);
                SteamService.SetData(queueLobby, KeyNeed, Need.ToString());
                Log.Info($"[MATCHMAKING] created the queue lobby {queueLobby}");
                break;
            }
            case Call.Join:
            {
                bool? joined = SteamService.TryGetJoinResult(pendingCall);
                if (joined is null)
                    return;
                pendingCall = 0;
                if (joined.Value)
                {
                    queueLobby = joinTarget;
                    Log.Info($"[MATCHMAKING] joined the queue lobby {queueLobby}");
                }
                else
                {
                    Log.Info($"[MATCHMAKING] could not join the queue lobby {joinTarget} (full or gone): searching again");
                    lastSearchMs = now;
                }
                break;
            }
        }
    }

    static void Join(ulong lobby, string why)
    {
        joinTarget = lobby;
        pendingKind = Call.Join;
        pendingCall = SteamService.JoinLobby(lobby);
        Log.Info($"[MATCHMAKING] joining the queue lobby {lobby} ({why})");
    }

    static void EnterMatched(ulong hostId, List<ulong> members, long now)
    {
        step = Step.Matched;
        host = hostId;
        opponent = members.FirstOrDefault(id => id != ownId);
        matchedAtMs = now;
        gameLobby = 0;
        gameLobbyKnownAtMs = 0;
        lobbyJobTries = 0;
        lastLobbyJobMs = 0;
        linkOpened = invited = false;
        presentAtMs = 0;
        readyTries = 0;
        Log.Info($"[MATCHMAKING] MATCH READY: host {host} ({(host == ownId ? "this game" : "the opponent")}), opponent {opponent}");
        ToastService.Show("Opponent found! Starting the match...");
    }

    static void Match(nint exeBase, Player? local, int playerCount, long now)
    {
        bool isHost = host == ownId;
        if (isHost)
        {
            if (gameLobby == 0)
            {
                gameLobby = FindOwnGameLobby();
                if (gameLobby != 0)
                {
                    gameLobbyKnownAtMs = now;
                    if (queueLobby != 0)
                        SteamService.SetData(queueLobby, KeyGameLobby, gameLobby.ToString());
                    Log.Info($"[MATCHMAKING] host: the game's lobby is {gameLobby}, published for the opponent");
                }
                else if (lobbyJobTries < LobbyJobTries && now - lastLobbyJobMs >= LobbyJobEveryMs && !GameLobbyRepository.Read(exeBase).Held)
                {
                    lobbyJobTries++;
                    lastLobbyJobMs = now;
                    Log.Info($"[MATCHMAKING] host: asking the game for its lobby (try {lobbyJobTries})");
                    StartGameLobby(exeBase);
                }
            }
            else if (!invited && presentAtMs == 0 && (EmulatedSteam || now - gameLobbyKnownAtMs >= InviteAfterMs) && !SteamService.GetMembers(gameLobby).Contains(opponent))
            {
                invited = true;
                bool sent = SteamService.Invite(gameLobby, opponent);
                Log.Info($"[MATCHMAKING] host: {(EmulatedSteam ? "emulated Steam, no join link" : $"the opponent is not in after {InviteAfterMs / 1000} s")}: Steam invite {(sent ? "sent" : "NOT sent")}");
            }
        }
        else
        {
            if (gameLobby == 0 && queueLobby != 0 && ulong.TryParse(SteamService.GetData(queueLobby, KeyGameLobby), out ulong published) && published != 0)
            {
                gameLobby = published;
                Log.Info($"[MATCHMAKING] the host published its game's lobby {gameLobby}");
            }
            if (gameLobby != 0 && !linkOpened)
            {
                linkOpened = true;
                OpenJoinLink(gameLobby, host);
            }
        }

        // Everyone in the game's lobby is enough: the opponent loads into the host's world only when the expedition starts.
        bool present = gameLobby != 0 && local is { IsPlayerAtRoundtable: true } && SteamService.GetMembers(gameLobby) is { } members && members.Contains(ownId) && members.Count >= Need;
        if (present && presentAtMs == 0)
        {
            presentAtMs = now;
            LeaveQueueLobby();
            Log.Info($"[MATCHMAKING] ALL PRESENT in the game's lobby {gameLobby} ({playerCount} players in the world)");
            ToastService.Show("The match is starting");
        }

        if (presentAtMs != 0 && readyTries < ReadyTries && now - presentAtMs >= ReadyAfterMs + readyTries * ReadyAgainMs)
        {
            // The host sends the settings on every try: the first one goes out before the game's session has formed (2026-12-09 logs).
            MarkReady(exeBase, sendSettings: isHost, CommenceService.ArenaCardRow);
            readyTries++;
        }

        if (local is { IsPlayerAtRoundtable: false })
        {
            step = Step.InMatch;
            Log.Info("[MATCHMAKING] in the match");
            return;
        }

        if (presentAtMs == 0 && now - matchedAtMs >= GiveUpAfterMs)
        {
            Log.Info($"[MATCHMAKING] nobody came in {GiveUpAfterMs / 1000} s: match missed");
            LeaveQueueLobby();
            step = Step.Idle;
            ToastService.Show("Match missed: press Commence to search again");
        }
    }

    /// <summary>
    /// Logs the game's lobby and session when they change. With a lobby held the Commence button takes the party path,
    /// which our Commence breakpoint never sees.
    /// </summary>
    static void LogLobbyState(nint exeBase)
    {
        (bool held, int members) = GameLobbyRepository.Read(exeBase);
        string state = $"game lobby {(held ? $"held, {members} member(s)" : "not held")}, session role {SessionRepository.GetRole(exeBase)}, " +
                       $"game's card {GameCard(exeBase)}";
        if (state == lastLobbyState)
            return;
        lastLobbyState = state;
        Log.Info($"[MATCHMAKING] {state}");
    }

    // The menu's settings copied at the Commence press (GameLobbyRepository.ApplyMenuSettings), used by the host at the start.
    static readonly nint SettingsSnapshot = Marshal.AllocHGlobal(Offsets.ExpeditionSettings.Size);
    static bool snapshotTaken;

    // The vanilla event 1312 (common) turns ON flag 9089 + the expedition's card row (0..9) in an expedition: the card the game
    // really started, whatever our own event says.
    const uint FirstGameCardFlag = 9089;

    static string GameCard(nint exeBase)
    {
        for (uint row = 0; row < 10; row++)
            if (EventFlagRepository.IsOn(exeBase, FirstGameCardFlag + row))
                return $"row {row}";
        return "none";
    }

    // The game's lobby and start functions run on the game thread (they allocate): each one is queued for the next frame.

    static void StartGameLobby(nint exeBase) => GameThreadService.Enqueue(() =>
    {
        try
        {
            if (GameLobbyRepository.StartLobbyJob(exeBase, out byte state))
                Log.Info($"[MATCHMAKING] the game's lobby job started from state {state}");
            else
                Log.Info($"[MATCHMAKING] the game is busy with its lobby (state {state}): no second lobby");
        }
        catch (Exception error)
        {
            Log.Error($"[MATCHMAKING] lobby job not started: {error.Message}");
        }
    });

    static void LeaveGameLobby(nint exeBase, string why) => GameThreadService.Enqueue(() =>
    {
        try
        {
            if (GameLobbyRepository.Leave(exeBase))
                Log.Info($"[MATCHMAKING] left the game's lobby: {why}");
        }
        catch (Exception error)
        {
            Log.Error($"[MATCHMAKING] game lobby not left: {error.Message}");
        }
    });

    static void MarkReady(nint exeBase, bool sendSettings, int targetCard) => GameThreadService.Enqueue(() =>
    {
        try
        {
            string done = GameLobbyRepository.MarkReady(exeBase, sendSettings, targetCard, CommenceService.MenuExpedition, snapshotTaken ? SettingsSnapshot : 0, CommenceService.MenuSettings);
            Log.Info($"[MATCHMAKING] ready sent (settings sent: {sendSettings}, card {targetCard}); " +
                     (done != "" ? done : $"expedition cards now {GameLobbyRepository.ReadExpeditionCards(CommenceService.MenuExpedition)}"));
        }
        catch (Exception error)
        {
            Log.Error($"[MATCHMAKING] ready not sent: {error.Message}");
        }
    });

    /// <summary>
    /// The newest lobby this game entered that is Seamless Co-op's, owned by this player and with this player in it.
    /// </summary>
    static ulong FindOwnGameLobby()
    {
        for (int index = enteredLobbies.Count - 1; index >= 0; index--)
        {
            ulong lobby = enteredLobbies[index];
            if (lobby != queueLobby && SteamService.GetData(lobby, SeamlessLobbyKey) != "" &&
                SteamService.GetOwner(lobby) == ownId && SteamService.GetMembers(lobby).Contains(ownId))
                return lobby;
        }
        return 0;
    }

    /// <summary>
    /// Asks Steam to bring this game into `lobby` (Steam hands the link to the running game, which joins).
    /// </summary>
    static void OpenJoinLink(ulong lobby, ulong lobbyHost)
    {
        // Guards: a link with another app id, or with the overlay off, could make Steam start a second copy of a game.
        uint appId = SteamService.AppId;
        if (appId != SteamService.NightreignAppId || !SteamService.OverlayEnabled || EmulatedSteam)
        {
            Log.Error($"[MATCHMAKING] no join link (app {appId}, overlay {SteamService.OverlayEnabled}, emulated Steam {EmulatedSteam}): waiting for the host's invite");
            return;
        }
        string url = $"steam://joinlobby/{SteamService.NightreignAppId}/{lobby}/{lobbyHost}";
        nint result = ShellExecuteW(0, "open", url, null, null, 1);
        Log.Info($"[MATCHMAKING] join link opened: {url} (ShellExecute {result})");
        ToastService.Show("Joining the host...");
    }

    [LibraryImport("kernel32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetModuleHandleW(string moduleName);

    [LibraryImport("shell32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint ShellExecuteW(nint window, string operation, string file, string? parameters, string? directory, int show);
}
