using System.Runtime.InteropServices;
using Nightclash.Mod.Models;
using Nightclash.Mod.Services;
using Nightclash.Mod.Network;
using Nightclash.Shared.ModFlags;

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
/// 4. A custom match room's players now say at the table that they are ready; the queue's are ready from the start.
///    Both games confirm the expected opponent is connected at the Roundtable. The host commits the start through the
///    queue lobby, then each game readies its player through the game's own expedition departure (character select included).
///    After the expedition loads, ArenaModule warps the party to the arena. This is the start of commit e19afb3, which worked
///    on two instances and on real Steam; the game keeps the multiplayer session through it.
///    Faster starts that were tried and dropped (the session was lost on two instances, 2026-12-09) are in MEMORY_MAP §12 and §25.
/// 5. Back at the Roundtable after the match: each game leaves that match's lobby (the opponent was a stranger), the queue is idle.
/// The Battle Royale card has its own queue (Leonardo 2026-12-10): the same steps, the departure on the Battle Royale card's row and
/// no warp (the card's events and the BR modules run the match). A Battle Royale queue match is Need players for now.
/// The Arena warp and its recovery belong only to Arena.
/// A custom match room (CustomRoomModule) starts its match here too, of any size and with its teams, from step 3 on: its lobby takes the queue lobby's place
/// and stays open after the match.
/// The status is shown in toasts, and a blinking Roundtable message repeats while searching; the Commence dialog says what a
/// press did (CommenceService).
/// </summary>
public static partial class MatchmakingModule
{
    const int Need = 2;

    // Queue lobby data. `proto` changes whenever this format changes, so different builds never meet.
    const string KeyTag = "nrpvp", KeyProto = "proto", KeyMode = "mode", KeyNeed = "need";
    const string KeyHost = "host", KeyRoster = "roster", KeyState = "state", KeyGameLobby = "sc_lobby";
    const string KeyArenaReady = "arena_ready", KeyArenaStart = "arena_start";
    const string Proto = "cs7", Go = "go", Here = "here", Cancel = "cancel";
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
    const long SearchMessageEveryMs = 6000;
    const long SearchMessagePickupMs = 1000;
    const long LobbyJobEveryMs = 5000;
    const int LobbyJobTries = 3;
    const long InviteAfterMs = 25000;
    const long InviteRetryMs = 10000;
    const int MaxInviteAttempts = 3;

