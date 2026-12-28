using System.Security.Cryptography;
using Nightclash.Mod.Models;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Custom matches: the room where players meet, pick teams and the owner the mode (.claude/CUSTOM_MATCHES.md).
/// The room is a Steam lobby of ours, hidden from friends like the queue's, so it needs nothing from the game or Seamless Co-op
/// and stays open between matches. Who writes what:
/// - The owner's game writes the lobby data: mode, size, access, teams, who was removed. It is the only judge, so two players can
///   never take the same place.
/// - Each player's game writes its own member data: the invite it came with, the team it asks for.
/// - The owner can fill the free places with bots (BotIds). They are in the teams like players, and give their place to a player who
///   enters. The owner's game plays them (BotsModule); a match with bots is not sent to our API.
/// The owner starts the match by writing it in the lobby's state; from there MatchmakingModule does in each game what it does for
/// the queue, with the players getting ready at the owner's Roundtable, and once it is done each game is back in the room and the owner's opens it for the next round.
/// A room whose lobby no longer belongs to the player who made it is closed: every game leaves it.
/// The actions (Create, Join, ...) answer null when done, or the reason they were refused, in words for the player.
/// Everything runs on the main loop.
/// </summary>
public static class CustomRoomModule
{
    // Lobby data. `proto` changes whenever this format changes, so different builds never meet.
    internal const string KeyTag = "nrpvp", KeyProto = "proto", KeyAccess = "access", KeyMode = "mode", KeyState = "state";
    internal const string KeyHost = "host", KeyName = "name", KeyTeams = "teams", KeyRemoved = "removed", KeyDenied = "denied", KeySize = "size";
    internal const string KeyBots = "bots"; // "1" = bots have the free places; a player who enters takes one from them
    internal const string KeyAlive = "alive"; // the owner's sign of life, Steam's clock in seconds; the others write theirs as member data
    internal const string Tag = "room", Public = "public", Private = "private", Waiting = "waiting";
    // The mod's version: a game of another version cannot enter the room.
    internal static readonly string Proto = ApiBuild.ModVersion;
    const string FullNews = "This room is full";
    const string StartState = "start:"; // a state: "start:<round>:<teams>:<match id>", one value so that a game never sees half of a start

    // Member data. `token`: the invite this player came with. `invite`: the one this player invites others with.
    // `playing`: not empty from the start of a match until this player is back from it.
    const string KeyToken = "token", KeyInvite = "invite", KeyTeam = "team", KeyPlaying = "playing";

    const string InvitePrefix = "nightclash_room=";

    const long CallTimeoutMs = 15000; // Steam did not answer a create, join or search
    const long DataTimeoutMs = 5000; // a lobby or a player whose data never came
    const long LostMs = 3000; // out of the lobby's member list this long = the connection to it is gone
    const long AwayMs = 5000; // loaded somewhere else this long = the player left the Roundtable (the map id flickers in a load)


    // Steam's list of members is no proof that a game still runs (its emulator keeps a closed one for minutes, as the owner too).
    const long AliveEveryMs = 5000;
    const long GoneMs = 20000; // no sign of life this long = that game is gone

    enum Step { Idle, Creating, Entering, InRoom }

    static Step step = Step.Idle;
    static ulong ownId;
    static ulong call; // the create or join Steam is working on
    static long callAtMs;

    static ulong lobby; // the room's lobby (Entering: the one Steam is letting us in)
    static bool entered; // Steam let us in; the lobby's data may still be on its way
    static bool createPrivate;
    static string token = ""; // the invite this player came with, "" = none
    static string ownInvite = ""; // the one this player gives to others, "" = none yet
    static ulong host; // who made the room
    static long lostSinceMs, awaySinceMs;

    static int playedRound; // the last round this game played a match of
    static bool playing; // from the start of a match until this game is back, or the match did not start
    static bool partyHeld; // this game is in the party of the room's last match: everyone stays in it for the next one
    static bool wentAway; // the match took the player out of the Roundtable

    static long aliveSentAtMs, aliveReadAtMs;
    static readonly Dictionary<ulong, (string Value, long AtMs)> signsOfLife = []; // the last one of each other player, and when it changed

    // Owner only.
    static RoomTeams teams = new();
    static bool sizeChosen; // the owner picked the room's size: another mode keeps it
    static int round;
    static int steamLimit; // the lobby's member limit as last told to Steam
    static readonly HashSet<ulong> accepted = [], removed = [], denied = [];
    static readonly HashSet<string> invites = []; // every invite a player of this room gave out
    static readonly Dictionary<ulong, long> seenAtMs = []; // since when a player not accepted yet is in the lobby
    static readonly Dictionary<ulong, string> teamRequests = []; // the last request handled of each player

    // An accepted Steam invite waiting for the player to be free (at the Roundtable, out of the queue). The newest one counts.
    static (ulong Lobby, string Token)? pendingInvite;
    static bool pendingInviteTold;

    static ulong searchCall;
    static long searchAtMs;
    static Action<IReadOnlyList<RoomListing>>? onSearched;

    private static Player? local;
    static bool atMainMenu; // the player quit to it and has not loaded a character since

    /// <summary>
    /// The room as it is this tick, null when the player is in none.
    /// </summary>
    public static CustomRoom? Current { get; private set; }

    /// <summary>
    /// In a room, or on the way in: the queue does not start.
    /// </summary>
    public static bool IsBusy => step != Step.Idle;

