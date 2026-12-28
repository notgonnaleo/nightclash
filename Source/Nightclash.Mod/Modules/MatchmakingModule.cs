using Nightclash.GameApi.UI;
using System.Runtime.InteropServices;
using Nightclash.Mod.Models;
using Nightclash.Mod.Network;
using Nightclash.Mod.Services;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Steam matchmaking for a 1v1 Arena: Commence on the Arena card finds an opponent and starts the match with no other click.
/// There is no server of ours. The players who search meet in a hidden Steam lobby (the queue lobby) that the mod creates and
/// tags, so other copies of the mod find it through Steam's lobby search:
/// 1. Searching: every SearchEveryMs a search for our lobbies; join the lowest id found, else create one. A player alone in its
///    lobby who finds a lower one moves there, so two lobbies made at the same time end up as one.
/// 2. The lobby is full: its owner closes it and writes the host (itself, or the largest party's host), roster, state=go.
/// 3. Matched: the host's game makes its own multiplayer lobby (the one Invite Members makes, taken over by Seamless Co-op) and
///    publishes its id in its own member data on the queue lobby (sc_lobby: the host may not be the owner, who alone writes the
///    lobby's data); the opponent's game joins it through a steam://joinlobby link (and, if that
///    did not bring it in after InviteAfterMs, a Steam invite from the host).
/// 4. A custom match room's players now say at the table that they are ready; the queue's are ready from the start.
///    Both games confirm the expected opponent is connected at the Roundtable. The host commits the start through the
///    queue lobby, then each game readies its player through the game's own expedition departure (character select included).
///    After the expedition loads, ArenaModule warps the party to the arena. This is the start of commit e19afb3, which worked
///    on two instances and on real Steam; the game keeps the multiplayer session through it.
///    Faster starts that were tried and dropped (the session was lost on two instances, 2026-12-09) are in MEMORY_MAP §12 and §25.
/// 5. Back at the Roundtable after the match: each game leaves that match's lobby (the opponent was a stranger), the queue is idle.
/// The Battle Royale card has its own queue (Leonardo 2026-12-10): the same steps, the departure on the Battle Royale card's row and
/// no warp (the card's events and the BR modules run the match).
/// The Arena warp and its recovery belong only to Arena.
/// Solo, Duo and Trio (Matchmaking Settings > Number of Players) are separate queues. An Arena has 2 teams: 2, 4 and
/// 6 players (Leonardo 2026-12-15). A Battle Royale always has 6 players: 6, 3 and 2 teams (Leonardo 2026-12-24; fewer only in a
/// custom room). mm_need changes the count for a test. A Seamless Co-op party queues together: its host searches and publishes the
/// queue lobby on the party's own lobby (KeyPartyQueue), and the other members follow. Each member's ticket (KeyParty, KeySize)
/// says which party it belongs to; the queue's owner packs the parties into teams (QueuePacking, never splitting one), fills a
/// short party with players who came alone, and writes the teams into the roster. The host of the match is the host of the
/// largest party, whose own lobby becomes the match's; the other parties leave theirs. After the match only that party stays.
/// A custom match room (CustomRoomModule) starts its match here too, of any size and with its teams, from step 3 on: its lobby takes the queue lobby's place
/// and stays open after the match.
/// The Free-for-All card has its own queue (Leonardo 2026-12-04, PROJECT_SCOPE Arena 1b): everyone alone, 3 to 6 players, Number of
/// Players does not apply and a party queues together but plays as rivals. The match starts at once with 6; from 3 the owner
/// writes a start time FreeForAllFillWaitMs ahead (KeyStartAt) and starts with whoever is there then. A party of 3 or more needs
/// nobody else and starts at once. The match then runs as an Arena (ArenaModule, ArenaRoundModule) with one team per player.
/// The status is shown in toasts, and a blinking Roundtable message repeats while searching; the Commence dialog says what a
/// press did (CommenceService).
/// </summary>
public static partial class MatchmakingModule
{
    /// <summary>
    /// Players per match for a test (console mm_need), 0 = the mode's own (GetNeed).
    /// </summary>
    internal static int NeedOverride;

    /// <summary>
    /// The players of a match with teams of `size`: a Battle Royale always has 6, an Arena two teams. `needOverride` (0 = none)
    /// changes it for a test, always with room for a rival.
    /// </summary>
    internal static int GetNeed(Queue queue, int size, int needOverride)
    {
        const int BattleRoyalePlayers = 6;

        if (needOverride > 0)
        {
            return Math.Max(needOverride, size + 1);
        }
        return queue == Queue.BattleRoyale ? BattleRoyalePlayers : 2 * size;
    }

    /// <summary>
    /// A Free-for-All has FreeForAllMin to FreeForAllMax players. From FreeForAllMin the queue waits FreeForAllFillWaitMs for more.
    /// </summary>
    const int FreeForAllMin = 3, FreeForAllMax = 6;
    const long FreeForAllFillWaitMs = 40000; // Leonardo 2026-12-16 (90 s until then)

    /// <summary>
    /// A Free-for-All's most players: a party of FreeForAllMin or more plays alone, as many as it is; else FreeForAllMax (mm_need
    /// changes it for a test).
    /// </summary>
    static int FreeForAllNeed(int party) => GetFreeForAllNeed(party, NeedOverride);

    internal static int GetFreeForAllNeed(int party, int needOverride)
    {
        if (party >= FreeForAllMin)
        {
            return party;
        }
        return needOverride > 0 ? Math.Clamp(needOverride, FreeForAllMin, FreeForAllMax) : FreeForAllMax;
    }

    // Queue lobby data. `proto` changes whenever this format changes, so different builds never meet.
    const string KeyTag = "nrpvp", KeyProto = "proto", KeyMode = "mode", KeyNeed = "need";
    const string KeyHost = "host", KeyRoster = "roster", KeyState = "state", KeyGameLobby = "sc_lobby";
    const string KeyArenaReady = "arena_ready", KeyArenaStart = "arena_start";
    const string KeyFit = "fit", KeyBounce = "bounce"; // the largest party that still fits; the parties sent away
    const string KeyStartAt = "start_at"; // Free-for-All: when the match starts with whoever is there (Unix ms, Steam's clock), "" = not yet
    const string KeyParty = "party", KeySize = "size"; // member data: the ticket (party leader, party size)
    const string KeyPartyQueue = "nrpvp_q"; // the party host's member data on the party's own lobby: "queue lobby;queue;team size;need"
    internal const string Go = "go", Here = "here", Cancel = "cancel";
    // The mod's version: only games of the same version find each other's queue lobbies.
    static readonly string Proto = ApiBuild.ModVersion;
    static string QueueMode => GetQueueMode(queue, teamSize);
    static string QueueName => GetQueueName(queue, teamSize);

    /// <summary>
    /// A queue as its lobby's data says it: only searches with the same text meet.
    /// </summary>
    internal static string GetQueueMode(Queue queue, int teamSize)
    {
        return queue switch
        {
            Queue.BattleRoyale => $"battleroyale-{teamSize}",
            Queue.FreeForAll => "ffa",
            _ => $"arena-{teamSize}",
        };
    }

    /// <summary>
    /// A queue as the player reads it.
    /// </summary>
    internal static string GetQueueName(Queue queue, int teamSize)
    {
        if (queue == Queue.FreeForAll)
        {
            return "Free-for-All";
        }
        string split = teamSize switch
        {
            2 => " Duo",
            3 => " Trio",
            _ => "",
        };
        return (queue == Queue.BattleRoyale ? "Battle Royale" : "Arena") + split;
    }

    internal static MatchMode GetMatchMode(Queue queue)
    {
        return queue switch
        {
            Queue.BattleRoyale => MatchMode.BattleRoyale,
            Queue.FreeForAll => MatchMode.FreeForAll,
            _ => MatchMode.Arena,
        };
    }

    internal static Queue GetQueue(MatchMode mode)
    {
        return mode switch
        {
            MatchMode.BattleRoyale => Queue.BattleRoyale,
            MatchMode.FreeForAll => Queue.FreeForAll,
            _ => Queue.Arena,
        };
    }

    // A Free-for-All departs on the Arena card's row, the departure that is proven (its own row's vanilla expedition is the final
    // Nightlord's); MatchedMode tells the modules it is a Free-for-All.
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
    const long GiveUpAfterMs = 60000; // matched and not everybody met at the Roundtable this long = the match failed
    const long PartyGoneMs = 3000; // a player out of the game's lobby this long after all were in it = the match fell apart
    const long SettleMs = 2000; // everybody loaded at the Roundtable this long = they met
    const long TellWhoIsMissingMs = 10000;