    // An emulated Steam (gbe_fork, the steam_settings folder next to the game: two instances on one PC) reports the overlay on, but
    // a steam:// link goes to the real Steam, which starts the game a second time (seen 2026-12-09). There the host invites at once.
    static readonly bool EmulatedSteam = Directory.Exists(Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? "", "steam_settings"));
    const long GiveUpAfterMs = 120000;
    const long PartyGoneMs = 3000; // a player out of the game's lobby this long after all were in it = the match fell apart
    const long SettleMs = 2000; // everybody loaded at the Roundtable this long = they met
    const long TellWhoIsMissingMs = 10000;

    // A game can miss a player who stands right there: its connection to them is stuck, and only a new party brings it back (seen
    // 2026-12-14, the second match in a row of three players). Everybody in the party's lobby and somebody still unseen this long =
    // the owner of the room makes a new party.
    const long RemakePartyAfterMs = 25000;
    const long PartyPauseMs = 3000; // from leaving a party to making the next one: every game notices that the old one is gone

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
    /// The mode of the match this game departed for, None outside of one.
    /// </summary>
    public static MatchMode MatchedMode =>
        step is not (Step.Departing or Step.InMatch) ? MatchMode.None
        : queue == Queue.BattleRoyale ? MatchMode.BattleRoyale
        : MatchMode.Arena;

    /// <summary>
    /// The teams of the match this game is in, null when there are none. Fixed from the start to the Roundtable, also when the room
    /// closes meanwhile.
    /// </summary>
    internal static RoomTeams? Teams => InMatch ? teams : null;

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
    internal static string RoomMatchId => $"{queueLobby}/{startTag.TrimEnd(':')}";
    internal static BotSession? Bots { get; private set; }
    static BotDeployment? deployment;
    internal static void FinishBotMatch() => deployment?.Finish();
    internal static void ResetArenaBots() => deployment?.ResetRound();
    internal static BotMatchSync? BotMatch { get; private set; }

    static void EndBots()
    {
        MessageBus.Inputs = null;
        deployment?.Dispose();
        deployment = null;
        BotMatch = null;
        Bots?.Dispose();
        Bots = null;
    }
    static string startTag = "";

    // Searching
    static ulong queueLobby;
    static ulong pendingCall;
    static Call pendingKind;
    static ulong joinTarget;
    static long lastSearchMs;
    static long searchStartedAtMs;
    static int lastMemberCount;
    static long nextSearchMessageAt;
    static long clearSearchMessageAt;

    // Matched
    static ulong host;
    static ulong[] rivals = []; // the match's other players
    static RoomTeams? teams; // who plays with whom, null = everyone alone (a queue's match)
    static long matchedAtMs;
    static ulong gameLobby; // the host's game lobby (Seamless Co-op's)
    static long gameLobbyKnownAtMs;
    static int lobbyJobTries;
    static long lastLobbyJobMs;
    static bool linkOpened;
    static bool gameLobbyPublished, inviteSent;
    static int inviteAttempts;
    static long lastInviteAtMs;
    static string? lastJoinSnapshot;
    static bool allWereInLobby; // everybody was seen in the game's lobby during this match
    static long partyGoneSinceMs; // since when one of them is gone (0 = all there)
    static long togetherSinceMs; // since when everybody is loaded at the host's Roundtable (0 = not yet)
    static bool ownReady, gatheredTold, missingTold;
    static string sharedReady = ""; // what this game last told the others
    static readonly HashSet<ulong> othersReady = [];
    static bool forced; // the owner does not wait for the players to be ready
    static long meetingSinceMs; // when the players were called together
    static long apartSinceMs; // since when all are in the party's lobby and somebody is still unseen (0 = not so)
    static long partyLeftAtMs; // when this game last left a party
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
            TellGameEvents();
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
                if (local is not { IsPlayerAtRoundtable: true })
                    deployment?.Update(session, now);
                // The character type reads 0 during a map load too (map id FFFFFFFF), so wait for the m10 map id.
                if (local is { IsPlayerAtRoundtable: true })
                {
                    EndBots();
                    LeaveQueueLobby();
                    step = Step.Idle;
                    Log.Info("[MATCHMAKING] back at the Roundtable: the match is over, the queue is idle");
                    // A room's party ends once its other players are back too (CustomRoomModule).
                    if (!fromRoom || host != ownId)
                        LeaveGameLobby("back from a matchmade match (the opponent is not a party member)");
                }
                break;
        }

        UpdateSearchMessage(now, step == Step.Searching && local is { IsPlayerAtRoundtable: true });

        CommenceService.CurrentPhase = step switch
        {
            Step.Searching => CommenceService.Phase.Searching,
            Step.Matched or Step.Departing or Step.InMatch => CommenceService.Phase.Matched,
            _ => CustomRoomModule.IsBusy ? CommenceService.Phase.InRoom : CommenceService.Phase.Idle,
        };
    }

    static void UpdateSearchMessage(long now, bool show)
    {
        try
        {
            if (clearSearchMessageAt != 0 && (!show || now >= clearSearchMessageAt))
            {
                // The event normally clears the request. Expire any request the game did not pick up.
                EventFlagRepository.Set(GameFlags.Matchmaking.Searching, false);
                clearSearchMessageAt = 0;
            }

            if (show && now >= nextSearchMessageAt)
            {
                nextSearchMessageAt = now + SearchMessageEveryMs;
                EventFlagRepository.Set(GameFlags.Matchmaking.Searching, true);
                clearSearchMessageAt = now + SearchMessagePickupMs;
            }
        }
        catch (InvalidOperationException)
        {
            // Flag storage can be unavailable during map transitions. Retry pending cleanup on the next tick.
        }
    }

    /// <summary>
    /// The player quit to the main menu: the search or the match ends here, and this game leaves both lobbies.
    /// </summary>
    internal static void OnMainMenu()
    {
        EndBots();
        if (IsIdle)
            return;
        Log.Info($"[MATCHMAKING] the player quit to the main menu ({step})");
        bool inMatch = InMatch;
        LeaveQueueLobby();
        pendingCall = 0;
        pendingKind = Call.None;
        step = Step.Idle;
        if (inMatch)
            LeaveGameLobby("the player quit to the main menu");

        // The game's own session is Seamless Co-op's to leave: the log says whether it did.
        ulong[] stillIn = [.. enteredLobbies.Where(lobby => SteamService.GetMembers(lobby).Contains(ownId))];
        Log.Info($"[MATCHMAKING] Steam lobbies this game is still in: [{string.Join(", ", stillIn)}]");
    }

    /// <summary>
    /// The game's own events (no night boss, no Day 3) follow this flag: the expedition of a custom match comes from no card.
    /// It is saved with the character, so one left ON is turned OFF here too.
    /// </summary>
    static void TellGameEvents()
    {
        bool battleRoyale = MatchedMode == MatchMode.BattleRoyale;
        if (EventFlagRepository.IsOn(GameFlags.MatchMode.DirectBattleRoyale) != battleRoyale)
            EventFlagRepository.Set(GameFlags.MatchMode.DirectBattleRoyale, battleRoyale);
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
        EndBots();
        teams = null;
        startTag = "";
        searchStartedAtMs = Environment.TickCount64;
        step = Step.Searching;
        lastSearchMs = 0;
        lastMemberCount = 0;
        nextSearchMessageAt = 0;
        Log.Info($"[MATCHMAKING] searching ({QueueMode})");
        ToastService.Show(queue == Queue.BattleRoyale ? "Battle Royale: searching for players..." : "Searching for an opponent...");
    }

    /// <summary>
    /// Never online without Seamless Co-op: the game's own servers (and their anti-cheat) are never used with mods.
    /// </summary>
    internal static bool SeamlessIsLoaded => GetModuleHandleW("nrsc.dll") != 0;

    /// <summary>
    /// The custom match room `room` starts a match of `mode`. Every game of the room calls it with the same `tag`, new for each start.
    /// </summary>
    internal static void StartFromRoom(ulong room, ulong hostId, RoomTeams matchTeams, MatchMode mode, string tag)
    {
        if (!IsIdle)
        {
            Log.Error($"[MATCHMAKING] the room cannot start a match now (step {step})");
            return;
        }
        queue = mode == MatchMode.BattleRoyale ? Queue.BattleRoyale : Queue.Arena;
        fromRoom = true;
        startTag = tag;
        teams = RoomTeams.Parse(matchTeams.ToString()); // a copy: the room goes on changing its own after the match
        EndBots();
        if (teams.Bots.Any() && int.TryParse(tag.TrimEnd(':'), out int round))
        {
            Bots = new(room, round, hostId, ownId, teams);
            MessageBus.Inputs = Bots.Inputs;
            BotMatch = new(round, teams, ownId == hostId,
                key => SteamService.GetData(room, key),
                (key, value) => SteamService.SetData(room, key, value),
                id => SteamService.GetMemberData(room, id, BotMatchSync.MemberKey),
                value => SteamService.SetMemberData(room, BotMatchSync.MemberKey, value),
                () => SteamService.GetOwner(room) == hostId);
            deployment = new(Bots, teams, mode, BotMatch);
        }
        queueLobby = room;
        // The party of the room's last match goes on, unless somebody in it is not in this one: leaving a party shows everybody
        // in it "Team disbanded".
        ulong kept = hostId == ownId ? KeptParty(room, [.. matchTeams.Humans]) : 0;
        // A lobby of the game left from before would be taken for this match's.
        enteredLobbies.Clear();
        if (kept == 0 && GameLobbyRepository.Read().Held)
            LeaveGameLobby("left over from before this room's match");
        EnterMatched(hostId, [.. matchTeams.Humans], Environment.TickCount64);
        if (kept != 0)
        {
            gameLobby = kept;
            gameLobbyKnownAtMs = Environment.TickCount64;
            Log.Info($"[MATCHMAKING] host: the party of the last match goes on (lobby {kept})");
        }
    }

    /// <summary>
    /// The party lobby this game holds as its owner, when everybody in it plays this match too; 0 otherwise.
    /// </summary>
    static ulong KeptParty(ulong room, ulong[] players)
    {
        (bool held, int members) = GameLobbyRepository.Read();
        if (!held)
            return 0;
        // The newest lobby this game entered (the game may move the party at the departure), else the last match's party itself.
        foreach (ulong lobby in Enumerable.Reverse(enteredLobbies).Append(gameLobby).Distinct())
        {
            if (lobby == 0 || lobby == room || SteamService.GetData(lobby, SeamlessLobbyKey) == "" || SteamService.GetOwner(lobby) != ownId)
                continue;
            List<ulong> inside = SteamService.GetMembers(lobby);
            if (!inside.Contains(ownId) || inside.Count != members)
                continue;
            if (inside.All(players.Contains))
                return lobby;
            Log.Info($"[MATCHMAKING] host: the last party ({string.Join(", ", inside)}) has a player who is not in this match: a new party");
            return 0;
        }
        Log.Info("[MATCHMAKING] host: a party is held but its Steam lobby is not known: a new party");
        return 0;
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
        rivals = [.. members.Where(id => id != ownId)];
        matchedAtMs = meetingSinceMs = now;
        gatheredTold = missingTold = forced = false;
        ForgetParty();
        ownReady = !fromRoom;
        sharedReady = "";
        othersReady.Clear();
        Log.Info($"[MATCHMAKING] MATCH READY: {QueueName}, host {host} ({(host == ownId ? "this game" : "another")}), others {string.Join(", ", rivals)}");
        ToastService.Show(fromRoom ? "Meeting at the owner's Roundtable..."
            : queue == Queue.BattleRoyale ? "Players found! Starting the match..." : "Opponent found! Starting the match...");
    }

    /// <summary>
    /// The players have no party yet, or have to meet in a new one.
    /// </summary>
    static void ForgetParty()
    {
        gameLobby = 0;
        gameLobbyKnownAtMs = 0;
        lobbyJobTries = 0;
        lastLobbyJobMs = 0;
        linkOpened = gameLobbyPublished = inviteSent = false;
        inviteAttempts = 0;
        lastInviteAtMs = 0;
        lastJoinSnapshot = null;
        allWereInLobby = false;
        partyGoneSinceMs = togetherSinceMs = apartSinceMs = 0;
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
                else if (lobbyJobTries < LobbyJobTries && now - lastLobbyJobMs >= LobbyJobEveryMs &&
                         now - partyLeftAtMs >= PartyPauseMs && !GameLobbyRepository.Read().Held)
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
            ulong.TryParse(Tagged(SteamService.GetData(queueLobby, KeyGameLobby)), out ulong published);
            if (gameLobby != 0 && published != gameLobby)
            {
                Log.Info($"[MATCHMAKING] the host gave up its game's lobby {gameLobby}: waiting for the next one");
                ForgetParty();
            }
            if (gameLobby == 0 && published != 0)
            {
                gameLobby = published;
                Log.Info($"[MATCHMAKING] the host published its game's lobby {gameLobby}");
            }
            if (gameLobby != 0 && !linkOpened)
            {
                linkOpened = true;
                if (SteamService.GetMembers(gameLobby).Contains(ownId))
                    Log.Info("[MATCHMAKING] already in the host's party from the last match");
                else
                    OpenJoinLink(gameLobby, host);
            }
        }

        List<ulong> members = gameLobby == 0 ? [] : SteamService.GetMembers(gameLobby);
        bool othersLoaded = rivals.All(rival => players.Any(p => !p.IsLocalPlayer && p.SteamId == rival));
        bool allInLobby = members.Contains(ownId) && rivals.All(members.Contains);
        // Never the session role here: the game makes the session only once everybody is marked ready, so waiting for it left the
        // mark to the players' own Commence (logs up to 2026-12-14: 3 to 116 s lost). The host's game must count everybody too: a
        // mark before that starts the host alone (2026-12-09).
        bool together = queueLobby != 0 && local is { IsPlayerAtRoundtable: true } && othersLoaded && allInLobby &&
                        members.Count == rivals.Length + 1 && (!isHost || GameLobbyRepository.Read().Members > rivals.Length);

        if (gameLobby != 0)
        {
            string snapshot = $"lobby={gameLobby} steamMembers=[{string.Join(", ", members)}] role={session.Role} othersLoaded={othersLoaded} together={together}";
            if (snapshot != lastJoinSnapshot)
            {
                lastJoinSnapshot = snapshot;
                Log.Info($"[MATCHMAKING] meeting at the Roundtable: {snapshot}");
            }
        }

        // Steam can report LobbyEnter before Nightreign loads the party. A Steam member may still need an invite.
        if (isHost && gameLobbyPublished && !(othersLoaded && allInLobby) && !inviteSent && inviteAttempts < MaxInviteAttempts &&
            (EmulatedSteam || now - gameLobbyKnownAtMs >= InviteAfterMs) && now - lastInviteAtMs >= InviteRetryMs)
        {
            lastInviteAtMs = now;
            inviteAttempts++;
            inviteSent = true;
            foreach (ulong rival in rivals.Where(rival => !members.Contains(rival) || players.All(p => p.SteamId != rival)))
            {
                bool sent = SteamService.Invite(gameLobby, rival);
                inviteSent &= sent;
                Log.Info($"[MATCHMAKING] host: fallback Steam invite to {rival} {(sent ? "sent" : "failed")} (try {inviteAttempts}, in Steam lobby: {members.Contains(rival)})");
            }
        }

        if (!together)
            togetherSinceMs = 0;
        else if (togetherSinceMs == 0)
            togetherSinceMs = now;
        bool allHere = AllHere(now);
        if (allHere)
        {
            matchedAtMs = now; // the limit below is for meeting, not for getting ready
            if (fromRoom && !gatheredTold)
            {
                gatheredTold = true;
                if (!ownReady)
                    ToastService.Show("Everyone is here: press Ready at the table");
            }
        }
        else if (fromRoom && !missingTold && now - meetingSinceMs >= TellWhoIsMissingMs)
        {
            missingTold = true;
            ToastService.Show($"Waiting for {WhoIsMissing()} to arrive");
        }

        if (allHere || !allInLobby)
            apartSinceMs = 0;
        else if (apartSinceMs == 0)
            apartSinceMs = now;
        else if (isHost && fromRoom && now - apartSinceMs >= RemakePartyAfterMs)
        {
            Log.Info($"[MATCHMAKING] everybody is in the game's lobby but {WhoIsMissing()} did not say \"here\": a new party");
            ToastService.Show($"{WhoIsMissing()} could not connect: trying again");
            SteamService.SetData(queueLobby, KeyGameLobby, startTag + "0");
            LeaveGameLobby("a player could not connect");
            enteredLobbies.Clear();
            ForgetParty();
            return;
        }

        ShareReady(now);
        if (StartSignal(isHost, now) is { } signal)
        {
            if (signal == Cancel)
            {
                MissMatch("the owner cancelled the match", "The owner cancelled the match");
                return;
            }
            if (together)
            {
                warpRequestedAtMs = now;
                Log.Info($"[ARENA-TRANSFER] queue={queueLobby} gameLobby={gameLobby} local={ownId} host={host} others={string.Join(",", rivals)}");
                step = Step.Departing;
                nextReadyAt = now;
                readyAttempts = 0;
                ToastService.Show($"Starting {QueueName}");
                return;
            }
        }

        // A disband or a leave: once all were in the game's lobby, one of them gone for PartyGoneMs ends the match at once instead
        // of waiting for GiveUpAfterMs (meanwhile Commence would only say "Match found"). Gone from the queue lobby (the room)
        // counts from the start: a guest's game cannot leave the host's lobby by itself.
        if (allInLobby)
            allWereInLobby = true;
        List<ulong> queued = fromRoom ? CustomRoomModule.PresentMembers() : SteamService.GetMembers(queueLobby);
        if ((allInLobby || !allWereInLobby) && rivals.All(queued.Contains))
            partyGoneSinceMs = 0;
        else if (partyGoneSinceMs == 0)
            partyGoneSinceMs = now;
        else if (now - partyGoneSinceMs >= PartyGoneMs)
        {
            MissMatch($"the party broke up (game lobby members [{string.Join(", ", members)}], queue lobby members [{string.Join(", ", queued)}])");
            return;
        }

        if (now - matchedAtMs >= GiveUpAfterMs)
            MissMatch("the players did not meet at the Roundtable");
    }

    // ---- Ready ----
    // Each game tells the others how far it is (KeyArenaReady, its own member data): Here once it sees everybody at the Roundtable,
    // Go once its player is ready too. The queue's players are ready from the start; a room's say so at the table (CustomRoomMenu).
    // The host starts when all are at Go, or at Here after a forced start.

    /// <summary>
    /// A custom match is waiting at the Roundtable for its players to meet and be ready.
    /// </summary>
    internal static bool WaitsForReady => step == Step.Matched && fromRoom;

    internal static bool IsReady => ownReady;

    /// <summary>
    /// This game sees everybody. The others may not yet: AllHere.
    /// </summary>
    static bool Gathered(long now) => togetherSinceMs != 0 && now - togetherSinceMs >= SettleMs;

    static bool SaidHere(ulong player) => ReadyOf(player) is Here or Go;

    static bool AllHere(long now) => Gathered(now) && rivals.All(SaidHere);

    static string WhoIsMissing()
    {
        string[] names = [.. rivals.Where(rival => !SaidHere(rival)).Select(CustomRoomModule.NameOf)];
        return names.Length == 0 ? "everyone" : string.Join(", ", names);
    }

    internal static string? ToggleReady()
    {
        if (!WaitsForReady)
            return NothingToGetReadyFor;
        ownReady = !ownReady;
        Log.Info($"[MATCHMAKING] this player is {(ownReady ? "ready" : "not ready")}");
        ToastService.Show(!ownReady ? "You are not ready"
            : AllHere(Environment.TickCount64) ? $"You are ready ({othersReady.Count + 1}/{rivals.Length + 1})"
            : $"You are ready: waiting for {WhoIsMissing()} to arrive");
        return null;
    }

    static string NothingToGetReadyFor => InMatch ? "The match is starting" : "No match is waiting for you";

    /// <summary>
    /// Owner: the match starts at once, whoever is not ready; with a player still on the way, as soon as they are here.
    /// </summary>
    internal static string? ForceStart()
    {
        if (!WaitsForReady)
            return NothingToGetReadyFor;
        if (host != ownId)
            return "Only the owner of the room can do that";
        forced = true;
        Log.Info("[MATCHMAKING] forced start");
        return AllHere(Environment.TickCount64) ? null : $"The match starts as soon as {WhoIsMissing()} can join";
    }

    /// <summary>
    /// The owner calls the match off for everyone; for a guest it ends here, and the host's game sees the guest leave the room.
    /// </summary>
    internal static string? CancelStart()
    {
        if (!WaitsForReady)
            return NothingToGetReadyFor;
        if (host == ownId)
            SteamService.SetData(queueLobby, KeyArenaStart, startTag + Cancel);
        MissMatch("cancelled by this player", host == ownId ? "You cancelled the match" : "You left the match");
        return null;
    }

    static void ShareReady(long now)
    {
        string state = !Gathered(now) ? "" : ownReady ? Go : Here;
        if (queueLobby != 0 && state != sharedReady)
        {
            SteamService.SetMemberData(queueLobby, KeyArenaReady, state == "" ? "" : startTag + state);
            sharedReady = state;
        }

        if (!fromRoom)
            return;
        foreach (ulong rival in rivals)
        {
            if (ReadyOf(rival) != Go)
                othersReady.Remove(rival);
            else if (othersReady.Add(rival))
                ToastService.Show($"{CustomRoomModule.NameOf(rival)} is ready ({othersReady.Count + (sharedReady == Go ? 1 : 0)}/{rivals.Length + 1})");
        }
    }

    static string ReadyOf(ulong player) => Tagged(SteamService.GetMemberData(queueLobby, player, KeyArenaReady));

    /// <summary>
    /// What the host decided: Go, Cancel, or null for nothing yet. The host decides here, with every game at the Roundtable; the
    /// game's own party-ready state then coordinates the departure.
    /// </summary>
    static string? StartSignal(bool isHost, long now)
    {
        if (queueLobby == 0)
            return null;
        if (!isHost)
            return Tagged(SteamService.GetData(queueLobby, KeyArenaStart)) is (Go or Cancel) and var signal ? signal : null;

        return AllHere(now) && (forced || (ownReady && rivals.All(rival => ReadyOf(rival) == Go))) &&
               SteamService.SetData(queueLobby, KeyArenaStart, startTag + Go) ? Go : null;
    }

    /// <summary>
    /// A value of this start without its tag, "" when it is from another one.
    /// </summary>
    static string Tagged(string value) => value.StartsWith(startTag, StringComparison.Ordinal) ? value[startTag.Length..] : "";

    // Both clients ready their own player through the native party flow. ArenaModule warps the party only after the
    // expedition load: the game's own departure, character select included (commit e19afb3).
    static void UpdateDeparture(Session session, long now)
    {
        List<Player> players = session.Players;
        LocalPlayer? local = session.Local;
        string name = QueueName;
        bool soloHost = fromRoom && Bots != null && ownId == host && rivals.Length == 0;
        bool loaded = local is { IsPlayerAtRoundtable: false, Team: TeamType.Coop } &&
                      local.MapId != uint.MaxValue && (session.Role != SessionRole.None || soloHost);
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
            !rivals.All(rival => players.Any(p => p.SteamId == rival)))
            return;

        nextReadyAt = now + ReadyRetryMs;
        readyAttempts++;
        bool isHost = ownId == host;
        ulong[] expected = rivals;
        int cardRow = QueueCardRow;
        GameThreadService.Enqueue(() =>
        {
            try
            {
                Session current = SessionRepository.GetCurrent();
                if (current.Local is not { IsPlayerAtRoundtable: true } ||
                    !expected.All(player => current.Players.Any(p => p.SteamId == player)))
                    return;

                // Both Arena paths depart on the Arena card's row (e19afb3 and 400ad0e did): its expedition gets the Arena rules.
                GameLobbyRepository.MarkReady(isHost, cardRow);
                Log.Info($"[MATCHMAKING] {name} native ready sent");
            }
            catch (Exception error)
            {
                Log.Error($"[MATCHMAKING] {name} native ready failed: {error.Message}");
            }
        });
    }

    static void MissMatch(string reason, string? news = null)
    {
        EndBots();
        Log.Info($"[MATCHMAKING] match missed: {reason}");
        LeaveQueueLobby();
        LeaveGameLobby(reason);
        step = Step.Idle;
        ToastService.Show(news ?? (fromRoom ? "The match did not start" : "Match missed: press Commence to search again"));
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

    internal static void LeaveGameLobby(string why)
    {
        if (GameLobbyRepository.Read().Held)
            partyLeftAtMs = Environment.TickCount64;
        GameThreadService.Enqueue(() =>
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
    }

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