    public static bool IsOwner => step == Step.InRoom && host == ownId;

    internal static ulong OwnId => ownId;

    /// <summary>
    /// A match of the room is starting or going on: nothing in the room changes.
    /// </summary>
    public static bool IsPlaying => playing;

    /// <summary>
    /// The public rooms the last search found.
    /// </summary>
    public static IReadOnlyList<RoomListing> Rooms { get; private set; } = [];

    /// <summary>
    /// The last thing the player was told about rooms.
    /// </summary>
    internal static string LastNews { get; private set; } = "";

    public static void Update(GameSnapshot snapshot)
    {
        local = snapshot.Local;
        if (local is not null)
            atMainMenu = false;
        if (ownId == 0)
        {
            ulong id = SteamService.GetLocalInstanceSteamId();
            if (id == 0 || !SteamService.Init())
                return;
            ownId = id;
        }

        long now = Environment.TickCount64;
        ReadInvites();
        UpdateSearch(now);

        switch (step)
        {
            case Step.Creating:
                UpdateCreating(now);
                break;
            case Step.Entering:
                UpdateEntering(now);
                break;
            case Step.InRoom:
                ShareSignsOfLife(now);
                UpdateRoom(now);
                break;
        }

        // Here and not in OnMainMenu: a room Steam was still creating or letting us in is left as soon as it exists.
        if (atMainMenu && step == Step.InRoom)
            Exit(host == ownId ? "You quit the game: your room is closed" : "You quit the game and left the room");

        FollowInvite();
    }

    /// <summary>
    /// The player quit to the main menu, and so the room, in a match or not.
    /// </summary>
    internal static void OnMainMenu() => atMainMenu = true;

    // ---- What the player can do ----

    public static string? Create(bool isPrivate)
    {
        if (WhyNotFree() is { } reason)
            return reason;

        createPrivate = isPrivate;
        token = "";
        call = SteamService.CreateLobby(SteamService.LobbyTypeInvisible, RoomMode.Arena.Recommended);
        callAtMs = Environment.TickCount64;
        step = Step.Creating;
        Log.Info($"[ROOM] creating a {(isPrivate ? Private : Public)} room");
        return null;
    }

    /// <summary>
    /// Enters a room. Without an invite only a public one lets the player in.
    /// </summary>
    public static string? Join(ulong room, string invite = "")
    {
        if (WhyNotFree() is { } reason)
            return reason;

        lobby = room;
        token = invite;
        entered = false;
        call = SteamService.JoinLobby(room);
        callAtMs = Environment.TickCount64;
        step = Step.Entering;
        Log.Info($"[ROOM] entering room {room} ({(invite == "" ? "no invite" : "with an invite")})");
        return null;
    }

    /// <summary>
    /// Leaves the room; the owner leaving closes it.
    /// </summary>
    public static string? Leave()
    {
        if (WhyNot() is { } reason)
            return reason;
        Exit(IsOwner ? "You closed the room" : "You left the room");
        return null;
    }

    /// <summary>
    /// Owner: starts the match. Everyone meets at the owner's Roundtable and gets ready there.
    /// </summary>
    public static string? Start()
    {
        if (WhyNot(ownerOnly: true) is { } reason)
            return reason;
        if (Current!.Missing() is { } missing)
            return missing;
        if (WhyNotOnline() is { } offline)
            return offline;

        // Nobody enters from here on, and the room is out of the list.
        SteamService.SetJoinable(lobby, false);
        Guid? matchGuid = HasBots() ? null : Guid.NewGuid(); // without an id nothing of the match goes to our API
        SteamService.SetData(lobby, KeyState, GetStartText(round, teams, matchGuid));
        BeginMatch(round, teams, matchGuid);
        return null;
    }

    /// <summary>
    /// While the match waits for everyone to be ready: the owner calls it off and the room stays, a guest leaves the room.
    /// </summary>
    public static string? LeaveMatch()
    {
        bool owner = IsOwner;
        if (MatchmakingModule.CancelStart() is { } refused)
            return refused;
        if (!owner)
            Exit("You left the room");
        return null;
    }

    /// <summary>
    /// Owner: the next match, Arena, Battle Royale or Free-for-All.
    /// </summary>
    public static string? NextMatch() => WhyNot(ownerOnly: true) ?? Choose(Mode().NextMatch);

    /// <summary>
    /// Owner: the match's next split of the players into teams.
    /// </summary>
    public static string? NextSplit() =>
        WhyNot(ownerOnly: true) ?? (Mode().NextSplit != Mode() ? Choose(Mode().NextSplit)
            : Mode().HasTeams ? $"{Mode().Name} always has two teams: each player picks one"
            : $"{Mode().Name} has no teams: everyone plays alone");

    static string? Choose(RoomMode mode)
    {
        SteamService.SetData(lobby, KeyMode, mode.Id);
        if (!sizeChosen)
            SetSize(Math.Max(mode.Recommended, PresentMembers().Count));
        // At once, not on the next tick: a start never goes out with the teams of the mode before.
        SeatPlayers(accepted);
        return null;
    }

    /// <summary>
    /// Owner: the next room size, from the players who are here up to the most Seamless Co-op takes, then over again.
    /// </summary>
    public static string? NextSize()
    {
        if (WhyNot(ownerOnly: true) is { } reason)
            return reason;
        int? next = GetNextSize(Size(), PresentMembers().Count);
        if (next == null)
            return "The room is full: everyone here needs a place";
        sizeChosen = true;
        SetSize(next.Value);
        SeatPlayers(accepted);
        return null;
    }

