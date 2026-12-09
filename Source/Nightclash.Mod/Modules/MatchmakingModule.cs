using System.Runtime.InteropServices;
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
/// 4. Both games confirm the expected opponent is connected at the Roundtable. The host commits the start through the
///    queue lobby, then each game warps its local player straight to the arena.
/// 5. Back at the Roundtable after the match: each game leaves that match's lobby (the opponent was a stranger), the queue is idle.
/// This queue is Arena-only. Battle Royale will use the game's normal party-ready and expedition start flow.
/// The Steam queue can supply the roster for either mode, but the Arena warp and its recovery belong only to Arena.
/// The status is shown in toasts; the Commence dialog says what a press did (CommenceService).
/// </summary>
public static partial class MatchmakingModule
{
    const int Need = 2;

    // Queue lobby data. `proto` changes whenever this format changes, so different builds never meet.
    const string KeyTag = "nrpvp", KeyProto = "proto", KeyMode = "mode", KeyNeed = "need";
    const string KeyHost = "host", KeyRoster = "roster", KeyState = "state", KeyGameLobby = "sc_lobby";
    const string KeyArenaReady = "arena_ready", KeyArenaStart = "arena_start";
    const string KeyReentryPrepared = "reentry_prepared", KeyWarpGo = "warp_go";
    const string Proto = "cs3", Go = "go";
    static string QueueMode => legacyArena ? "arena1v1-legacy" : "arena1v1";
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

    const long ArenaReconnectMs = 15000;
    const long PrepareWarpTimeoutMs = 10000;
    const uint RoundtableMapId = 0x0A000000;
    const long LegacyDepartureTimeoutMs = 120000;
    const long LegacyReadyRetryMs = 5000;
    const int LegacyReadyAttempts = 3;

    enum Step { Off, Idle, Searching, Matched, Departing, PreparingWarp, Warping, InMatch, Returning }
    enum Call { None, Search, Create, Join }

    static Step step = Step.Off;

    internal static string DebugStatus => unavailable ? "Unavailable" : $"{step} (queue {lastMemberCount}/{Need})";
    internal static (ulong Queue, ulong Game) DebugLobbies => (queueLobby, gameLobby);

    /// <summary>
    /// The queue supplies the mode for the direct warp and the arena match.
    /// </summary>
    public static MatchMode MatchedMode => step is Step.Departing or Step.Warping or Step.InMatch ? MatchMode.Arena : MatchMode.None;
    // Arena can reach m18 before the game restores its multiplayer session. Rounds wait for both players.
    public static bool WaitingForArenaSession => step is Step.Warping or Step.Returning;

