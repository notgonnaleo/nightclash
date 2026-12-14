using System.Runtime.InteropServices;
using Nightclash.Mod.Models;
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
/// 4. Both games confirm the expected opponent is connected at the Roundtable. The host commits the start through the
///    queue lobby, then each game readies its player through the game's own expedition departure (character select included).
///    After the expedition loads, ArenaModule warps the party to the arena. This is the start of commit e19afb3, which worked
///    on two instances and on real Steam; the game keeps the multiplayer session through it.
///    Faster starts that were tried and dropped (the session was lost on two instances, 2026-12-09) are in MEMORY_MAP §12 and §25.
/// 5. Back at the Roundtable after the match: each game leaves that match's lobby (the opponent was a stranger), the queue is idle.
/// The Battle Royale card has its own queue (Leonardo 2026-12-10): the same steps, the departure on the Battle Royale card's row and
/// no warp (the card's events and the BR modules run the match). A Battle Royale queue match is Need players for now.
/// The Arena warp and its recovery belong only to Arena.
/// A custom match room (CustomRoomModule) starts its Arena match here too, from step 3 on: its lobby takes the queue lobby's place
/// and stays open after the match.
/// The status is shown in toasts; the Commence dialog says what a press did (CommenceService).
/// </summary>
public static partial class MatchmakingModule
{
    const int Need = 2;

    // Queue lobby data. `proto` changes whenever this format changes, so different builds never meet.
    const string KeyTag = "nrpvp", KeyProto = "proto", KeyMode = "mode", KeyNeed = "need";
    const string KeyHost = "host", KeyRoster = "roster", KeyState = "state", KeyGameLobby = "sc_lobby";
    const string KeyArenaReady = "arena_ready", KeyArenaStart = "arena_start";
    const string Proto = "cs6", Go = "go";
    static string QueueMode => queue switch
    {
        Queue.BattleRoyale => "battleroyale",
        _ => "arena1v1",
    };
    static string QueueName => queue switch
    {
        Queue.BattleRoyale => "Battle Royale",
        _ => "Arena",
    };
    static int QueueCardRow => queue == Queue.BattleRoyale ? CommenceService.BattleRoyaleCardRow : CommenceService.ArenaCardRow;
    const string SeamlessLobbyKey = "nrsc_lobby_type"; // Seamless Co-op's mark on the game's lobby

    const long SearchEveryMs = 5000;
    const long LobbyJobEveryMs = 5000;
    const int LobbyJobTries = 3;
    const long InviteAfterMs = 25000;
    const long InviteRetryMs = 10000;
    const int MaxInviteAttempts = 3;