    /// <summary>
    /// The size after this one, never less than the players who are here; null when they fill the largest room.
    /// </summary>
    internal static int? GetNextSize(int size, int players)
    {
        int least = Math.Max(RoomMode.MinPlayers, players);
        if (least >= RoomMode.MaxPlayers)
        {
            return null;
        }
        return size < RoomMode.MaxPlayers ? Math.Max(size + 1, least) : least;
    }

    /// <summary>
    /// Owner: bots take the free places, or leave them again.
    /// </summary>
    public static string? ChangeBots()
    {
        if (WhyNot(ownerOnly: true) is { } reason)
            return reason;

        bool wanted = !HasBots();
        if (accepted.Count >= Size())
        {
            return "There is no free place for bots: make the room bigger";
        }
        SteamService.SetData(lobby, KeyBots, wanted ? "1" : "");
        SeatPlayers(accepted);
        Log.Info($"[ROOM] bots {(wanted ? "take" : "leave")} the free places");
        return null;
    }

    static void SetSize(int size)
    {
        SteamService.SetData(lobby, KeySize, size.ToString());
        UpdateSteamLimit(size);
    }

    /// <summary>
    /// A closed game Steam still counts as a member takes nobody's place.
    /// </summary>
    static void UpdateSteamLimit(int size)
    {
        int limit = size + SteamService.GetMembers(lobby).Count(member => !IsRunning(member));
        if (limit != steamLimit && SteamService.SetMemberLimit(lobby, limit))
            steamLimit = limit;
    }

    /// <summary>
    /// Goes to the next team with a free place, or changes places with a bot there. When there is neither the owner changes places with
    /// somebody; the others cannot.
    /// </summary>
    public static string? ChangeTeam()
    {
        if (WhyNot() is { } reason)
            return reason;
        RoomMode mode = Mode();
        if (!mode.HasTeams)
            return $"{mode.Name} has no teams: everyone plays alone";
        RoomTeams now = IsOwner ? teams : RoomTeams.Parse(SteamService.GetData(lobby, KeyTeams));
        if (now.TeamOf(ownId) is not { } own)
            return "Wait for the owner's game to give you a place";

        int[] others = GetOtherTeams(own, mode.TeamCount);
        int? free = GetFreeTeam(now, others, Places());
        if (IsOwner)
            return Move(ownId, free ?? others[0]);
        if (free is null)
            return $"{(others.Length == 1 ? $"{TeamName(others[0])} is" : "The other teams are")} full: the owner can change your places";
        // The time makes each request a new one, also when it asks for the same team again.
        SteamService.SetMemberData(lobby, KeyTeam, $"{Environment.TickCount64}:{free}");
        return null;
    }

    /// <summary>
    /// The teams after the player's own, in the order "Change team" goes through them.
    /// </summary>
    internal static int[] GetOtherTeams(int own, int teamCount)
    {
        return [.. Enumerable.Range(1, teamCount - 1).Select(step => (own + step) % teamCount)];
    }

    /// <summary>
    /// The first of these teams with a free place, else the first with a bot to change places with, null when all are full of players.
    /// </summary>
    internal static int? GetFreeTeam(RoomTeams seated, int[] others, int places)
    {
        foreach (int team in others)
        {
            if (seated.HasPlace(team, places))
            {
                return team;
            }
        }
        foreach (int team in others)
        {
            if (seated.Team(team).Any(BotIds.IsBot))
            {
                return team;
            }
        }
        return null;
    }

    /// <summary>
    /// The team a player's request asks for ("time:team"), null when it asks for none.
    /// </summary>
    internal static int? ReadTeamRequest(string request)
    {
        return int.TryParse(request[(request.IndexOf(':') + 1)..], out int team) ? team : null;
    }

    /// <summary>
    /// Owner: puts a player in another team, changing places with somebody when it is full.
    /// </summary>
    public static string? Move(ulong player, int team)
    {
        if (WhyNot(ownerOnly: true) is { } reason)
            return reason;
        if (!Mode().HasTeams)
            return $"{Mode().Name} has no teams: everyone plays alone";
        return teams.Move(player, team, Places(), swap: true) ? null : "That player cannot go there";
    }

    /// <summary>
    /// Owner: takes a player out of the room for good. Steam cannot do it: the player's own game leaves when it sees its id in
    /// the list, and this game stops counting the player either way.
    /// </summary>
    public static string? Remove(ulong player)
    {
        if (WhyNot(ownerOnly: true) is { } reason)
            return reason;
        if (player == ownId)
            return "You are the owner: leave to close the room";
        if (BotIds.IsBot(player))
            return "Make the room smaller to have fewer bots";
        if (!accepted.Contains(player))
            return "That player is not in the room";
        removed.Add(player);
        return null;
    }

    /// <summary>
    /// Owner: public rooms are in the list and anyone enters; private ones need an invite. Who is inside stays.
    /// </summary>
    public static string? SetPrivate(bool isPrivate)
    {
        if (WhyNot(ownerOnly: true) is { } reason)
            return reason;
        SteamService.SetData(lobby, KeyAccess, isPrivate ? Private : Public);
        return null;
    }