    static bool unavailable; // Steam's matchmaking is not there: Commence stays vanilla for this run
    static ulong ownId;
    static bool legacyArena;
    static long nextLegacyReadyAt;
    static int legacyReadyAttempts;
    static long legacyExpeditionAt;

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
    static long warpRequestedAtMs;
    static long arenaArrivalAtMs;
    static int warpPreparationResult;
    static bool guestPreparedPublished;
    static string? lastTransferSnapshot;
    static long nextTransferDumpAt;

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
                StartSearch(exeBase, local, legacy: false);
                break;
            case CommenceService.Request.StartLegacySearch:
                StartSearch(exeBase, local, legacy: true);
                break;
            case CommenceService.Request.StopSearch:
                StopSearch("Commence pressed again");
                ToastService.Show("Stopped searching");
                break;
        }

        long now = Environment.TickCount64;
        ArenaTransferDiagnostics.Update(exeBase, players, step == Step.Idle, now);

        if (step is Step.Departing or Step.PreparingWarp or Step.Warping or Step.Returning ||
            ArenaTransferDiagnostics.Enabled && (step is Step.Searching or Step.Matched ||
                legacyArena && step == Step.InMatch && now - legacyExpeditionAt < 30000))
            TraceArenaTransfer(exeBase, players, now, step.ToString());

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
                Match(exeBase, local, players, now);
                break;
            case Step.Departing:
                UpdateLegacyDeparture(exeBase, local, players, now);
                break;
            case Step.PreparingWarp:
                UpdateWarpPreparation(exeBase, local, players, now);
                break;
            case Step.Warping:
                CheckArenaEntry(exeBase, local, players, now);
                break;
            case Step.Returning:
                if (local is { IsPlayerAtRoundtable: true, MapId: RoundtableMapId })
                    MissMatch(exeBase, "the multiplayer session did not survive the arena warp");
                break;
            case Step.InMatch:
                if (local is { IsPlayerAtRoundtable: true })
                {
                    LeaveQueueLobby();
                    step = Step.Idle;
                    Log.Info("[MATCHMAKING] back at the Roundtable: the match is over, the queue is idle");
                    LeaveGameLobby(exeBase, "back from a matchmade match (the opponent is not a party member)");
                }
                break;
        }

        CommenceService.CurrentPhase = step switch
        {
            Step.Searching => CommenceService.Phase.Searching,
            Step.Matched or Step.Departing or Step.PreparingWarp or Step.Warping or Step.InMatch or Step.Returning => CommenceService.Phase.Matched,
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

    static void StartSearch(nint exeBase, Player? local, bool legacy)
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

        legacyArena = legacy;
        searchStartedAtMs = Environment.TickCount64;
        lastTransferSnapshot = null;
        nextTransferDumpAt = 0;
        step = Step.Searching;
        lastSearchMs = 0;
        lastMemberCount = 0;
        Log.Info($"[MATCHMAKING] searching ({QueueMode})");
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
        Log.Info($"[MATCHMAKING] MATCH READY: host {host} ({(host == ownId ? "this game" : "the opponent")}), opponent {opponent}");
        ToastService.Show("Opponent found! Starting the match...");
    }

    static void Match(nint exeBase, Player? local, List<Player> players, long now)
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
                }
                else if (lobbyJobTries < LobbyJobTries && now - lastLobbyJobMs >= LobbyJobEveryMs && !GameLobbyRepository.Read(exeBase).Held)
                {
                    lobbyJobTries++;
                    lastLobbyJobMs = now;
                    Log.Info($"[MATCHMAKING] host: asking the game for its lobby (try {lobbyJobTries})");
                    StartGameLobby(exeBase);
                }
            }

            if (gameLobby != 0 && !gameLobbyPublished && queueLobby != 0 &&
                SteamService.SetData(queueLobby, KeyGameLobby, gameLobby.ToString()))
            {
                gameLobbyPublished = true;
                Log.Info($"[MATCHMAKING] host: the game's lobby is {gameLobby}, published for the opponent");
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

        SessionRole role = SessionRepository.GetRole(exeBase);
        List<ulong> members = gameLobby == 0 ? [] : SteamService.GetMembers(gameLobby);
        bool opponentLoaded = players.Any(p => !p.IsLocalPlayer && p.SteamId == opponent);
        bool inSession = role == (isHost ? SessionRole.Host : SessionRole.Client);
        bool present = queueLobby != 0 && local is { IsPlayerAtRoundtable: true } &&
                       inSession && (legacyArena || SessionRepository.IsRoundtableProtocol(exeBase)) &&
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
            SteamService.SetMemberData(queueLobby, KeyArenaReady, present ? Go : "");
            guestReady = present;
        }

        // Both clients must see the party before the host signals the direct Arena warp.
        // The normal expedition flow coordinates departure through the game's own party-ready state.
        bool start = isHost
            ? present && SteamService.GetMemberData(queueLobby, opponent, KeyArenaReady) == Go &&
              SteamService.SetData(queueLobby, KeyArenaStart, Go)
            : queueLobby != 0 && SteamService.GetData(queueLobby, KeyArenaStart) == Go;
        if (start && present)
        {
            warpRequestedAtMs = now;
            lastTransferSnapshot = null;
            nextTransferDumpAt = 0;
            Log.Info($"[ARENA-TRANSFER] queue={queueLobby} gameLobby={gameLobby} local={ownId} host={host} opponent={opponent}");
            if (legacyArena)
            {
                step = Step.Departing;
                nextLegacyReadyAt = now;
                legacyReadyAttempts = 0;
                TraceArenaTransfer(exeBase, players, now, "legacy-start");
                ToastService.Show("Starting Legacy Arena");
                return;
            }

            step = Step.PreparingWarp;
            guestPreparedPublished = false;
            Volatile.Write(ref warpPreparationResult, 0);
            TraceArenaTransfer(exeBase, players, now, "before-reentry-prepare");
            ulong expectedOpponent = opponent;
            GameThreadService.Enqueue(() =>
            {
                if (Environment.TickCount64 - now >= PrepareWarpTimeoutMs)
                    return;

                try
                {
                    bool prepared = SessionRepository.PrepareArenaMapReentry(exeBase, isHost, ownId, expectedOpponent);
                    Volatile.Write(ref warpPreparationResult, prepared ? 1 : -1);
                }
                catch (Exception error)
                {
                    Log.Error($"[MATCHMAKING] native map reentry preparation failed: {error.Message}");
                    Volatile.Write(ref warpPreparationResult, -1);
                }
            });
            return;
        }

        if (now - matchedAtMs >= GiveUpAfterMs)
            MissMatch(exeBase, "both players did not connect at the Roundtable");
    }

    static void UpdateWarpPreparation(nint exeBase, Player? local, List<Player> players, long now)
    {
        int result = Volatile.Read(ref warpPreparationResult);
        if (result < 0 || now - warpRequestedAtMs >= PrepareWarpTimeoutMs)
        {
            MissMatch(exeBase, "the two players could not prepare the native map reentry together");
            return;
        }

        if (result == 0 || local is not { IsPlayerAtRoundtable: true, MapId: RoundtableMapId } ||
            !SessionRepository.IsMapReentryReady(exeBase))
            return;

        bool isHost = ownId == host;
        if (!isHost && !guestPreparedPublished)
        {
            SteamService.SetMemberData(queueLobby, KeyReentryPrepared, Go);
            guestPreparedPublished = true;
            Log.Info("[MATCHMAKING] guest prepared native map reentry");
        }

        bool warp = isHost
            ? SteamService.GetMemberData(queueLobby, opponent, KeyReentryPrepared) == Go &&
              SteamService.SetData(queueLobby, KeyWarpGo, Go)
            : SteamService.GetData(queueLobby, KeyWarpGo) == Go;
        if (!warp)
            return;

        warpRequestedAtMs = now;
        arenaArrivalAtMs = 0;
        TraceArenaTransfer(exeBase, players, now, "reentry-prepared");
        ArenaModule.BeginDirectEntry(exeBase, isHost, now);
        step = Step.Warping;
        TraceArenaTransfer(exeBase, players, now, "warp-armed");
        ToastService.Show("Entering the arena");
    }

    static void TraceArenaTransfer(nint exeBase, List<Player> players, long now, string phase)
    {
        long elapsed = now - (step is Step.Searching or Step.Matched ? searchStartedAtMs : warpRequestedAtMs);
        if (phase is "before-reentry-prepare" or "reentry-prepared" or "warp-armed")
            elapsed = now - warpRequestedAtMs;
        string snapshot = $"{phase} {ArenaTransferDiagnostics.Capture(exeBase, players)}";
        bool changed = snapshot != lastTransferSnapshot;
        if (changed)
        {
            lastTransferSnapshot = snapshot;
            Log.Info($"[ARENA-TRANSFER] +{elapsed} ms {snapshot}");
        }

        if (ArenaTransferDiagnostics.Enabled && (changed || now >= nextTransferDumpAt))
        {
            nextTransferDumpAt = now + ArenaTransferDiagnostics.DumpIntervalMs;
            ArenaTransferDiagnostics.LogRaw(exeBase, players, legacyArena ? "LEGACY" : "DIRECT", elapsed,
                $"{snapshot} step={step} queue={queueLobby} gameLobby={gameLobby} local={ownId} host={host} opponent={opponent}" +
                $" matchedAt={matchedAtMs} lobbyKnownAt={gameLobbyKnownAtMs} warpRequestedAt={warpRequestedAtMs} arenaArrivalAt={arenaArrivalAtMs}" +
                $" pendingCall={pendingKind}/{pendingCall} joinTarget={joinTarget} memberCount={lastMemberCount} lastSearchAt={lastSearchMs}" +
                $" lobbyJobTries={lobbyJobTries} inviteAttempts={inviteAttempts} inviteSent={inviteSent} guestReady={guestReady}" +
                $" legacyReadyAttempts={legacyReadyAttempts} arena={ArenaModule.DebugStatus} onSpawn={ArenaModule.OnSpawn}");
        }
    }

    // Both clients ready their own player through the native party flow. ArenaModule warps
    // the party only after the normal expedition load.
    static void UpdateLegacyDeparture(nint exeBase, Player? local, List<Player> players, long now)
    {
        if (local is { IsPlayerAtRoundtable: false, Team: TeamType.Coop } &&
            SessionRepository.GetRole(exeBase) != SessionRole.None)
        {
            legacyExpeditionAt = now;
            step = Step.InMatch;
            LeaveQueueLobby();
            Log.Info("[MATCHMAKING] Legacy Arena expedition loaded");
            return;
        }

        if (now - warpRequestedAtMs >= LegacyDepartureTimeoutMs && local is { IsPlayerAtRoundtable: true })
        {
            MissMatch(exeBase, "Legacy Arena expedition did not start");
            return;
        }

        if (legacyReadyAttempts >= LegacyReadyAttempts || now < nextLegacyReadyAt || local is not { IsPlayerAtRoundtable: true } ||
            !players.Any(p => !p.IsLocalPlayer && p.SteamId == opponent))
            return;

        nextLegacyReadyAt = now + LegacyReadyRetryMs;
        legacyReadyAttempts++;
        bool isHost = ownId == host;
        ulong expectedOpponent = opponent;
        GameThreadService.Enqueue(() =>
        {
            try
            {
                if (SessionRepository.GetRole(exeBase) != (isHost ? SessionRole.Host : SessionRole.Client))
                    return;

                List<Player> current = PlayerRepository.GetPlayers(exeBase, 0);
                if (!current.Any(p => p.IsLocalPlayer && p.IsPlayerAtRoundtable) ||
                    !current.Any(p => !p.IsLocalPlayer && p.SteamId == expectedOpponent))
                    return;

                GameLobbyRepository.MarkReady(exeBase, isHost, CommenceService.LegacyArenaCardRow);
                Log.Info("[MATCHMAKING] Legacy Arena native ready sent");
            }
            catch (Exception error)
            {
                Log.Error($"[MATCHMAKING] Legacy Arena native ready failed: {error.Message}");
            }
        });
    }

    // These checks cover the direct warp. The normal expedition transition owns its own session setup.
    static void CheckArenaEntry(nint exeBase, Player? local, List<Player> players, long now)
    {
        if (local is null)
            return;

        if (!local.IsInArena)
        {
            // Character type is already 0 during the reload while the map ID is still FFFFFFFF.
            // Wait for m10 before leaving the game lobby on a return initiated by Nightreign.
            if (local is { IsPlayerAtRoundtable: true, MapId: RoundtableMapId } &&
                (arenaArrivalAtMs != 0 || now - warpRequestedAtMs >= ArenaModule.EntryTimeoutMs))
            {
                ArenaModule.CancelDirectEntry(exeBase);
                MissMatch(exeBase, arenaArrivalAtMs != 0 ? "the game left the arena during entry" : "the arena warp timed out");
            }
            return;
        }

        if (arenaArrivalAtMs == 0)
        {
            arenaArrivalAtMs = now;
            Log.Info("[MATCHMAKING] arrived in the arena, waiting for the multiplayer session");
        }

        SessionRole role = SessionRepository.GetRole(exeBase);
        bool opponentPresent = players.Any(p => !p.IsLocalPlayer && p.SteamId == opponent);
        if (role != SessionRole.None && opponentPresent && ArenaModule.OnSpawn)
        {
            step = Step.InMatch;
            LeaveQueueLobby();
            Log.Info($"[MATCHMAKING] both players in the arena session ({role})");
            return;
        }

        if (now - warpRequestedAtMs < ArenaModule.EntryTimeoutMs &&
            (role != SessionRole.None && opponentPresent || now - arenaArrivalAtMs < ArenaReconnectMs))
            return;

        Log.Info($"[MATCHMAKING] arena entry failed (session role {role}, opponent present: {opponentPresent}, on spawn: {ArenaModule.OnSpawn})");
        ArenaModule.AbortDirectEntry(exeBase);
        step = Step.Returning;
        LeaveQueueLobby();
        ToastService.Show("Arena connection failed. Returning to the Roundtable");
    }

    static void MissMatch(nint exeBase, string reason)
    {
        Log.Info($"[MATCHMAKING] match missed: {reason}");
        LeaveQueueLobby();
        LeaveGameLobby(exeBase, reason);
        step = Step.Idle;
        ToastService.Show("Match missed: press Commence to search again");
    }

    /// <summary>
    /// Logs the game's lobby and session when they change. With a lobby held the Commence button takes the party path,
    /// which our Commence breakpoint never sees.
    /// </summary>
    static void LogLobbyState(nint exeBase)
    {
        (bool held, int members) = GameLobbyRepository.Read(exeBase);
        string state = $"game lobby {(held ? $"held, {members} member(s)" : "not held")}, session role {SessionRepository.GetRole(exeBase)}";
        if (state == lastLobbyState)
            return;
        lastLobbyState = state;
        Log.Info($"[MATCHMAKING] {state}");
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