    // A game can miss a player who stands right there: its connection to them is stuck, and only a new party brings it back (seen
    // 2026-12-14, the second match in a row of three players). Everybody in the party's lobby and somebody still unseen this long =
    // the owner of the room makes a new party.
    const long RemakePartyAfterMs = 25000;
    const long PartyPauseMs = 3000; // from leaving a party to making the next one: every game notices that the old one is gone

    const long DepartureTimeoutMs = 120000;
    private const long SilentPlayerMs = 10000; // a player of the match not heard this long (three hellos) is gone, not loading
    const string SessionLostNews = "Connection lost: the match ended";
    const long ReadyRetryMs = 5000;
    const int ReadyAttempts = 3;

    enum Step { Off, Idle, Searching, Matched, Departing, InMatch }
    internal enum Queue { Arena, BattleRoyale, FreeForAll }
    enum Call { None, Search, Create, Join }

    static Step step = Step.Off;

    internal static string DebugStatus => unavailable ? "Unavailable"
        : $"{step} {QueueName} (queue {lastMemberCount}/{need}, party {partySize}{(partyLeader != 0 && partyLeader != ownId ? $" of {partyLeader}" : "")})";
    internal static (ulong Queue, ulong Game) DebugLobbies => (queueLobby, gameLobby);

    /// <summary>
    /// The id of the last match this game was matched into, the same in every game of it: drawn by whoever started the match (the
    /// queue lobby's owner, the room's owner) and written into the lobby's state with the start. Null when the start held no
    /// readable id. For our API (CLOUD.md), and for the draw between Battle Royale teams that end level (BattleRoyaleEndModule).
    /// </summary>
    public static Guid? MatchGuid { get; private set; }

    /// <summary>
    /// The Steam lobby the last match this game was matched into started from: the queue's lobby, or the room's.
    /// </summary>
    public static ulong MatchLobbyId { get; private set; }

    /// <summary>
    /// The mode of the match this game departed for, None outside of one.
    /// </summary>
    public static MatchMode MatchedMode =>
        step is not (Step.Departing or Step.InMatch) ? MatchMode.None
        : queue switch
        {
            Queue.BattleRoyale => MatchMode.BattleRoyale,
            Queue.FreeForAll => MatchMode.FreeForAll,
            _ => MatchMode.Arena,
        };

    /// <summary>
    /// The teams of the match this game is in, null when there are none. Fixed from the start to the Roundtable, also when the room
    /// closes meanwhile.
    /// </summary>
    internal static RoomTeams? Teams => InMatch ? teams : null;

    /// <summary>
    /// Console `changeteam`: other teams for the match this game is in. The next match brings its own.
    /// </summary>
    internal static void UpdateTeams(RoomTeams newTeams) => teams = newTeams;

    /// <summary>
    /// The match this game is in was started by a custom match room (false: by the queue).
    /// </summary>
    internal static bool FromRoom => fromRoom;

    /// <summary>
    /// How many players the match this game was matched into has, this one included.
    /// </summary>
    internal static int MatchedPlayerCount => rivals.Length + 1;

    /// <summary>
    /// Neither searching nor in a match: a custom match room can open.
    /// </summary>
    internal static bool IsIdle => step is Step.Off or Step.Idle;

    /// <summary>
    /// From the match found until the players are back at the Roundtable.
    /// </summary>
    internal static bool InMatch => step is Step.Matched or Step.Departing or Step.InMatch;

    /// <summary>
    /// The Steam ids of the match's other players, also while they load and are not seen; empty outside a match.
    /// </summary>
    internal static ulong[] OtherPlayers => InMatch ? rivals : [];

    internal static bool HasBots => Teams != null && Teams.Players.Any(BotIds.IsBot);

    /// <summary>
    /// This game's player is the only one in a match with bots: there is no other game to meet or to lose.
    /// </summary>
    internal static bool IsAloneWithBots => HasBots && rivals.Length == 0;

    /// <summary>
    /// The Steam id of the player whose game hosts the match, 0 outside a match.
    /// </summary>
    internal static ulong MatchHost => InMatch ? host : 0;

    internal static bool IsMatchHost => InMatch && host == ownId;

    /// <summary>
    /// A player of the match is not among the players seen here, but their game still says it is there: they are loading.
    /// </summary>
    internal static bool IsSomeoneLoading(List<Player> seen)
    {
        long now = Environment.TickCount64;
        return OtherPlayers.Any(id => seen.All(player => player.SteamId != id) && IsHeard(MessageBus.GetLastHeardMs(id), now));
    }

    internal static bool IsHeard(long? lastHeardMs, long now)
    {
        return lastHeardMs != null && now - lastHeardMs.Value < SilentPlayerMs;
    }

    /// <summary>
    /// What this game does in the matchmaking, for the heartbeat: the mode, the players per team (a room's match: its biggest team),
    /// and whether a match was found. Null when it neither searches nor has a match.
    /// </summary>
    internal static (MatchMode Mode, int TeamSize, bool Matched)? Activity
    {
        get
        {
            if (step is not (Step.Searching or Step.Matched or Step.Departing or Step.InMatch))
                return null;
            MatchMode mode = GetMatchMode(queue);
            int size = fromRoom && teams is not null ? Math.Max(1, teams.LargestTeam) : teamSize;
            return (mode, size, step != Step.Searching);
        }
    }

    /// <summary>
    /// The party this game searched with, null in a custom room's match.
    /// </summary>
    internal static (ulong Leader, int Size)? Party => GetMatchParty(fromRoom, partyLeader, partySize);

    /// <summary>
    /// The party a player came into the match with: alone, they are their own leader. A custom room makes its own teams, so its players
    /// have none.
    /// </summary>
    internal static (ulong Leader, int Size)? GetMatchParty(bool isFromRoom, ulong leader, int size)
    {
        if (isFromRoom || leader == 0)
        {
            return null;
        }
        return (leader, size);
    }

    static bool unavailable; // Steam's matchmaking is not there: Commence stays vanilla for this run
    static ulong ownId;
    static Queue queue; // the card this search came from
    static int teamSize = 1; // 1 Solo, 2 Duo, 3 Trio
    static int need = 2; // players per match of this search

    // The own ticket. Alone: the own id and 1. In a Seamless Co-op party: its host's id and its size, and its lobby.
    static ulong partyLeader;
    static int partySize = 1;
    static ulong partyLobby;
    static bool keepsParty; // the match's host is the own party's host: the party stays together after the match
    static string publishedQueue = ""; // what the party's host last published on the party's lobby
    static string declinedQueue = ""; // a member stopped following this search of its host
    static long lastPartyCheckMs;
    static long lastFollowMs;
    static ulong ignoredLobby; // a queue lobby that sent this party away
    static ulong ticketLobby; // the queue lobby the ticket was written on
    static string lastFit = "", lastBounce = "";
    static string lastStartAt = ""; // the Free-for-All start time last told to the player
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
    static long nextSearchMessageAt;
    static long clearSearchMessageAt;
    static uint searchMessageFlag = GameFlags.Matchmaking.Searching; // the message flag set last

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
    static long togetherSinceMs; // since when everybody is in the game's lobby at the Roundtable (0 = not yet)
    static bool ownReady, gatheredTold, missingTold;
    static long sessionLostSinceMs; // in the match, since when the session looks lost (0 = it does not)
    static bool sessionLost; // the match ended for a lost session: the player is on the way back to the Roundtable
    private static long returnAskedAtMs; // when that way back was last asked for
    static bool matchEnded; // the match was over for this player before they left it: the way back is no lost session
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