    /// <summary>
    /// Opens Steam's window to invite friends, or invites `friend` with no window.
    /// </summary>
    public static string? Invite(ulong friend = 0)
    {
        if (WhyNot() is { } reason)
            return reason;
        if (friend == 0 && !SteamService.OverlayEnabled)
            return "Turn on the Steam overlay to invite friends";

        // Our own invite, published to the room before the first friend gets it: the owner's game accepts who brings it.
        if (ownInvite == "")
        {
            ownInvite = Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
            SteamService.SetMemberData(lobby, KeyInvite, ownInvite);
        }

        string text = GetInviteText(lobby, ownInvite);
        if (friend != 0)
        {
            if (!SteamService.InviteToGame(friend, text))
            {
                return "Steam did not send the invite: is this player your friend?";
            }
            PlayerEventsModule.AddPlayerEvent(PlayerEventType.InviteSent);
            return null;
        }
        SteamService.OpenInviteWindow(text);
        Log.Info("[ROOM] Steam's invite window opened");
        PlayerEventsModule.AddPlayerEvent(PlayerEventType.InviteSent);
        return null;
    }

    /// <summary>
    /// Searches the public rooms with a free place; `done` gets them (Rooms too).
    /// </summary>
    public static string? Search(Action<IReadOnlyList<RoomListing>>? done = null)
    {
        if (ownId == 0)
            return "Steam is not ready yet";
        onSearched = done;
        if (searchCall != 0)
            return null; // the one running answers
        searchCall = SteamService.RequestLobbyList([(KeyTag, Tag), (KeyProto, Proto), (KeyAccess, Public), (KeyState, Waiting)], freeSlots: 1);
        searchAtMs = Environment.TickCount64;
        return null;
    }

    static string? WhyNotFree()
    {
        if (ownId == 0)
            return "Steam is not ready yet";
        if (step != Step.Idle)
            return "Leave the room you are in first";
        if (local is not { IsPlayerAtRoundtable: true })
            return "Rooms open only at the Roundtable";
        if (!MatchmakingModule.IsIdle)
            return "Stop searching for a match first";
        return WhyNotOnline();
    }

    /// <summary>
    /// What would keep a match from starting on this game.
    /// </summary>
    static string? WhyNotOnline()
    {
        if (!MatchmakingModule.SeamlessIsLoaded)
            return "Custom matches need Seamless Co-op";
        GameLobby? gameLobbyNow = GameLobbyRepository.GetGameLobby();
        bool held = gameLobbyNow?.IsHeld == true;
        int members = gameLobbyNow?.MemberCount ?? 0;
        // The party of this room's last match is no other party: the next match goes on in it.
        return held && members > 1 && !(partyHeld && IsOwner) ? "Leave your Seamless Co-op party first" : null;
    }

    /// <summary>
    /// What keeps the player from changing the room now.
    /// </summary>
    static string? WhyNot(bool ownerOnly = false) =>
        GetRefusal(isInRoom: step == Step.InRoom && Current is not null, playing, IsOwner, ownerOnly);

    internal static string? GetRefusal(bool isInRoom, bool isPlaying, bool isOwner, bool ownerOnly)
    {
        if (!isInRoom)
        {
            return "You are not in a room";
        }
        if (isPlaying)
        {
            return "The match is starting";
        }
        return ownerOnly && !isOwner ? "Only the owner of the room can do that" : null;
    }

    // ---- Getting in ----

    static void UpdateCreating(long now)
    {
        ulong? made = SteamService.TryGetCreateResult(call);
        if (made is null && now - callAtMs < CallTimeoutMs)
            return;
        if (made is null or 0)
        {
            step = Step.Idle;
            Tell("Could not create the room");
            return;
        }

        lobby = made.Value;
        SteamService.SetData(lobby, KeyTag, Tag);
        SteamService.SetData(lobby, KeyProto, Proto);
        SteamService.SetData(lobby, KeyAccess, createPrivate ? Private : Public);
        SteamService.SetData(lobby, KeyMode, RoomMode.Arena.Id);
        SteamService.SetData(lobby, KeySize, RoomMode.Arena.Recommended.ToString());
        SteamService.SetData(lobby, KeyHost, ownId.ToString());
        SteamService.SetData(lobby, KeyName, SteamService.GetName(ownId));
        SteamService.SetData(lobby, KeyAlive, SteamService.ServerTime.ToString());
        SteamService.SetData(lobby, KeyState, Waiting);
        EnterRoom(ownId);
        Log.Info($"[ROOM] room {lobby} created");
        PlayerEventsModule.AddPlayerEvent(PlayerEventType.RoomCreated, isPublic: !createPrivate);
        Tell($"{(createPrivate ? "Private" : "Public")} room created");
    }

    static void UpdateEntering(long now)
    {
        bool late = now - callAtMs >= CallTimeoutMs;
        if (!entered)
        {
            bool? joined = SteamService.TryGetJoinResult(call);
            if (joined is null && !late)
                return;
            if (joined is not true)
            {
                SteamService.LeaveLobby(lobby); // a join that Steam finishes after we gave up
                step = Step.Idle;
                Tell("This room is full or no longer open");
                return;
            }
            entered = true;
            callAtMs = now;
        }

        string proto = SteamService.GetData(lobby, KeyProto);
        ulong.TryParse(SteamService.GetData(lobby, KeyHost), out ulong maker);
        if (proto == "" && now - callAtMs < DataTimeoutMs)
            return;

        string? refused = GetEntryRefusal(key => SteamService.GetData(lobby, key), SteamService.GetOwner(lobby), ownId, token != "", SteamService.ServerTime);
        if (refused is not null)
        {
            Exit(refused);
            return;
        }

        SteamService.SetMemberData(lobby, KeyToken, token);
        SteamService.SetMemberData(lobby, KeyProto, Proto);
        SteamService.SetMemberData(lobby, KeyPlaying, ""); // Steam may still have it from a game that closed in a match
        EnterRoom(maker);
        Log.Info($"[ROOM] in room {lobby}, made by {maker}");
        PlayerEventsModule.AddPlayerEvent(PlayerEventType.RoomJoined);
        Tell($"You entered {NameOf(maker)}'s room");
    }