    // An emulated Steam (gbe_fork, the steam_settings folder next to the game: two instances on one PC) reports the overlay on, but
    // a steam:// link goes to the real Steam, which starts the game a second time (seen 2026-12-09). There the host invites at once.
    static readonly bool EmulatedSteam = Directory.Exists(Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? "", "steam_settings"));
    const long GiveUpAfterMs = 120000;
    const long PartyGoneMs = 3000; // a player out of the game's lobby this long after both were in it = the match fell apart

    const long DepartureTimeoutMs = 120000;
    const long ReadyRetryMs = 5000;
    const int ReadyAttempts = 3;

    enum Step { Off, Idle, Searching, Matched, Departing, InMatch }
    enum Queue { Arena, BattleRoyale }
    enum Call { None, Search, Create, Join }

    static Step step = Step.Off;

    internal static string DebugStatus => unavailable ? "Unavailable" : $"{step} (queue {lastMemberCount}/{Need})";
    internal static (ulong Queue, ulong Game) DebugLobbies => (queueLobby, gameLobby);

    /// <summary>
    /// The queue supplies the mode for the arena match.
    /// </summary>
    public static MatchMode MatchedMode => (step is Step.Departing or Step.InMatch) && queue != Queue.BattleRoyale ? MatchMode.Arena : MatchMode.None;

    /// <summary>
    /// Neither searching nor in a match: a custom match room can open.
    /// </summary>
    internal static bool IsIdle => step is Step.Off or Step.Idle;

    /// <summary>
    /// From the match found until the players are back at the Roundtable.
    /// </summary>
    internal static bool InMatch => step is Step.Matched or Step.Departing or Step.InMatch;

    static bool unavailable; // Steam's matchmaking is not there: Commence stays vanilla for this run
    static ulong ownId;
    static Queue queue; // the card this search came from
    static long nextReadyAt;
    static int readyAttempts;

    // The match comes from a custom match room: queueLobby is the room's lobby, which this module never leaves. A room starts many
    // matches in the same lobby, so every value of a start begins with startTag: one left from an earlier match does not count.
    static bool fromRoom;
    static string startTag = "";

    // Searching
    static ulong queueLobby;
    static ulong pendingCall;
    static Call pendingKind;
    static ulong joinTarget;
    static long lastSearchMs;
    static long searchStartedAtMs;
    static int lastMemberCount;

    // Matched
    static ulong host, opponent;
    static long matchedAtMs;
    static ulong gameLobby; // the host's game lobby (Seamless Co-op's)
    static long gameLobbyKnownAtMs;
    static int lobbyJobTries;
    static long lastLobbyJobMs;
    static bool linkOpened, guestReady;
    static bool gameLobbyPublished, inviteSent;
    static int inviteAttempts;
    static long lastInviteAtMs;
    static string? lastJoinSnapshot;
    static bool bothInGameLobby; // both players were seen in the game's lobby during this match
    static long partyGoneSinceMs; // since when one of them is no longer in it (0 = both there)
    static long warpRequestedAtMs; // when the departure started

    // What the game's lobby and session looked like last tick (logged on a change: a held lobby sends Commence down the party path).
    static string lastLobbyState = "";

    // The lobbies this game entered (newest last), from Steam's LobbyEnter_t.
    static readonly List<ulong> enteredLobbies = [];

    public static void Update(Session session)
    {
        LocalPlayer? local = session.Local;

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
            CommenceService.Update();
            LogLobbyState(session);
        }

        switch (CommenceService.TakeRequest())
        {
            case CommenceService.Request.StartSearch:
                StartSearch(local, Queue.Arena);
                break;
            case CommenceService.Request.StartBattleRoyaleSearch:
                StartSearch(local, Queue.BattleRoyale);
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
                Match(session, now);
                break;
            case Step.Departing:
                UpdateDeparture(session, now);
                break;
            case Step.InMatch:
                // The character type reads 0 during a map load too (map id FFFFFFFF), so wait for the m10 map id.
                if (local is { IsPlayerAtRoundtable: true })
                {
                    LeaveQueueLobby();
                    step = Step.Idle;
                    Log.Info("[MATCHMAKING] back at the Roundtable: the match is over, the queue is idle");
                    LeaveGameLobby("back from a matchmade match (the opponent is not a party member)");
                }
                break;
        }

        CommenceService.CurrentPhase = step switch
        {
            Step.Searching => CommenceService.Phase.Searching,
            Step.Matched or Step.Departing or Step.InMatch => CommenceService.Phase.Matched,
            _ => CustomRoomModule.IsBusy ? CommenceService.Phase.InRoom : CommenceService.Phase.Idle,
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

    static void StartSearch(LocalPlayer? local, Queue from)
    {
        if (step != Step.Idle || CustomRoomModule.IsBusy)
            return;
        if (local is null || !local.IsPlayerAtRoundtable)
        {
            ToastService.Show("Search only from the Roundtable");
            return;
        }
        if (!SeamlessIsLoaded)
        {
            Log.Error("[MATCHMAKING] Seamless Co-op (nrsc.dll) is not loaded: no search");
            ToastService.Show("Matchmaking needs Seamless Co-op");
            return;
        }
        (bool held, int members) = GameLobbyRepository.Read();
        if (held && members > 1)
        {
            ToastService.Show("Leave your Seamless Co-op party to search");
            Log.Info($"[MATCHMAKING] not searching: the game's lobby holds {members} members (a party)");
            return;
        }
        if (held)
            LeaveGameLobby("a lobby left over from an earlier match, alone in it");

        queue = from;
        fromRoom = false;
        startTag = "";
        searchStartedAtMs = Environment.TickCount64;
        step = Step.Searching;
        lastSearchMs = 0;
        lastMemberCount = 0;
        Log.Info($"[MATCHMAKING] searching ({QueueMode})");
        ToastService.Show(queue == Queue.BattleRoyale ? "Battle Royale: searching for players..." : "Searching for an opponent...");
    }

    /// <summary>
    /// Never online without Seamless Co-op: the game's own servers (and their anti-cheat) are never used with mods.
    /// </summary>
    internal static bool SeamlessIsLoaded => GetModuleHandleW("nrsc.dll") != 0;

    /// <summary>
    /// The custom match room `room` starts an Arena 1v1. Every game of the room calls it with the same `tag`, new for each start.
    /// </summary>
    internal static void StartFromRoom(ulong room, ulong hostId, ulong rival, string tag)
    {
        if (!IsIdle)
        {
            Log.Error($"[MATCHMAKING] the room cannot start a match now (step {step})");
            return;
        }
        queue = Queue.Arena;
        fromRoom = true;
        startTag = tag;
        queueLobby = room;
        // A lobby of the game left from before would be taken for this match's.
        enteredLobbies.Clear();
        if (GameLobbyRepository.Read().Held)
            LeaveGameLobby("left over from before this room's match");
        EnterMatched(hostId, [ownId, rival], Environment.TickCount64);
    }

    static void StopSearch(string why)
    {
        LeaveQueueLobby();
        pendingCall = 0;
        pendingKind = Call.None;
        step = Step.Idle;
        Log.Info($"[MATCHMAKING] search stopped: {why}");
    }

    /// <summary>
    /// The player accepted an invite to a custom match room: the room comes before the search.
    /// </summary>
    internal static void StopForRoom()
    {
        if (step == Step.Searching)
            StopSearch("invited to a custom match room");
    }

    static void LeaveQueueLobby()
    {
        if (queueLobby == 0)
            return;
        if (fromRoom)
        {
            queueLobby = 0; // the room stays open
            return;
        }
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
        pendingCall = SteamService.RequestLobbyList([(KeyTag, "1"), (KeyProto, Proto), (KeyMode, QueueMode), (KeyNeed, Need.ToString())], freeSlots: 1);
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
                SteamService.SetData(queueLobby, KeyMode, QueueMode);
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
        linkOpened = guestReady = gameLobbyPublished = inviteSent = false;
        inviteAttempts = 0;
        lastInviteAtMs = 0;
        lastJoinSnapshot = null;
        bothInGameLobby = false;
        partyGoneSinceMs = 0;
        Log.Info($"[MATCHMAKING] MATCH READY: host {host} ({(host == ownId ? "this game" : "the opponent")}), opponent {opponent}");
        ToastService.Show(fromRoom ? "Starting the match..."
            : queue == Queue.BattleRoyale ? "Players found! Starting the match..." : "Opponent found! Starting the match...");
    }

    static void Match(Session session, long now)
    {
        List<Player> players = session.Players;
        LocalPlayer? local = session.Local;
        bool isHost = host == ownId;
        if (isHost)
        {
            if (gameLobby == 0)
            {
                gameLobby = FindOwnGameLobby();
                if (gameLobby != 0)
                {
                    gameLobbyKnownAtMs = now;
                }
                else if (lobbyJobTries < LobbyJobTries && now - lastLobbyJobMs >= LobbyJobEveryMs && !GameLobbyRepository.Read().Held)
                {
                    lobbyJobTries++;
                    lastLobbyJobMs = now;
                    Log.Info($"[MATCHMAKING] host: asking the game for its lobby (try {lobbyJobTries})");
                    StartGameLobby();
                }
            }

            if (gameLobby != 0 && !gameLobbyPublished && queueLobby != 0 &&
                SteamService.SetData(queueLobby, KeyGameLobby, startTag + gameLobby))
            {
                gameLobbyPublished = true;
                Log.Info($"[MATCHMAKING] host: the game's lobby is {gameLobby}, published for the opponent");
            }
        }
        else
        {
            string lobbyData = gameLobby == 0 && queueLobby != 0 ? SteamService.GetData(queueLobby, KeyGameLobby) : "";
            if (lobbyData.StartsWith(startTag, StringComparison.Ordinal) && ulong.TryParse(lobbyData[startTag.Length..], out ulong published) && published != 0)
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

        SessionRole role = session.Role;
        List<ulong> members = gameLobby == 0 ? [] : SteamService.GetMembers(gameLobby);
        bool opponentLoaded = players.Any(p => !p.IsLocalPlayer && p.SteamId == opponent);
        bool inSession = role == (isHost ? SessionRole.Host : SessionRole.Client);
        bool present = queueLobby != 0 && local is { IsPlayerAtRoundtable: true } &&
                       inSession &&
                       opponentLoaded && members.Count == Need &&
                       members.Contains(ownId) && members.Contains(opponent);

        if (gameLobby != 0)
        {
            string snapshot = $"lobby={gameLobby} steamMembers=[{string.Join(", ", members)}] role={role} opponentLoaded={opponentLoaded}";
            if (snapshot != lastJoinSnapshot)
            {
                lastJoinSnapshot = snapshot;
                Log.Info($"[MATCHMAKING] waiting for Roundtable session: {snapshot}");
            }
        }

        // Steam can report LobbyEnter before Nightreign loads the party. A Steam member may still need an invite.
        if (isHost && gameLobbyPublished && !(inSession && opponentLoaded) && !inviteSent && inviteAttempts < MaxInviteAttempts &&
            (EmulatedSteam || now - gameLobbyKnownAtMs >= InviteAfterMs) && now - lastInviteAtMs >= InviteRetryMs)
        {
            lastInviteAtMs = now;
            inviteAttempts++;
            inviteSent = SteamService.Invite(gameLobby, opponent);
            Log.Info($"[MATCHMAKING] host: fallback Steam invite {(inviteSent ? "sent" : "failed")} (try {inviteAttempts}, opponent in Steam lobby: {members.Contains(opponent)}, session role: {role})");
        }

        if (!isHost && queueLobby != 0 && guestReady != present)
        {
            SteamService.SetMemberData(queueLobby, KeyArenaReady, present ? startTag + Go : "");
            guestReady = present;
        }

        // Both clients must see the party before the host signals the start. The game's own party-ready state then
        // coordinates the departure.
        bool start = isHost
            ? present && SteamService.GetMemberData(queueLobby, opponent, KeyArenaReady) == startTag + Go &&
              SteamService.SetData(queueLobby, KeyArenaStart, startTag + Go)
            : queueLobby != 0 && SteamService.GetData(queueLobby, KeyArenaStart) == startTag + Go;
        if (start && present)
        {
            warpRequestedAtMs = now;
            Log.Info($"[ARENA-TRANSFER] queue={queueLobby} gameLobby={gameLobby} local={ownId} host={host} opponent={opponent}");
            step = Step.Departing;
            nextReadyAt = now;
            readyAttempts = 0;
            ToastService.Show($"Starting {QueueName}");
            return;
        }

        // A disband or a leave: once both were in the game's lobby, one of them gone for PartyGoneMs ends the match at once
        // instead of waiting for GiveUpAfterMs (meanwhile Commence would only say "Match found").
        bool bothThere = members.Contains(ownId) && members.Contains(opponent);
        if (bothThere)
        {
            bothInGameLobby = true;
            partyGoneSinceMs = 0;
        }
        else if (bothInGameLobby)
        {
            if (partyGoneSinceMs == 0)
                partyGoneSinceMs = now;
            else if (now - partyGoneSinceMs >= PartyGoneMs)
            {
                MissMatch($"the party broke up (game lobby members [{string.Join(", ", members)}])");
                return;
            }
        }

        if (now - matchedAtMs >= GiveUpAfterMs)
            MissMatch("both players did not connect at the Roundtable");
    }

    // Both clients ready their own player through the native party flow. ArenaModule warps the party only after the
    // expedition load: the game's own departure, character select included (commit e19afb3).
    static void UpdateDeparture(Session session, long now)
    {
        List<Player> players = session.Players;
        LocalPlayer? local = session.Local;
        string name = QueueName;
        bool loaded = local is { IsPlayerAtRoundtable: false, Team: TeamType.Coop } && session.Role != SessionRole.None;
        if (loaded)
        {
            step = Step.InMatch;
            LeaveQueueLobby();
            Log.Info($"[MATCHMAKING] {name} expedition loaded");
            return;
        }

        // Arena: character select can take a while, so only give up while still at the Roundtable.
        if (now - warpRequestedAtMs >= DepartureTimeoutMs && local is { IsPlayerAtRoundtable: true })
        {
            MissMatch($"{name} expedition did not start");
            return;
        }

        if (readyAttempts >= ReadyAttempts || now < nextReadyAt || local is not { IsPlayerAtRoundtable: true } ||
            !players.Any(p => !p.IsLocalPlayer && p.SteamId == opponent))
            return;

        nextReadyAt = now + ReadyRetryMs;
        readyAttempts++;
        bool isHost = ownId == host;
        ulong expectedOpponent = opponent;
        int cardRow = QueueCardRow;
        GameThreadService.Enqueue(() =>
        {
            try
            {
                Session current = SessionRepository.GetCurrent();
                if (current.Role != (isHost ? SessionRole.Host : SessionRole.Client))
                    return;

                if (current.Local is not { IsPlayerAtRoundtable: true } ||
                    !current.Players.Any(p => !p.IsLocalPlayer && p.SteamId == expectedOpponent))
                    return;

                // Both Arena paths depart on the Arena card's row (e19afb3 and 400ad0e did): its expedition gets the Arena rules.
                // Battle Royale departs on its own card: the card event turns the Battle Royale mode on in every game.
                GameLobbyRepository.MarkReady(isHost, cardRow);
                Log.Info($"[MATCHMAKING] {name} native ready sent");
            }
            catch (Exception error)
            {
                Log.Error($"[MATCHMAKING] {name} native ready failed: {error.Message}");
            }
        });
    }

    static void MissMatch(string reason)
    {
        Log.Info($"[MATCHMAKING] match missed: {reason}");
        LeaveQueueLobby();
        LeaveGameLobby(reason);
        step = Step.Idle;
        ToastService.Show(fromRoom ? "The match did not start" : "Match missed: press Commence to search again");
    }

    /// <summary>
    /// Logs the game's lobby and session when they change. With a lobby held the Commence button takes the party path,
    /// which our Commence breakpoint never sees.
    /// </summary>
    static void LogLobbyState(Session session)
    {
        (bool held, int members) = GameLobbyRepository.Read();
        string state = $"game lobby {(held ? $"held, {members} member(s)" : "not held")}, session role {session.Role}";
        if (state == lastLobbyState)
            return;
        lastLobbyState = state;
        Log.Info($"[MATCHMAKING] {state}");
    }

    // The game's lobby and start functions run on the game thread (they allocate): each one is queued for the next frame.

    static void StartGameLobby() => GameThreadService.Enqueue(() =>
    {
        try
        {
            if (GameLobbyRepository.StartLobbyJob(out byte state))
                Log.Info($"[MATCHMAKING] the game's lobby job started from state {state}");
            else
                Log.Info($"[MATCHMAKING] the game is busy with its lobby (state {state}): no second lobby");
        }
        catch (Exception error)
        {
            Log.Error($"[MATCHMAKING] lobby job not started: {error.Message}");
        }
    });

    static void LeaveGameLobby(string why) => GameThreadService.Enqueue(() =>
    {
        try
        {
            if (GameLobbyRepository.Leave())
                Log.Info($"[MATCHMAKING] left the game's lobby: {why}");
        }
        catch (Exception error)
        {
            Log.Error($"[MATCHMAKING] game lobby not left: {error.Message}");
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
            // Seamless Co-op also tags our Steam queue lobbies. Only a game-created lobby has inviteParam.
            if (lobby != queueLobby && SteamService.GetData(lobby, SeamlessLobbyKey) != "" &&
                SteamService.GetData(lobby, "inviteParam") != "" &&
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