    public static void Update(GameSnapshot snapshot)
    {
        Player? local = snapshot.Local;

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

        NumberOfPlayersService.UpdateVisit(isLoaded: local is not null);
        if (local is not null)
        {
            CommenceService.UpdateCommencePresses();
            NumberOfPlayersService.UpdateMenuTexts();
            LogLobbyState(snapshot);
            TellGameEvents();
        }

        switch (CommenceService.TakeRequest())
        {
            case CommenceService.Request.StartSearch:
                AskArenaLoadout(local, Queue.Arena, CommenceService.RequestedTeamSize);
                break;
            case CommenceService.Request.StartBattleRoyaleSearch:
                StartSearch(local, Queue.BattleRoyale, CommenceService.RequestedTeamSize);
                break;
            case CommenceService.Request.StartFreeForAllSearch:
                AskArenaLoadout(local, Queue.FreeForAll, 1);
                break;
            case CommenceService.Request.StopSearch:
                StopByPlayer();
                break;
        }
        UpdateArenaLoadoutChoice(local);
        if (consoleSearch is { } console)
        {
            consoleSearch = null;
            if (step == Step.Searching)
                StopByPlayer();
            else
                StartSearch(local, console.Item1, console.Item2);
        }

        long now = Environment.TickCount64;

        switch (step)
        {
            case Step.Idle:
                if (local is { IsPlayerAtRoundtable: true } && !CustomRoomModule.IsBusy)
                    FollowParty(now);
                break;
            case Step.Searching:
                if (local is not null && !local.IsPlayerAtRoundtable)
                {
                    StopSearch("left the Roundtable");
                    break;
                }
                Search(now);
                break;
            case Step.Matched:
                Match(snapshot, now);
                break;
            case Step.Departing:
                UpdateDeparture(snapshot, now);
                break;
            case Step.InMatch:
                // The character type reads 0 during a map load too (map id FFFFFFFF), so wait for the m10 map id.
                if (local is not { IsPlayerAtRoundtable: true })
                    WatchMatchSession(snapshot, now);
                else
                {
                    LeaveQueueLobby();
                    step = Step.Idle;
                    Log.Info("[MATCHMAKING] back at the Roundtable: the match is over, the queue is idle");
                    sessionLostSinceMs = 0;
                    if (sessionLost)
                    {
                        sessionLost = false;
                        ToastRepository.ShowToast(SessionLostNews);
                    }
                    if (!StaysInParty(fromRoom, keepsParty))
                        LeaveMatchLobby("back from a matchmade match (the others are not party members)");
                    else if (!fromRoom)
                        Log.Info("[MATCHMAKING] back with the own party: staying in its lobby");
                }
                break;
        }

        PublishPartyQueue();
        UpdateSearchMessage(now, step == Step.Searching && local is { IsPlayerAtRoundtable: true });

        CommenceService.AsksArenaLoadout = LoadoutModule.HasSavedLoadouts;
        CommenceService.CurrentPhase = step switch
        {
            Step.Searching => CommenceService.Phase.Searching,
            Step.Matched or Step.Departing or Step.InMatch => CommenceService.Phase.Matched,
            _ => CustomRoomModule.IsBusy ? CommenceService.Phase.InRoom : CommenceService.Phase.Idle,
        };
    }

    /// <summary>
    /// Back from a match, whether the players stay together at the Roundtable. A room's always do: they leave the party only with
    /// the room (CustomRoomModule). A queue's party stays only when its host was the match's host: the others in that lobby were
    /// strangers, and leave it.
    /// </summary>
    internal static bool StaysInParty(bool fromRoom, bool keepsParty)
    {
        return fromRoom || keepsParty;
    }