    /// <summary>
    /// Why this player cannot stay in the room Steam let them into, null when they can. `getData`: the room's lobby data by its
    /// key; `owner`: who has the lobby now; `serverTime`: Steam's clock in seconds.
    /// </summary>
    internal static string? GetEntryRefusal(Func<string, string> getData, ulong owner, ulong player, bool hasInvite, uint serverTime)
    {
        ulong.TryParse(getData(KeyHost), out ulong maker);
        RoomMode? mode = RoomMode.Find(getData(KeyMode));
        if (getData(KeyTag) != Tag)
        {
            return "This room no longer exists";
        }
        if (getData(KeyProto) != Proto || mode == null)
        {
            return "This room uses a different Nightclash version";
        }
        if (owner != maker || IsAbandoned(getData(KeyAlive), serverTime))
        {
            return "This room is closed";
        }
        if (RoomTeams.ParseIds(getData(KeyRemoved)).Contains(player))
        {
            return "The owner removed you from this room";
        }
        if (getData(KeyState) != Waiting)
        {
            return "This room is already in a match";
        }
        if (getData(KeyAccess) == Private && !hasInvite)
        {
            return "This room is private: you need an invite";
        }
        return IsFullWithout(player, RoomTeams.Parse(getData(KeyTeams)), GetRoomSize(getData(KeySize), mode)) ? FullNews : null;
    }

    /// <summary>
    /// Every place is given and none to this player. Steam itself refuses one player too many, but its emulator lets them in, so the
    /// room never relies on it: the owner's game gives no more places than the room has, and who got none leaves.
    /// </summary>
    static bool IsFullWithoutUs() => IsFullWithout(ownId, RoomTeams.Parse(SteamService.GetData(lobby, KeyTeams)), Size());

    internal static bool IsFullWithout(ulong player, RoomTeams seated, int size)
    {
        return !seated.Has(player) && CountPeople(seated) >= size;
    }

    /// <summary>
    /// The players in the teams without the bots, who give their place to whoever enters.
    /// </summary>
    internal static int CountPeople(RoomTeams seated)
    {
        return seated.Players.Count(player => !BotIds.IsBot(player));
    }

    static void EnterRoom(ulong maker)
    {
        step = Step.InRoom;
        host = maker;
        ownInvite = "";
        lostSinceMs = awaySinceMs = aliveSentAtMs = 0;
        aliveReadAtMs = Environment.TickCount64;
        signsOfLife.Clear();
        teams = new RoomTeams();
        round = 1;
        playedRound = 0;
        playing = sizeChosen = partyHeld = false;
        steamLimit = 0;
        accepted.Clear();
        removed.Clear();
        denied.Clear();
        invites.Clear();
        seenAtMs.Clear();
        teamRequests.Clear();
        if (maker == ownId)
            accepted.Add(ownId);
    }

    static void Exit(string news)
    {
        SteamService.LeaveLobby(lobby);
        Log.Info($"[ROOM] left room {lobby}");
        PlayerEventsModule.AddPlayerEvent(PlayerEventType.RoomLeft);
        if (partyHeld)
            MatchmakingModule.LeaveMatchLobby("no longer in the room");
        partyHeld = false;
        lobby = 0;
        Current = null;
        playing = false;
        step = Step.Idle;
        Tell(news);
    }

    // ---- Whose game still runs ----

    /// <summary>
    /// Also during a match: this game says that it runs, and looks when each other one last did.
    /// </summary>
    static void ShareSignsOfLife(long now)
    {
        if (now - aliveSentAtMs >= AliveEveryMs)
        {
            aliveSentAtMs = now;
            string time = SteamService.ServerTime.ToString();
            if (host == ownId)
                SteamService.SetData(lobby, KeyAlive, time);
            else
                SteamService.SetMemberData(lobby, KeyAlive, time);
        }

        // This game stood still itself (a long load, the PC asleep): what it missed meanwhile says nothing about the others.
        bool stoodStill = now - aliveReadAtMs >= AliveEveryMs;
        aliveReadAtMs = now;

        List<ulong> members = SteamService.GetMembers(lobby);
        foreach (ulong gone in signsOfLife.Keys.Where(player => !members.Contains(player)).ToArray())
            signsOfLife.Remove(gone);
        foreach (ulong member in members.Where(member => member != ownId))
        {
            string value = member == host ? SteamService.GetData(lobby, KeyAlive) : SteamService.GetMemberData(lobby, member, KeyAlive);
            if (!signsOfLife.TryGetValue(member, out (string Value, long AtMs) last) || last.Value != value || stoodStill)
                signsOfLife[member] = (value, now);
        }
    }

    static bool IsRunning(ulong player) =>
        !signsOfLife.TryGetValue(player, out (string Value, long AtMs) last) || IsAlive(last.AtMs, Environment.TickCount64);

    /// <summary>
    /// A game whose sign of life last changed at `lastSignMs` still runs.
    /// </summary>
    internal static bool IsAlive(long lastSignMs, long now)
    {
        return now - lastSignMs < GoneMs;
    }

    /// <summary>
    /// The room's members whose game still runs.
    /// </summary>
    internal static List<ulong> PresentMembers() => [.. SteamService.GetMembers(lobby).Where(IsRunning)];

    static bool OwnerIsGone => SteamService.GetOwner(lobby) is not 0 and var owner && (owner != host || !IsRunning(host));

    /// <summary>
    /// For a room this game is not in: its owner's last sign of life is old.
    /// </summary>
    static bool IsAbandoned(ulong room) => IsAbandoned(SteamService.GetData(room, KeyAlive), SteamService.ServerTime);

    /// <summary>
    /// `lastSign`: the owner's last sign of life as the lobby has it, Steam's clock in seconds. Not there yet = not abandoned.
    /// </summary>
    internal static bool IsAbandoned(string lastSign, uint serverTime)
    {
        return long.TryParse(lastSign, out long time) && serverTime - time >= GoneMs / 1000;
    }

    // ---- In the room ----

    static void UpdateRoom(long now)
    {
        if (playing)
        {
            wentAway |= local is { IsPlayerAtRoundtable: false };
            if (!MatchmakingModule.IsIdle)
                return;
            EndMatch();
        }

        List<ulong> members = SteamService.GetMembers(lobby);
        if (!members.Contains(ownId))
        {
            if (lostSinceMs == 0)
                lostSinceMs = now;
            else if (now - lostSinceMs >= LostMs)
                Exit("The connection to the room was lost");
            return;
        }
        lostSinceMs = 0;

        if (local is null or { IsPlayerAtRoundtable: true })
            awaySinceMs = 0;
        else if (awaySinceMs == 0)
            awaySinceMs = now;
        else if (now - awaySinceMs >= AwayMs)
        {
            Exit("You left the Roundtable, and the room");
            return;
        }

        // Steam hands the lobby to another member when its owner goes: for us that closes the room.
        if (OwnerIsGone)
        {
            Exit("The owner left: the room is closed");
            return;
        }

        if (host == ownId)
            Judge(PresentMembers(), now);
        else if (RoomTeams.ParseIds(SteamService.GetData(lobby, KeyRemoved)).Contains(ownId))
        {
            Exit("The owner removed you from the room");
            return;
        }
        else if (RoomTeams.ParseIds(SteamService.GetData(lobby, KeyDenied)).Contains(ownId))
        {
            Exit("This room is private: you need a new invite");
            return;
        }
        else if (IsFullWithoutUs())
        {
            Exit(FullNews); // somebody else took the last place at the same moment
            return;
        }

        CustomRoom room = ReadRoom();
        TellChanges(Current, room);
        Current = room;

        if (host != ownId)
            FollowStart(SteamService.GetData(lobby, KeyState));
    }

    /// <summary>
    /// A guest's game: the owner wrote a start this game did not play yet.
    /// </summary>
    static void FollowStart(string state)
    {
        var start = ReadStartText(state);
        if (start == null || start.Value.Round <= playedRound)
        {
            return;
        }
        if (start.Value.MatchGuid == null)
        {
            Log.Info($"[ROOM] the start of round {start.Value.Round} holds no match id ({state}): this match is not sent to our API");
        }
        if (start.Value.Teams.Has(ownId))
        {
            BeginMatch(start.Value.Round, start.Value.Teams, start.Value.MatchGuid);
        }
    }

    /// <summary>
    /// The lobby's state that starts a match: "start:round:teams:match id".
    /// </summary>
    internal static string GetStartText(int startedRound, RoomTeams matchTeams, Guid? matchGuid)
    {
        return $"{StartState}{startedRound}:{matchTeams}:{matchGuid}";
    }

    /// <summary>
    /// What GetStartText wrote, null when the state is not a start. A start without a readable match id still plays: only our API
    /// goes without this match.
    /// </summary>
    internal static (int Round, RoomTeams Teams, Guid? MatchGuid)? ReadStartText(string state)
    {
        string[] parts = state.Split(':');
        if (!state.StartsWith(StartState, StringComparison.Ordinal) || parts.Length != 4 || !int.TryParse(parts[1], out int startedRound))
        {
            return null;
        }
        Guid? matchGuid = Guid.TryParse(parts[3], out Guid parsed) ? parsed : null;
        return (startedRound, RoomTeams.Parse(parts[2]), matchGuid);
    }

    static void BeginMatch(int started, RoomTeams matchTeams, Guid? matchGuid)
    {
        playedRound = started;
        playing = true;
        wentAway = false;
        SteamService.SetMemberData(lobby, KeyPlaying, "1");
        RoomMode mode = Mode();
        Log.Info($"[ROOM] match of round {started} starts: {mode.Name}, teams {matchTeams}");
        MatchmakingModule.StartFromRoom(lobby, host, matchTeams, mode.Match, $"{started}:", matchGuid);
    }

    /// <summary>
    /// This game is done with the match: back at the Roundtable, or it did not start. The owner's game opens the room again for
    /// the next round.
    /// </summary>
    static void EndMatch()
    {
        playing = false;
        lostSinceMs = awaySinceMs = 0;
        SteamService.SetMemberData(lobby, KeyPlaying, "");
        partyHeld |= wentAway;
        Log.Info($"[ROOM] match of round {playedRound} is over for this game ({(wentAway ? "played" : "it did not start")})");
        if (host == ownId && SteamService.GetOwner(lobby) == ownId)
        {
            round++;
            SteamService.SetData(lobby, KeyState, Waiting);
            SteamService.SetJoinable(lobby, true);
        }
        if (wentAway && !OwnerIsGone && !atMainMenu)
            Tell("Your room is still open: Open room, at the table");
    }