    static void UpdateSearchMessage(long now, bool show)
    {
        try
        {
            if (clearSearchMessageAt != 0 && (!show || now >= clearSearchMessageAt))
            {
                // The event normally clears the request. Expire any request the game did not pick up.
                EventFlagRepository.UpdateFlag(searchMessageFlag, false);
                clearSearchMessageAt = 0;
            }

            if (show && now >= nextSearchMessageAt)
            {
                // "Searching for players (n of m)" once in a queue lobby, the plain "Searching for players..." before that.
                int slot = queueLobby == 0 ? -1 : GameFlags.Matchmaking.SearchCountSlot(lastMemberCount, need);
                searchMessageFlag = slot < 0 ? GameFlags.Matchmaking.Searching : GameFlags.Matchmaking.SearchingCountFirst + (uint)slot;
                nextSearchMessageAt = now + SearchMessageEveryMs;
                EventFlagRepository.UpdateFlag(searchMessageFlag, true);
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
        if (EventFlagRepository.IsFlagOn(GameFlags.MatchMode.DirectBattleRoyale) != battleRoyale)
            EventFlagRepository.UpdateFlag(GameFlags.MatchMode.DirectBattleRoyale, battleRoyale);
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
        Log.Info($"[MATCHMAKING] ready (Steam id {ownId}, app {SteamService.AppId}, players per match: Battle Royale {GetNeed(Queue.BattleRoyale, 1, NeedOverride)}, " +
                 $"Arena Solo / Duo / Trio {GetNeed(Queue.Arena, 1, NeedOverride)} / {GetNeed(Queue.Arena, 2, NeedOverride)} / {GetNeed(Queue.Arena, 3, NeedOverride)})");
        return true;
    }

    private static void StartSearch(Player? local, Queue from, int size)
    {
        if (step != Step.Idle || CustomRoomModule.IsBusy)
            return;
        if (local is null || !local.IsPlayerAtRoundtable)
        {
            ToastRepository.ShowToast("Search only from the Roundtable");
            return;
        }
        if (!SeamlessIsLoaded)
        {
            Log.Error("[MATCHMAKING] Seamless Co-op (nrsc.dll) is not loaded: no search");
            ToastRepository.ShowToast("Matchmaking needs Seamless Co-op");
            return;
        }
        // A Free-for-All has no teams: a party of any size plays, its players as rivals.
        bool freeForAll = from == Queue.FreeForAll;
        size = freeForAll ? 1 : Math.Clamp(size, 1, 3);
        ulong lobby = 0;
        GameLobby? gameLobbyNow = GameLobbyRepository.GetGameLobby();
        bool held = gameLobbyNow?.IsHeld == true;
        int members = gameLobbyNow?.MemberCount ?? 0;
        if (held && members > 1)
        {
            lobby = CurrentPartyLobby(members);
            string? refusal = lobby == 0 ? "Leave your Seamless Co-op party to search"
                : GetPartyRefusal(SteamService.GetOwner(lobby) == ownId, members, size, freeForAll);
            if (refusal is not null)
            {
                ToastRepository.ShowToast(refusal);
                Log.Info($"[MATCHMAKING] not searching ({size} per team): the game's lobby holds {members} members (party lobby {lobby}, " +
                         $"its host {(lobby == 0 ? 0 : SteamService.GetOwner(lobby))})");
                return;
            }
        }
        else if (held)
            LeaveGameLobby("a lobby left over from an earlier match, alone in it");

        queue = from;
        teamSize = size;
        partyLeader = ownId;
        partySize = lobby == 0 ? 1 : members;
        partyLobby = lobby;
        need = freeForAll ? FreeForAllNeed(partySize) : GetNeed(from, size, NeedOverride);
        BeginSearch();
        ToastRepository.ShowToast(freeForAll && partySize >= FreeForAllMin ? $"{QueueName}: your party of {partySize} plays on its own, starting..."
            : partySize > 1 ? $"{QueueName}: your party of {partySize} is searching for players..."
            : queue != Queue.Arena || teamSize > 1 ? $"{QueueName}: searching for players..." : "Searching for an opponent...");
    }

    /// <summary>
    /// Why a party cannot search, null when it can: only its host searches, and nobody of the party stays out of the team. A
    /// Free-for-All has no teams, so it takes a party of any size.
    /// </summary>
    internal static string? GetPartyRefusal(bool isPartyHost, int players, int teamSize, bool freeForAll)
    {
        if (!isPartyHost)
        {
            return "Your party's host searches for the whole party";
        }
        if (players > teamSize && !freeForAll)
        {
            return $"Your party has {players} players: choose {(players == 2 ? "Duo" : "Trio")} in Number of Players";
        }
        return null;
    }

    static void BeginSearch()
    {
        fromRoom = false;
        teams = null;
        keepsParty = false;
        startTag = "";
        searchStartedAtMs = Environment.TickCount64;
        step = Step.Searching;
        lastSearchMs = lastFollowMs = 0;
        lastMemberCount = 0;
        nextSearchMessageAt = 0;
        ignoredLobby = ticketLobby = 0;
        lastFit = lastBounce = publishedQueue = lastStartAt = "";
        Log.Info($"[MATCHMAKING] searching ({QueueMode}, {need} players, party {partyLeader} of {partySize}, party lobby {partyLobby})");
        var activity = Activity;
        if (activity != null)
        {
            PlayerEventsModule.AddPlayerEvent(PlayerEventType.QueueStarted, activity.Value.Mode, activity.Value.TeamSize, partySize);
        }
    }

    static (Queue, int)? consoleSearch;
    /// <summary>
    /// Waiting for the loadout list: the expedition menu (and the Commence line over it) is still open. A moment after the press the
    /// mod closes the game's windows itself, as a dialogue's ForceCloseMenu does, so the list opens without the player backing out.
    /// While it still cannot open, the log says why every 3 seconds.
    /// </summary>
    static void UpdateLoadoutWindowsClosed()
    {
        const long CloseAfterMs = 400; // the Commence line opens over the menu right after the press: close both after it
        const long LogEveryMs = 3000;
        long now = Environment.TickCount64;
        if (!loadoutWindowsClosed && now - loadoutAskedAtMs >= CloseAfterMs)
        {
            loadoutWindowsClosed = true;
            Log.Info($"[MATCHMAKING] closing the game's windows for the Arena loadout list ({Menu.GetWindowState()})");
            GameThread.Enqueue(Menu.CloseGameWindows);
        }
        if (now - loadoutWaitLoggedMs >= LogEveryMs)
        {
            loadoutWaitLoggedMs = now;
            Log.Info($"[MATCHMAKING] the Arena loadout list waits for the game's windows ({Menu.GetWindowState()})");
        }
    }

    /// <summary>
    /// Tells the table's talk that the loadout list waits (ArenaChoiceWaiting): with it ON the talk ends once the expedition menu
    /// closes, instead of showing the table's menu again over the place the list needs.
    /// </summary>
    static void UpdateLoadoutWaitFlag(bool on)
    {
        if (loadoutWaitFlagOn == on)
        {
            return;
        }
        loadoutWaitFlagOn = on;
        EventFlagRepository.UpdateFlag(GameFlags.Loadout.ArenaChoiceWaiting, on);
    }

    static (Queue, int)? loadoutSearch; // Commence on an Arena card: the search that starts once the loadout is picked
    static Menu? loadoutMenu;
    static bool loadoutPicked;
    static long loadoutAskedAtMs;
    static bool loadoutWindowsClosed; // the expedition menu was closed for the list
    static long loadoutWaitLoggedMs;
    static bool loadoutWaitFlagOn = true; // turned OFF on the first tick: a flag left ON by an earlier run would end the table's talk

    /// <summary>
    /// Commence on the Arena or Free-for-All card: with saved loadouts, the search waits for the player to pick one (or the starting
    /// weapons) in our list, which opens once the expedition menu is closed. With none, it starts at once.
    /// </summary>
    static void AskArenaLoadout(Player? local, Queue from, int size)
    {
        if (!LoadoutModule.HasSavedLoadouts)
        {
            StartSearch(local, from, size);
            return;
        }
        loadoutMenu?.Close();
        loadoutMenu = null;
        loadoutPicked = false;
        loadoutAskedAtMs = loadoutWaitLoggedMs = Environment.TickCount64;
        loadoutWindowsClosed = false;
        loadoutSearch = (from, size);
        UpdateLoadoutWaitFlag(true);
        Log.Info($"[MATCHMAKING] Commence ({from}, {size} per team): the search waits for the Arena loadout choice");
    }

    /// <summary>
    /// Main loop: opens the loadout list as soon as no window of the game is open, and starts the search once a row is picked.
    /// Backing out, leaving the Roundtable or a room starting drops the search.
    /// </summary>
    static void UpdateArenaLoadoutChoice(Player? local)
    {
        if (loadoutSearch == null)
        {
            UpdateLoadoutWaitFlag(false);
            return;
        }
        (Queue, int) search = loadoutSearch.Value;
        if (loadoutPicked)
        {
            loadoutSearch = null;
            loadoutMenu = null;
            StartSearch(local, search.Item1, search.Item2);
            return;
        }
        if (local == null || !local.IsPlayerAtRoundtable || step != Step.Idle || CustomRoomModule.IsBusy)
        {
            loadoutMenu?.Close();
            loadoutMenu = null;
            loadoutSearch = null;
            Log.Info("[MATCHMAKING] the Arena loadout choice was dropped (left the Roundtable, or another search or room)");
            return;
        }
        if (loadoutMenu != null)
        {
            return;
        }
        if (!Menu.CanOpenNow)
        {
            UpdateLoadoutWindowsClosed();
            return;
        }
        Log.Info($"[MATCHMAKING] the Arena loadout list opens ({Environment.TickCount64 - loadoutAskedAtMs} ms after Commence)");
        loadoutMenu = LoadoutModule.GetArenaLoadoutMenu(() => loadoutPicked = true, () =>
        {
            loadoutMenu = null;
            loadoutSearch = null;
            Log.Info("[MATCHMAKING] the Arena loadout choice was cancelled: no search");
            ToastRepository.ShowToast("Search not started");
        });
        loadoutMenu.Open();
    }

    /// <summary>
    /// Console mm_search: what Commence does on a card ("arena", "br" or "ffa": search, or stop a search), for when Commence cannot
    /// be used.
    /// </summary>
    internal static void SearchFromConsole(string card, int size) => consoleSearch = (card switch
    {
        "br" => Queue.BattleRoyale,
        "ffa" => Queue.FreeForAll,
        _ => Queue.Arena,
    }, size);

    /// <summary>
    /// Commence pressed while searching: a party member stops following until its host searches again.
    /// </summary>
    static void StopByPlayer()
    {
        if (step != Step.Searching)
            return;
        if (partyLeader != ownId)
            declinedQueue = SearchOf(publishedQueueOfLeader);
        StopSearch("Commence pressed again");
        ToastRepository.ShowToast("Stopped searching");
    }

    // ---- Party ----
    // The party's host publishes its search on the party's own Seamless Co-op lobby; the others follow it into the queue lobby.

    /// <summary>
    /// The Seamless Co-op lobby this game is in with `members` players (a party), 0 when it is not known.
    /// </summary>
    static ulong CurrentPartyLobby(int members)
    {
        for (int index = enteredLobbies.Count - 1; index >= 0; index--)
        {
            ulong lobby = enteredLobbies[index];
            if (lobby == queueLobby || SteamService.GetData(lobby, SeamlessLobbyKey) == "" || SteamService.GetData(lobby, "inviteParam") == "")
                continue;
            List<ulong> inside = SteamService.GetMembers(lobby);
            if (inside.Contains(ownId) && inside.Count == members)
                return lobby;
        }
        return 0;
    }

    /// <summary>
    /// The newest Seamless Co-op lobby this game is still in, read from Steam, with its member count; (0, 1) when it is in none.
    /// Steam, not the game's lobby object: only the party's host sees that object as held, a member who joined it does not.
    /// </summary>
    static (ulong Lobby, int Members) SeamlessParty()
    {
        // A room's next match forgets the lobbies entered before it, but goes on in the last one's party (gameLobby).
        foreach (ulong lobby in Enumerable.Reverse(enteredLobbies).Append(gameLobby).Distinct())
        {
            if (lobby == 0 || lobby == queueLobby || SteamService.GetData(lobby, SeamlessLobbyKey) == "" || SteamService.GetData(lobby, "inviteParam") == "")
                continue;
            List<ulong> inside = SteamService.GetMembers(lobby);
            if (inside.Contains(ownId))
                return (lobby, inside.Count);
        }
        return (0, 1);
    }

    /// <summary>
    /// The party's host: what it publishes while its party searches or meets for a match, "" otherwise.
    /// </summary>
    static void PublishPartyQueue()
    {
        if (partyLobby == 0 || partyLeader != ownId)
            return;
        string value = !fromRoom && step is Step.Searching or Step.Matched or Step.Departing
            ? GetPartyQueueText(queueLobby, queue, teamSize, need) : "";
        if (value == publishedQueue)
            return;
        SteamService.SetMemberData(partyLobby, KeyPartyQueue, value);
        publishedQueue = value;
        Log.Info($"[MATCHMAKING] party host: published \"{value}\" on the party's lobby {partyLobby}");
        if (value == "" && step == Step.Idle && !keepsParty)
            partyLobby = 0;
    }

    static string publishedQueueOfLeader = "";

    /// <summary>
    /// The published value without its queue lobby: the same search of the host while it moves between queue lobbies.
    /// </summary>
    internal static string SearchOf(string published) => published.IndexOf(';') is var at and >= 0 ? published[(at + 1)..] : "";

    /// <summary>
    /// What the party's host published: its queue lobby (0 while it looks for one), queue, team size and players per match.
    /// Null when it does not search.
    /// </summary>
    static (ulong Lobby, Queue Queue, int TeamSize, int Need)? ReadLeaderQueue()
    {
        string value = SteamService.GetMemberData(partyLobby, partyLeader, KeyPartyQueue);
        publishedQueueOfLeader = value;
        return ReadPartyQueueText(value);
    }

    /// <summary>
    /// What the party's host publishes: "queue lobby;queue;team size;need".
    /// </summary>
    internal static string GetPartyQueueText(ulong lobby, Queue queue, int teamSize, int need)
    {
        return $"{lobby};{(int)queue};{teamSize};{need}";
    }

    /// <summary>
    /// What GetPartyQueueText wrote, null when the text is not a search.
    /// </summary>
    internal static (ulong Lobby, Queue Queue, int TeamSize, int Need)? ReadPartyQueueText(string text)
    {
        string[] parts = text.Split(';');
        if (parts.Length != 4 || !ulong.TryParse(parts[0], out ulong lobby) || !int.TryParse(parts[1], out int number) ||
            !int.TryParse(parts[2], out int size) || !int.TryParse(parts[3], out int players) || size < 1 || size > 3)
        {
            return null;
        }
        return (lobby, Enum.IsDefined((Queue)number) ? (Queue)number : Queue.Arena, size, players);
    }

    /// <summary>
    /// Idle in a party whose host is someone else: when the host searches, this game searches with it.
    /// </summary>
    static void FollowParty(long now)
    {
        if (now - lastPartyCheckMs < 1000)
            return;
        lastPartyCheckMs = now;
        CommenceService.PartyMember = false;
        (ulong lobby, int members) = SeamlessParty();
        CommenceService.PartySize = members;
        if (members < 2)
            return;
        ulong leader = SteamService.GetOwner(lobby);
        if (leader == 0 || leader == ownId)
            return;
        CommenceService.PartyMember = true;

        partyLobby = lobby;
        partyLeader = leader;
        (ulong Lobby, Queue Queue, int TeamSize, int Need)? published = ReadLeaderQueue();
        if (published is null)
            declinedQueue = ""; // the host stopped: its next search is followed again
        if (published is not { } search || SearchOf(publishedQueueOfLeader) == declinedQueue)
        {
            partyLobby = 0;
            partyLeader = 0;
            return;
        }
        queue = search.Queue;
        teamSize = search.TeamSize;
        need = search.Need;
        partySize = members;
        BeginSearch();
        ToastRepository.ShowToast($"{QueueName}: your party's host is searching for players...");
    }

    /// <summary>
    /// A party member while searching: goes where its host's search is. False when the host stopped searching.
    /// </summary>
    static bool FollowLeader(long now)
    {
        if (ReadLeaderQueue() is not { } search)
            return false;
        if (queueLobby != 0 && search.Lobby != 0 && search.Lobby != queueLobby)
        {
            Log.Info($"[MATCHMAKING] the party's host moved to the queue lobby {search.Lobby}");
            LeaveQueueLobby();
        }
        if (queueLobby == 0 && pendingCall == 0 && search.Lobby != 0 && search.Lobby != ignoredLobby && now - lastFollowMs >= SearchEveryMs)
        {
            lastFollowMs = now;
            Join(search.Lobby, "following the party's host");
        }
        return true;
    }

    /// <summary>
    /// Never online without Seamless Co-op: the game's own servers (and their anti-cheat) are never used with mods.
    /// </summary>
    internal static bool SeamlessIsLoaded => GetModuleHandleW("nrsc.dll") != 0;

    /// <summary>
    /// The custom match room `room` starts a match of `mode`. Every game of the room calls it with the same `tag`, new for each start.
    /// </summary>
    internal static void StartFromRoom(ulong room, ulong hostId, RoomTeams matchTeams, MatchMode mode, string tag, Guid? matchGuid)
    {
        if (!IsIdle)
        {
            Log.Error($"[MATCHMAKING] the room cannot start a match now (step {step})");
            return;
        }
        queue = GetQueue(mode);
        teamSize = 1; // the room's teams are its own: no queue split in the names
        keepsParty = false;
        fromRoom = true;
        startTag = tag;
        teams = RoomTeams.Parse(matchTeams.ToString()); // a copy: the room goes on changing its own after the match
        queueLobby = room;
        // The party of the room's last match goes on, unless somebody in it is not in this one: leaving a party shows everybody
        // in it "Team disbanded".
        ulong kept = hostId == ownId ? KeptParty(room, [.. matchTeams.Players]) : 0;
        // A lobby of the game left from before would be taken for this match's.
        enteredLobbies.Clear();
        if (kept == 0 && GameLobbyRepository.GetGameLobby()?.IsHeld == true)
            LeaveGameLobby("left over from before this room's match");
        EnterMatched(hostId, [.. matchTeams.Players], Environment.TickCount64, matchGuid);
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
        GameLobby? gameLobbyNow = GameLobbyRepository.GetGameLobby();
        bool held = gameLobbyNow?.IsHeld == true;
        int members = gameLobbyNow?.MemberCount ?? 0;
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
        if (step == Step.Searching)
        {
            PlayerEventsModule.AddPlayerEvent(PlayerEventType.QueueStopped, waitSeconds: WaitedSeconds());
        }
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
        bool follower = partyLeader != ownId;
        if (follower && !FollowLeader(now))
        {
            StopSearch("the party's host stopped searching");
            ToastRepository.ShowToast("Your party's host stopped searching");
            return;
        }

        if (pendingCall != 0)
        {
            PollCall(now);
            return;
        }

        if (queueLobby == 0)
        {
            if (!follower && now - lastSearchMs >= SearchEveryMs)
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
            Log.Info($"[MATCHMAKING] queue lobby {queueLobby}: {members.Count}/{need} ({string.Join(", ", members)})");
        }
        if (ticketLobby != queueLobby)
        {
            ticketLobby = queueLobby;
            SteamService.SetMemberData(queueLobby, KeyParty, partyLeader.ToString());
            SteamService.SetMemberData(queueLobby, KeySize, partySize.ToString());
        }

        string state = SteamService.GetData(queueLobby, KeyState);
        if (IsStartState(state, out Guid? matchGuid))
        {
            if (matchGuid == null)
            {
                Log.Info($"[MATCHMAKING] the queue lobby's start holds no match id ({state}): this match is not sent to our API");
            }
            ulong.TryParse(SteamService.GetData(queueLobby, KeyHost), out ulong hostId);
            string roster = SteamService.GetData(queueLobby, KeyRoster);
            // A Free-for-All starts with whoever is there: a party that came in as the owner closed the lobby is not in the match.
            if (!RoomTeams.Parse(roster).Has(ownId))
            {
                Log.Info($"[MATCHMAKING] the queue lobby {queueLobby} started its match without this player (roster {roster}): searching again");
                ignoredLobby = queueLobby;
                LeaveQueueLobby();
                lastSearchMs = 0;
                return;
            }
            if (teamSize > 1 || queue == Queue.FreeForAll)
                teams = RoomTeams.Parse(roster);
            EnterMatched(hostId, teams is null ? members : [.. teams.Players], now, matchGuid);
            return;
        }
        if (queue == Queue.FreeForAll)
            TellStartTime(members.Count);
        if (RoomTeams.ParseIds(SteamService.GetData(queueLobby, KeyBounce)).Contains(partyLeader))
        {
            Log.Info($"[MATCHMAKING] the queue lobby {queueLobby} cannot fit this party with the others: searching again");
            ignoredLobby = queueLobby;
            LeaveQueueLobby();
            lastSearchMs = 0;
            return;
        }

        if (SteamService.GetOwner(queueLobby) == ownId)
            OwnQueue(members, now);
        else if (!follower && members.All(member => TicketOf(member).Party == partyLeader) && now - lastSearchMs >= SearchEveryMs)
            RequestSearch(now); // only this party here: a lower lobby means two were made at once, and this one moves there
    }

    /// <summary>
    /// The queue lobby's state that starts the match, with the match's id.
    /// </summary>
    internal static string GetStartState(Guid matchGuid)
    {
        return $"{Go}:{matchGuid}";
    }

    /// <summary>
    /// The match starts. Without a readable match id (null) it still plays: only our API goes without it.
    /// </summary>
    internal static bool IsStartState(string state, out Guid? matchGuid)
    {
        matchGuid = null;
        if (!state.StartsWith(Go + ":", StringComparison.Ordinal))
        {
            return false;
        }
        if (Guid.TryParse(state.Substring(Go.Length + 1), out Guid parsed))
        {
            matchGuid = parsed;
        }
        return true;
    }

    static QueueTicket TicketOf(ulong member) => new(
        ulong.TryParse(SteamService.GetMemberData(queueLobby, member, KeyParty), out ulong party) ? party : 0,
        int.TryParse(SteamService.GetMemberData(queueLobby, member, KeySize), out int size) ? size : 0);

    /// <summary>
    /// The queue lobby's owner: sends away a party that does not fit, says how big a party can still come, and starts the match
    /// once every party is complete and the lobby is full.
    /// </summary>
    static void OwnQueue(List<ulong> members, long now)
    {
        var tickets = new Dictionary<ulong, QueueTicket>();
        var players = new List<(ulong Player, ulong Party)>();
        var playerTickets = new List<QueueTicket>();
        foreach (ulong member in members)
        {
            QueueTicket ticket = TicketOf(member);
            playerTickets.Add(ticket);
            if (ticket.Party == 0 || ticket.Size < 1)
            {
                continue; // its ticket is not there yet
            }
            tickets[ticket.Party] = ticket;
            players.Add((member, ticket.Party));
        }
        bool complete = QueuePacking.IsComplete(playerTickets);

        bool freeForAll = queue == Queue.FreeForAll;
        List<ulong> bounced = freeForAll ? QueuePacking.FreeForAllBounce(tickets.Values, need, partyLeader)
            : QueuePacking.Bounce(tickets.Values, teamSize, need, partyLeader);
        string bounce = string.Join(",", bounced);
        if (bounce != lastBounce && SteamService.SetData(queueLobby, KeyBounce, bounce))
        {
            lastBounce = bounce;
            if (bounce != "")
                Log.Info($"[MATCHMAKING] owner: the parties {bounce} do not fit with the others: sent away");
        }
        if (bounced.Count > 0)
            return;

        string fit = (freeForAll ? QueuePacking.FreeForAllFit(tickets.Values, need) : QueuePacking.Fit(tickets.Values, teamSize, need)).ToString();
        if (fit != lastFit && SteamService.SetData(queueLobby, KeyFit, fit))
            lastFit = fit;

        if (freeForAll)
        {
            if (!FreeForAllStarts(complete, players.Count))
                return;
            teams = QueuePacking.FreeForAllTeams(players.Select(entry => entry.Player));
        }
        else
        {
            if (!complete || players.Count < need)
                return;
            int teamCount = QueuePacking.TeamsFor(need, teamSize);
            if (QueuePacking.Pack(tickets.Values, teamSize, teamCount) is not { } packed)
                return;
            teams = teamSize > 1 ? QueuePacking.ToTeams(packed, teamCount, players) : null;
        }

        ulong hostId = QueuePacking.GetHost(tickets.Values, ownId);
        SteamService.SetJoinable(queueLobby, false);
        SteamService.SetData(queueLobby, KeyHost, hostId.ToString());
        SteamService.SetData(queueLobby, KeyRoster, teams?.ToString() ?? string.Join(",", members));
        // The match id goes in the same value as the start, so no game ever sees the start without it.
        Guid matchGuid = Guid.NewGuid();
        SteamService.SetData(queueLobby, KeyState, GetStartState(matchGuid));
        Log.Info($"[MATCHMAKING] owner: the match is on, host {hostId}, roster {teams?.ToString() ?? string.Join(",", members)}");
        EnterMatched(hostId, teams is null ? members : [.. teams.Players], now, matchGuid);
    }

    /// <summary>
    /// The queue lobby's owner in a Free-for-All: at once with `need` players; from FreeForAllMin a start time FreeForAllFillWaitMs
    /// ahead goes into the lobby (kept by an owner who takes over), and at that time the match starts with whoever is there.
    /// Under FreeForAllMin the start time is taken back.
    /// </summary>
    static bool FreeForAllStarts(bool complete, int players)
    {
        string written = SteamService.GetData(queueLobby, KeyStartAt);
        long nowUtc = SteamClockService.GetTime().ToUnixTimeMilliseconds();
        long? writtenStart = long.TryParse(written, out long parsed) ? parsed : null;
        long? startAt = GetFreeForAllStart(players, writtenStart, nowUtc);
        if (startAt == null)
        {
            if (written != "" && SteamService.SetData(queueLobby, KeyStartAt, ""))
                Log.Info($"[MATCHMAKING] owner: only {players} player(s) now: no start time");
            return false;
        }
        if (writtenStart == null)
        {
            if (SteamService.SetData(queueLobby, KeyStartAt, startAt.Value.ToString()))
                Log.Info($"[MATCHMAKING] owner: {players} players: the match starts in {FreeForAllFillWaitMs / 1000} s with whoever is there, at once with {need}");
        }
        return IsFreeForAllReady(complete, players, need, startAt.Value, nowUtc);
    }

    /// <summary>
    /// When a Free-for-All starts with whoever is there (Unix ms): the time already told to the players, else FreeForAllFillWaitMs
    /// from now. Null with fewer than FreeForAllMin players.
    /// </summary>
    internal static long? GetFreeForAllStart(int players, long? startAt, long nowUtc)
    {
        if (players < FreeForAllMin)
        {
            return null;
        }
        return startAt ?? nowUtc + FreeForAllFillWaitMs;
    }

    /// <summary>
    /// A Free-for-All starts now: every party is complete, and the match is full or its start time has come.
    /// </summary>
    internal static bool IsFreeForAllReady(bool isComplete, int players, int need, long startAt, long nowUtc)
    {
        return isComplete && (players >= need || nowUtc >= startAt);
    }

    /// <summary>
    /// Every game in a Free-for-All queue: tells the player when the start time appears or is taken back.
    /// </summary>
    static void TellStartTime(int players)
    {
        string startAt = SteamService.GetData(queueLobby, KeyStartAt);
        if (startAt == lastStartAt)
            return;
        bool hadOne = lastStartAt != "";
        lastStartAt = startAt;
        if (long.TryParse(startAt, out long at))
        {
            long seconds = Math.Max(0, (at - SteamClockService.GetTime().ToUnixTimeMilliseconds() + 999) / 1000);
            ToastRepository.ShowToast($"{QueueName}: {players} players, starting in {seconds} s (at once with {need})");
        }
        else if (hadOne)
            ToastRepository.ShowToast($"{QueueName}: fewer than {FreeForAllMin} players, waiting for more");
    }

    static void RequestSearch(long now)
    {
        lastSearchMs = now;
        pendingKind = Call.Search;
        pendingCall = SteamService.RequestLobbyList([(KeyTag, "1"), (KeyProto, Proto), (KeyMode, QueueMode), (KeyNeed, need.ToString())], freeSlots: partySize);
    }

    /// <summary>
    /// A searched lobby this party can go into: not the one it is in or was sent away from, and with room for the whole party.
    /// </summary>
    static bool CanJoin(ulong lobby) =>
        lobby != 0 && lobby != queueLobby && lobby != ignoredLobby && HasPlaceForParty(SteamService.GetData(lobby, KeyFit), teamSize, partySize);

    /// <summary>
    /// The whole party still fits in a queue lobby. `fit`: the largest party it takes, as its owner wrote it; not written yet = a
    /// whole team.
    /// </summary>
    internal static bool HasPlaceForParty(string fit, int teamSize, int partySize)
    {
        int largest = int.TryParse(fit, out int written) ? written : teamSize;
        return largest >= partySize;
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
                    if (CanJoin(lobby) && (lowest == 0 || lobby < lowest))
                        lowest = lobby;
                }

                if (queueLobby == 0)
                {
                    if (lowest != 0)
                        Join(lowest, $"found {count} lobby(ies)");
                    else
                    {
                        pendingKind = Call.Create;
                        pendingCall = SteamService.CreateLobby(SteamService.LobbyTypeInvisible, need);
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
                SteamService.SetData(queueLobby, KeyNeed, need.ToString());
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

    /// <summary>
    /// Seconds since the search started.
    /// </summary>
    static int WaitedSeconds() => (int)((Environment.TickCount64 - searchStartedAtMs) / 1000);

    static void Join(ulong lobby, string why)
    {
        joinTarget = lobby;
        pendingKind = Call.Join;
        pendingCall = SteamService.JoinLobby(lobby);
        Log.Info($"[MATCHMAKING] joining the queue lobby {lobby} ({why})");
    }

    static void EnterMatched(ulong hostId, List<ulong> members, long now, Guid? matchGuid)
    {
        if (!fromRoom && step == Step.Searching)
        {
            var activity = Activity;
            if (activity != null)
            {
                PlayerEventsModule.AddPlayerEvent(PlayerEventType.QueueMatched, activity.Value.Mode, activity.Value.TeamSize, waitSeconds: WaitedSeconds());
            }
        }
        step = Step.Matched;
        host = hostId;
        MatchGuid = matchGuid;
        MatchLobbyId = queueLobby;
        rivals = [.. members.Where(id => id != ownId && !BotIds.IsBot(id))];
        matchedAtMs = meetingSinceMs = now;
        gatheredTold = missingTold = forced = false;
        ForgetParty();
        ownReady = !fromRoom || IsAloneWithBots; // nobody to wait for
        sharedReady = "";
        othersReady.Clear();
        if (!fromRoom)
        {
            // The match's host keeps its party's lobby for the match; every other party leaves its own to join it.
            keepsParty = partyLobby != 0 && IsHostsParty(partySize, partyLeader, hostId);
            if (partyLobby != 0 && !keepsParty)
            {
                LeaveGameLobby("the party joins the match's host");
                partyLobby = 0;
            }
        }
        Log.Info($"[MATCHMAKING] MATCH READY: {QueueName}, host {host} ({(host == ownId ? "this game" : "another")}), others {string.Join(", ", rivals)}, match id {(MatchGuid != null ? MatchGuid.ToString() : "none")}");
        ToastRepository.ShowToast(IsAloneWithBots ? "Starting the match with bots..."
            : fromRoom ? "Meeting at the owner's Roundtable..."
            : queue != Queue.Arena || rivals.Length > 1 ? "Players found! Starting the match..." : "Opponent found! Starting the match...");
    }

    /// <summary>
    /// The party stays together for the match: it is the host's. A player alone has no party to keep.
    /// </summary>
    internal static bool IsHostsParty(int partySize, ulong partyLeader, ulong matchHost)
    {
        return partySize > 1 && partyLeader == matchHost;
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

    static void Match(GameSnapshot snapshot, long now)
    {
        List<Player> players = snapshot.Players;
        Player? local = snapshot.Local;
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
                         now - partyLeftAtMs >= PartyPauseMs && GameLobbyRepository.GetGameLobby()?.IsHeld != true)
                {
                    lobbyJobTries++;
                    lastLobbyJobMs = now;
                    Log.Info($"[MATCHMAKING] host: asking the game for its lobby (try {lobbyJobTries})");
                    StartGameLobby();
                }
            }

            // In the host's own member data: only the queue lobby's owner may write the lobby's data, and with a party the match's
            // host is often someone else (the owner is whoever made the queue lobby first, the host is the largest party's host).
            if (gameLobby != 0 && !gameLobbyPublished && queueLobby != 0)
            {
                SteamService.SetMemberData(queueLobby, KeyGameLobby, startTag + gameLobby);
                gameLobbyPublished = true;
                Log.Info($"[MATCHMAKING] host: the game's lobby is {gameLobby}, published for the opponent");
            }
        }
        else
        {
            ulong.TryParse(Tagged(SteamService.GetMemberData(queueLobby, host, KeyGameLobby)), out ulong published);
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
        // Not the others' characters at the Roundtable either: the game's ready counts the session, and six games on one PC load
        // the characters slowly, some not within a minute (2026-12-15: the host saw 3 of 6, the game's Preparing list had all 6).
        bool together = queueLobby != 0 && local is { IsPlayerAtRoundtable: true } && allInLobby &&
                        members.Count == rivals.Length + 1 && (!isHost || (GameLobbyRepository.GetGameLobby()?.MemberCount ?? 0) > rivals.Length);

        if (gameLobby != 0)
        {
            string joinState = $"lobby={gameLobby} steamMembers=[{string.Join(", ", members)}] role={snapshot.Role} othersLoaded={othersLoaded} together={together}";
            if (joinState != lastJoinSnapshot)
            {
                lastJoinSnapshot = joinState;
                Log.Info($"[MATCHMAKING] meeting at the Roundtable: {joinState}");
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
                    ToastRepository.ShowToast("Everyone is here: press Ready at the table");
            }
        }
        else if (fromRoom && !IsAloneWithBots && !missingTold && now - meetingSinceMs >= TellWhoIsMissingMs)
        {
            missingTold = true;
            ToastRepository.ShowToast($"Waiting for {WhoIsMissing()} to arrive");
        }

        if (allHere || !allInLobby)
            apartSinceMs = 0;
        else if (apartSinceMs == 0)
            apartSinceMs = now;
        else if (isHost && fromRoom && now - apartSinceMs >= RemakePartyAfterMs)
        {
            Log.Info($"[MATCHMAKING] everybody is in the game's lobby but {WhoIsMissing()} did not say \"here\": a new party");
            ToastRepository.ShowToast($"{WhoIsMissing()} could not connect: trying again");
            SteamService.SetMemberData(queueLobby, KeyGameLobby, startTag + "0");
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
                ToastRepository.ShowToast($"Starting {QueueName}");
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
        {
            ulong[] unseen = [.. rivals.Where(rival => players.All(p => p.IsLocalPlayer || p.SteamId != rival))];
            MissMatch($"the players did not meet at the Roundtable in {GiveUpAfterMs / 1000} s: this game sees " +
                      $"{rivals.Length - unseen.Length} of {rivals.Length} other player(s), not [{string.Join(", ", unseen)}], " +
                      $"Steam lobby members [{string.Join(", ", members)}]",
                      "Match failed: not every player could join. Press Find to search again");
        }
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
        ToastRepository.ShowToast(!ownReady ? "You are not ready"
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
            ShareStart(Cancel);
        MissMatch("cancelled by this player", host == ownId ? "You cancelled the match" : "You left the match");
        return null;
    }

    static void ShareReady(long now)
    {
        string state = GetReadyState(Gathered(now), ownReady);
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
                ToastRepository.ShowToast($"{CustomRoomModule.NameOf(rival)} is ready ({othersReady.Count + (sharedReady == Go ? 1 : 0)}/{rivals.Length + 1})");
        }
    }

    /// <summary>
    /// What this game tells the others: nothing until it sees everybody, Here until its player is ready, then Go.
    /// </summary>
    internal static string GetReadyState(bool seesEverybody, bool isReady)
    {
        if (!seesEverybody)
        {
            return "";
        }
        return isReady ? Go : Here;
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
            return StartOf(host) is (Go or Cancel) and var signal ? signal : null;

        if (!CanStart(AllHere(now), forced, ownReady, rivals.Select(ReadyOf)))
            return null;
        ShareStart(Go);
        return Go;
    }

    /// <summary>
    /// The host starts the match: everybody is here, and all are ready or the owner of the room forced the start.
    /// `others`: what the other games say (GetReadyState).
    /// </summary>
    internal static bool CanStart(bool isEverybodyHere, bool isForced, bool isReady, IEnumerable<string> others)
    {
        return isEverybodyHere && (isForced || (isReady && others.All(state => state == Go)));
    }

    /// <summary>
    /// The host's start goes into its own member data: only the queue lobby's owner can write the lobby's data, and the host of a
    /// party that joined someone else's queue lobby is not the owner (2026-12-18: Arena Duo, the other three games never saw the
    /// start). The lobby's data is written too, for the owner: a room's guests still see a Cancel after the host left the room.
    /// </summary>
    private static void ShareStart(string signal)
    {
        SteamService.SetMemberData(queueLobby, KeyArenaStart, startTag + signal);
        SteamService.SetData(queueLobby, KeyArenaStart, startTag + signal);
    }

    /// <summary>
    /// The host's start without its tag: from its member data, or from the lobby's data when the host owns the lobby.
    /// </summary>
    private static string StartOf(ulong player) =>
        Tagged(SteamService.GetMemberData(queueLobby, player, KeyArenaStart)) is { Length: > 0 } signal
            ? signal
            : Tagged(SteamService.GetData(queueLobby, KeyArenaStart));

    /// <summary>
    /// A value of this start without its tag, "" when it is from another one.
    /// </summary>
    static string Tagged(string value) => GetValueOfStart(value, startTag);

    internal static string GetValueOfStart(string value, string tag)
    {
        return value.StartsWith(tag, StringComparison.Ordinal) ? value[tag.Length..] : "";
    }

    // Both clients ready their own player through the native party flow. ArenaModule warps the party only after the
    // expedition load: the game's own departure, character select included (commit e19afb3).
    static void UpdateDeparture(GameSnapshot snapshot, long now)
    {
        Player? local = snapshot.Local;
        string name = QueueName;
        if (IsExpeditionLoaded(local, snapshot.Role, IsAloneWithBots))
        {
            step = Step.InMatch;
            matchEnded = false;
            sessionLost = false; // still on when the player quit to the main menu after the last match's lost session
            sessionLostSinceMs = 0;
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

        // Not the others' characters: six games on one PC each loaded only 5 of the 6 at the Roundtable (2026-12-15), and the
        // game's own ready counts the session. The host's game lobby already held everybody when the start was decided.
        if (readyAttempts >= ReadyAttempts || now < nextReadyAt || local is not { IsPlayerAtRoundtable: true })
            return;

        nextReadyAt = now + ReadyRetryMs;
        readyAttempts++;
        bool isHost = ownId == host;
        int cardRow = QueueCardRow;
        GameThread.Enqueue(() =>
        {
            try
            {
                GameSnapshot current = GameSnapshotRepository.GetGameSnapshot();
                if (current.Local is not { IsPlayerAtRoundtable: true })
                    return;

                // Both Arena paths depart on the Arena card's row (e19afb3 and 400ad0e did): its expedition gets the Arena rules.
                bool sent = (!isHost || GameLobbyRepository.SendExpeditionSettings(cardRow)) && GameLobbyRepository.MarkReady();
                if (sent)
                    Log.Info($"[MATCHMAKING] {name} native ready sent");
                else
                    Log.Error($"[MATCHMAKING] {name} native ready failed (the line above says why)");
            }
            catch (Exception error)
            {
                Log.Error($"[MATCHMAKING] {name} native ready failed: {error.Message}");
            }
        });
    }

    /// <summary>
    /// The player stands in the expedition, in a session with the others. A player alone with bots needs no session.
    /// </summary>
    internal static bool IsExpeditionLoaded(Player? local, SessionRole role, bool isAloneWithBots = false)
    {
        return local != null && !local.IsPlayerAtRoundtable && local.Team == TeamType.Coop && (role != SessionRole.None || isAloneWithBots);
    }

    /// <summary>
    /// In the match: a game that lost its link to the host, or a host that lost everybody (GetLostSession), is sent back to the
    /// Roundtable and told so. Without this, a session that broke apart kept playing in pieces: lone players, teams from whoever
    /// stayed, no damage (2026-12-15, six games on one PC dropped at the arena warp).
    /// </summary>
    static void WatchMatchSession(GameSnapshot snapshot, long now)
    {
        // Once the match is over, the session ends on the way back to the Roundtable, which is no lost session.
        bool isOver = ArenaRoundModule.IsMatchOver || BattleRoyaleEndModule.IsDecided || BattleRoyaleSpectateModule.HasLeft;
        matchEnded = IsMatchEnded(matchEnded, isOver);
        if (IsAloneWithBots)
        {
            return; // no other game to lose
        }
        if (sessionLost)
        {
            AskReturnAgain(now);
            return;
        }
        if (matchEnded ||
            EventFlagRepository.IsFlagOn(GameFlags.Arena.ReturnToRoundtableFlag) != false) // unreadable (loading): no lost-session count
        {
            sessionLostSinceMs = 0;
            return;
        }
        int others = snapshot.Players.Count(p => !p.IsLocalPlayer && !p.IsBot);
        if (!LooksLost(snapshot.Role, rivals.Length, others))
        {
            if (sessionLostSinceMs != 0)
            {
                Log.Info($"[MATCHMAKING] the session is whole again after {now - sessionLostSinceMs} ms ({DescribeLastHeard(now)})");
            }
            sessionLostSinceMs = 0;
            return;
        }
        if (sessionLostSinceMs == 0)
        {
            sessionLostSinceMs = now;
            Log.Info($"[MATCHMAKING] nobody of the match here (role {snapshot.Role}): waiting ({DescribeLastHeard(now)})");
        }

        long lostMs = now - sessionLostSinceMs;
        long lastHeardMs = rivals.Select(id => MessageBus.GetLastHeardMs(id) ?? 0).DefaultIfEmpty().Max();
        // Counted from when the session looked lost: silence during this game's own load says nothing.
        long silentMs = now - Math.Max(sessionLostSinceMs, lastHeardMs);
        string? lost = GetLostSession(snapshot.Role, lostMs, silentMs);
        if (lost == null)
        {
            return;
        }

        sessionLost = true;
        returnAskedAtMs = now;
        Log.Info($"[MATCHMAKING] match ended after {lostMs} ms: {lost} (role {snapshot.Role}, {others} of {rivals.Length} " +
                 $"other player(s) here, {DescribeLastHeard(now)}): back to the Roundtable");
        ArenaModule.CancelEntry(); // both warps at once left a host alone in the arena (2026-12-27)
        EventFlagRepository.UpdateFlag(GameFlags.Arena.ReturnToRoundtableFlag, true);
        ToastRepository.ShowToast(SessionLostNews);
    }

    /// <summary>
    /// The way back was asked for and the player is still in the expedition: another warp took its place, so it is asked for again.
    /// </summary>
    private static void AskReturnAgain(long now)
    {
        const long AskAgainMs = 15000; // the way back takes 2 to 3 s

        // ON: the game did not take it yet. Unreadable: loading, which may be the way back.
        if (now - returnAskedAtMs < AskAgainMs || EventFlagRepository.IsFlagOn(GameFlags.Arena.ReturnToRoundtableFlag) != false)
        {
            return;
        }
        returnAskedAtMs = now;
        Log.Info("[MATCHMAKING] still in the expedition of an ended match: back to the Roundtable, asked again");
        EventFlagRepository.UpdateFlag(GameFlags.Arena.ReturnToRoundtableFlag, true);
    }

    private static string DescribeLastHeard(long now)
    {
        IEnumerable<string> players = rivals.Select(id =>
        {
            long? heardMs = MessageBus.GetLastHeardMs(id);
            return heardMs == null ? $"{id} never heard" : $"{id} heard {now - heardMs.Value} ms ago";
        });
        return string.Join(", ", players);
    }

    /// <summary>
    /// The match ended for this player, and stays ended until the next one: the modes forget their result when the expedition
    /// closes, a few seconds before the Roundtable is there.
    /// </summary>
    internal static bool IsMatchEnded(bool wasEnded, bool isOver)
    {
        return wasEnded || isOver;
    }

    /// <summary>
    /// This game has no session, or hosts one where it sees nobody. `expected`: the other players of the match; `here`: how many of
    /// them this game sees. Only the host can lose everybody and still have its session.
    /// </summary>
    internal static bool LooksLost(SessionRole role, int expected, int here)
    {
        return role == SessionRole.None || (role == SessionRole.Host && expected > 0 && here == 0);
    }

    /// <summary>
    /// How this game lost the match's session, null while it may still come back. `lostMs`: how long it looks lost (LooksLost);
    /// `silentMs`: how long nothing arrived from any other player meanwhile. A host who sees nobody waits as long as it hears
    /// somebody: they are loading (2026-12-27: a player who loaded in 6.5 s was taken for gone after 5 s).
    /// </summary>
    internal static string? GetLostSession(SessionRole role, long lostMs, long silentMs)
    {
        const long NoSessionMs = 5000;
        const long LoadingMs = 60000; // heard but never seen: their game runs, outside this session

        if (role == SessionRole.None)
        {
            return lostMs >= NoSessionMs ? "this game lost its link to the match's host" : null;
        }
        if (silentMs >= SilentPlayerMs)
        {
            return "every other player is gone";
        }
        return lostMs >= LoadingMs ? "the other players never came" : null;
    }

    static void MissMatch(string reason, string? news = null)
    {
        Log.Info($"[MATCHMAKING] match missed: {reason}");
        LeaveQueueLobby();
        if (fromRoom || !keepsParty)
            LeaveGameLobby(reason);
        step = Step.Idle;
        ToastRepository.ShowToast(news ?? (fromRoom ? "The match did not start" : "Match missed: press Commence to search again"));
    }

    /// <summary>
    /// Logs the game's lobby and session when they change. With a lobby held the Commence button takes the party path,
    /// which our Commence breakpoint never sees.
    /// </summary>
    static void LogLobbyState(GameSnapshot snapshot)
    {
        GameLobby? gameLobbyNow = GameLobbyRepository.GetGameLobby();
        bool held = gameLobbyNow?.IsHeld == true;
        int members = gameLobbyNow?.MemberCount ?? 0;
        string state = $"game lobby {(held ? $"held, {members} member(s)" : "not held")}, session role {snapshot.Role}";
        if (state == lastLobbyState)
            return;
        lastLobbyState = state;
        Log.Info($"[MATCHMAKING] {state}");
    }

    // The game's lobby and start functions run on the game thread (they allocate): each one is queued for the next frame.

    static void StartGameLobby() => GameThread.Enqueue(() =>
    {
        try
        {
            byte? state = GameLobbyRepository.GetGameLobby()?.Step;
            switch (GameLobbyRepository.CreateLobby())
            {
                case true:
                    Log.Info($"[MATCHMAKING] the game's lobby job started from state {state}");
                    break;
                case false:
                    Log.Info($"[MATCHMAKING] the game is busy with its lobby (state {state}): no second lobby");
                    break;
                default:
                    Log.Error("[MATCHMAKING] lobby job not started (the line above says why)");
                    break;
            }
        }
        catch (Exception error)
        {
            Log.Error($"[MATCHMAKING] lobby job not started: {error.Message}");
        }
    });

    /// <summary>
    /// Leaves the lobby of a match whose other players are not, or no longer, this game's party. The game's own leave works only
    /// for the lobby's owner (only the owner sees the game's lobby as held), so a player who joined it also leaves its Seamless
    /// Co-op lobby on Steam, as the old build did after a match with random teammates.
    /// </summary>
    internal static void LeaveMatchLobby(string why)
    {
        LeaveGameLobby(why);
        (ulong lobby, int members) = SeamlessParty();
        if (lobby == 0 || SteamService.GetOwner(lobby) == ownId)
            return;
        SteamService.LeaveLobby(lobby);
        Log.Info($"[MATCHMAKING] left the Seamless Co-op lobby {lobby} ({members} member(s)): {why}");
    }

    internal static void LeaveGameLobby(string why)
    {
        if (GameLobbyRepository.GetGameLobby()?.IsHeld == true)
            partyLeftAtMs = Environment.TickCount64;
        GameThread.Enqueue(() =>
        {
            try
            {
                if (GameLobbyRepository.LeaveLobby())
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
        ToastRepository.ShowToast("Joining the host...");
    }

    [LibraryImport("kernel32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetModuleHandleW(string moduleName);

    [LibraryImport("shell32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint ShellExecuteW(nint window, string operation, string file, string? parameters, string? directory, int show);
}