    /// <summary>
    /// Owner's game, every tick: who may be here, who sits where. Only what changed is written.
    /// </summary>
    static void Judge(List<ulong> members, long now)
    {
        bool isPrivate = SteamService.GetData(lobby, KeyAccess) == Private;

        foreach (ulong member in accepted)
            if (SteamService.GetMemberData(lobby, member, KeyInvite) is not "" and var invite)
                invites.Add(invite);

        accepted.RemoveWhere(player => !members.Contains(player) || removed.Contains(player));
        denied.RemoveWhere(player => !members.Contains(player)); // they may come back with an invite
        foreach (ulong gone in seenAtMs.Keys.Where(player => !members.Contains(player)).ToArray())
            seenAtMs.Remove(gone);

        foreach (ulong member in members)
        {
            if (accepted.Contains(member) || removed.Contains(member) || denied.Contains(member))
                continue;
            if (accepted.Count >= Size())
                break; // no place left: their own game leaves (IsFullWithoutUs)
            seenAtMs.TryAdd(member, now);
            bool sameVersion = SteamService.GetMemberData(lobby, member, KeyProto) == Proto;
            if (IsLetIn(sameVersion, isPrivate, invites.Contains(SteamService.GetMemberData(lobby, member, KeyToken))))
            {
                accepted.Add(member);
                seenAtMs.Remove(member);
                // A request left from an earlier visit is not a new one.
                teamRequests[member] = SteamService.GetMemberData(lobby, member, KeyTeam);
            }
            else if (now - seenAtMs[member] >= DataTimeoutMs)
            {
                denied.Add(member);
                Log.Info($"[ROOM] {member} is not let in: {(sameVersion ? "no valid invite" : "no data from a Nightclash of this version")}");
            }
        }

        SeatPlayers([.. members.Where(accepted.Contains)]);
        foreach (ulong player in accepted)
        {
            string request = SteamService.GetMemberData(lobby, player, KeyTeam);
            if (player == ownId || request == teamRequests.GetValueOrDefault(player, ""))
                continue;
            teamRequests[player] = request;
            int? team = ReadTeamRequest(request);
            if (team != null)
                teams.Move(player, team.Value, Places(), swap: false);
        }

        UpdateSteamLimit(Size());
        Write(KeyTeams, teams.ToString());
        Write(KeyRemoved, string.Join(',', removed));
        Write(KeyDenied, string.Join(',', denied));
        Write(KeyName, SteamService.GetName(ownId));
    }

    /// <summary>
    /// The owner's game gives a player who came in a place: the same mod version, and into a private room only with a valid invite.
    /// </summary>
    internal static bool IsLetIn(bool sameVersion, bool isPrivate, bool hasValidInvite)
    {
        return sameVersion && (!isPrivate || hasValidInvite);
    }

    static void Write(string key, string value)
    {
        if (SteamService.GetData(lobby, key) != value)
            SteamService.SetData(lobby, key, value);
    }

    static void SeatPlayers(IReadOnlyCollection<ulong> players)
    {
        teams.Update(HasBots() ? GetPlayersWithBots(players, Size()) : players, Mode().TeamCount, Places());
    }

    /// <summary>
    /// The players, then a bot for each place of the room nobody has.
    /// </summary>
    internal static List<ulong> GetPlayersWithBots(IReadOnlyCollection<ulong> players, int size)
    {
        return [.. players, .. BotIds.GetFirst(size - players.Count)];
    }

    static bool HasBots() => SteamService.GetData(lobby, KeyBots) == "1";

    static RoomMode Mode() => RoomMode.Find(SteamService.GetData(lobby, KeyMode)) ?? RoomMode.Arena;

    static int Size() => SizeOf(lobby, Mode());

    static int SizeOf(ulong room, RoomMode mode) => GetRoomSize(SteamService.GetData(room, KeySize), mode);

    /// <summary>
    /// The room's size as its lobby has it, always one a match can have; the mode's recommended one when it cannot be read.
    /// </summary>
    internal static int GetRoomSize(string size, RoomMode mode)
    {
        return int.TryParse(size, out int players) ? Math.Clamp(players, RoomMode.MinPlayers, RoomMode.MaxPlayers) : mode.Recommended;
    }

    /// <summary>
    /// The places of each team.
    /// </summary>
    static int Places() => Mode().PlacesIn(Size());

    static CustomRoom ReadRoom()
    {
        RoomTeams seated = RoomTeams.Parse(SteamService.GetData(lobby, KeyTeams));
        List<RoomPlayer> players = [.. seated.Players.Select(id => new RoomPlayer(id, NameOf(id), seated.TeamOf(id) ?? 0, id == host))];
        string[] away = [.. players.Where(player => !player.IsBot && SteamService.GetMemberData(lobby, player.SteamId, KeyPlaying) != "").Select(player => player.Name)];
        return new CustomRoom(lobby, host, NameOf(host), SteamService.GetData(lobby, KeyAccess) == Private, Mode(), Size(), seated, players, away);
    }

    /// <summary>
    /// What the player hears about without looking at the room.
    /// </summary>
    static void TellChanges(CustomRoom? before, CustomRoom now)
    {
        if (before is null)
            return;
        foreach (string news in GetRoomNews(before, now, ownId))
            Tell(news);
    }

    /// <summary>
    /// What changed in the room, as `player` is told: who came and left, that their match can start (the owner), the mode the owner
    /// chose (a guest).
    /// </summary>
    internal static List<string> GetRoomNews(CustomRoom before, CustomRoom now, ulong player)
    {
        var news = new List<string>();
        foreach (RoomPlayer other in now.Players.Where(other => other.SteamId != player && !other.IsBot && before.Players.All(old => old.SteamId != other.SteamId)))
        {
            news.Add($"{other.Name} entered the room");
        }
        foreach (RoomPlayer other in before.Players.Where(old => old.SteamId != player && !old.IsBot && now.Players.All(other => other.SteamId != old.SteamId)))
        {
            news.Add($"{other.Name} left the room");
        }

        bool isOwner = now.Owner == player;
        if (isOwner && before.Missing() != null && now.Missing() == null)
        {
            news.Add("You can start the match");
        }
        if (!isOwner && before.Mode != now.Mode)
        {
            news.Add($"The owner chose {now.Mode.Name}");
        }
        return news;
    }

    // ---- The list ----

    static void UpdateSearch(long now)
    {
        if (searchCall == 0)
            return;
        int? count = SteamService.TryGetLobbyListResult(searchCall);
        if (count is null && now - searchAtMs < CallTimeoutMs)
            return;
        searchCall = 0;

        var found = new List<RoomListing>();
        for (int index = 0; index < (count ?? 0); index++)
        {
            ulong room = SteamService.GetLobbyByIndex(index);
            if (room == 0 || room == lobby || IsAbandoned(room) || RoomMode.Find(SteamService.GetData(room, KeyMode)) is not { } mode)
                continue;
            int players = CountPeople(RoomTeams.Parse(SteamService.GetData(room, KeyTeams)));
            if (players < SizeOf(room, mode))
                found.Add(new RoomListing(room, CleanName(SteamService.GetData(room, KeyName)), mode, players, SizeOf(room, mode)));
        }
        Rooms = found;
        Log.Info($"[ROOM] search: {(count is null or < 0 ? "Steam did not answer" : $"{found.Count} room(s)")}");
        onSearched?.Invoke(found);
        onSearched = null;
    }

    // ---- Invites the player accepted in Steam ----

    static void ReadInvites()
    {
        while (SteamService.AcceptedInvites.TryDequeue(out string? text))
        {
            var invite = ReadInviteText(text);
            if (invite == null)
            {
                Log.Info($"[ROOM] an accepted Steam invite is not for a room ({text.Length} characters)");
                continue;
            }
            Log.Info($"[ROOM] Steam invite to room {invite.Value.Lobby} accepted");
            PlayerEventsModule.AddPlayerEvent(PlayerEventType.InviteAccepted);
            pendingInvite = invite;
            pendingInviteTold = false;
        }
    }

    /// <summary>
    /// The text a Steam invite carries: the room's lobby and the invite of the player who sent it.
    /// </summary>
    internal static string GetInviteText(ulong room, string invite)
    {
        return $"{InvitePrefix}{room},{invite}";
    }

    /// <summary>
    /// What GetInviteText wrote, null when the Steam invite is not for a room.
    /// </summary>
    internal static (ulong Lobby, string Token)? ReadInviteText(string text)
    {
        if (!text.StartsWith(InvitePrefix, StringComparison.Ordinal))
        {
            return null;
        }
        string[] parts = text[InvitePrefix.Length..].Split(',');
        if (parts.Length != 2 || !ulong.TryParse(parts[0], out ulong room))
        {
            return null;
        }
        return (room, parts[1]);
    }

    static void FollowInvite()
    {
        if (pendingInvite is not { } invite || step is Step.Creating or Step.Entering)
            return;

        if (step == Step.InRoom && lobby == invite.Lobby)
        {
            pendingInvite = null;
            return;
        }
        if (local is not { IsPlayerAtRoundtable: true } || MatchmakingModule.InMatch)
        {
            // Kept for later. At the title there is nobody to tell.
            if (local is not null && !pendingInviteTold)
                Tell("Invite accepted: you enter the room back at the Roundtable");
            pendingInviteTold |= local is not null;
            return;
        }

        pendingInvite = null;
        if (IsOwner && Current?.Players.Count(player => !player.IsBot) > 1)
        {
            Tell("Close your room first to accept the invite");
            return;
        }
        if (step == Step.InRoom)
            Exit("You left the room for another one");
        MatchmakingModule.StopForRoom();
        if (Join(invite.Lobby, invite.Token) is { } refused)
            Tell(refused);
    }

    // ---- Words ----

    static void Tell(string news)
    {
        LastNews = news;
        ToastRepository.ShowToast(news);
    }

    internal static string TeamName(int team) => $"Team {(char)('A' + team)}";

    internal static string NameOf(ulong player) => BotIds.IsBot(player) ? BotIds.GetName(player) : CleanName(SteamService.GetName(player));

    /// <summary>
    /// The game's texts read markup: a name never adds any.
    /// </summary>
    internal static string CleanName(string name)
    {
        name = new string([.. name.Select(c => c is '<' or '>' or '&' || char.IsControl(c) ? ' ' : c)]).Trim();
        return name == "" ? "Player" : name;
    }
}
