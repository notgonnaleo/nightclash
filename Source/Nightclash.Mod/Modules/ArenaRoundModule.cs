using Nightclash.Mod.Models;
using Nightclash.Mod.Services;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The rounds of an Arena match between two teams of any size (MatchTeams), first to RoundsToWin. Every game runs the same rules
/// on what it sees and acts only on its own player and screen, so all the games agree without talking:
/// - A player who goes down (HP 0) is out until the next round, whatever happens to their HP after that. Nobody dies in the
///   Arena: the down is held (the bleed-out stands still) and their own game stands them up again, as a revive would: under the
///   black screen at the round's end, or a moment after the fall when nobody of theirs fights on. A player who dies anyway comes
///   back with the game's own respawn (its loading waits cut). The round ends when every player of a
///   team is out: the local team = round lost, the rivals = round won, both at once = a draw (nobody scores, the round is played
///   again). The verdict waits VerdictAfterMs, so that two last hits at nearly the same time are a draw in every game, also in the
///   one that saw its own player fall first. It only counts once everyone was seen above 1 HP in this round.
/// - Out while a teammate fights on: the player watches them from the down (ArenaSpectateModule), so nobody sees them stand up.
///   A downed body that cannot be moved to the bench stands up where it is and watches from there.
/// - A player who leaves counts for nothing after GoneMs: the team plays on without them. A match with no rival left is won.
/// - A round lasts RoundLimitMs ("One minute left!" a minute before). Then the overtime: for up to OvertimeMs each game drains
///   its own player's HP (OvertimeDrainPerSecond of the maximum), so the first team down loses; none by then = the team with
///   more HP wins, the average of its players in percent of their maximum (closer than DrawWithin = a draw).
/// - The rune counter shows the round's seconds left (the real rune count comes back when the match is over).
/// - One ultimate per round: every round starts with the gauge full; once used it does not charge again until the next round.
/// - The level stays at 15 while the rounds are played (ArenaLoadoutModule.KeepArenaLevel).
/// - Between rounds the screen goes black (the player frozen), a player who is out waits until they are up again, the player goes back to
///   its spawn and the loadout is applied again (level 15, the used consumables back, HP / FP / flasks full; ArenaModule).
/// - Every round, the first too, starts together (ArenaStartModule): behind the black screen each game waits until all the others said
///   that their player is ready, so nobody sees another stand up or heal. Then the screen comes back with everyone frozen, a countdown
///   runs (3, 2, 1) and "Fight!" lets them go. A game that never says it is waited for WaitForReadyMs (the first round: WaitForEveryoneMs).
/// - From the moment a team is out until the next round's "Fight!" the player takes no damage (InvincibleFlag), so an
///   attack thrown at the end of a round cannot land in the next; after the last round it stays through the ending. The flag
///   is only ever ON in that window and never longer than MaxInvincibleMs: every tick checks it and turns it OFF otherwise.
/// - Once a side has RoundsToWin the last reset still runs, then each game plays its own ending (WinFlag / LoseFlag: the player
///   frozen, the victory or failure banner, 10 s later the expedition result and the way back to the Roundtable).
/// The messages ("Round 1: 3", "Fight!", "Round 1: you won (1-0)", ...) are the game's toasts (ToastRepository.ShowToast).
/// A Free-for-All (Leonardo 2026-12-04, PROJECT_SCOPE Arena 1b) plays the same rounds with everyone alone: the round ends when one
/// player (or nobody, a draw) is left standing, and that player won it; a player out earlier watches the ones still standing. The
/// overtime's end goes to the standing player with the most HP in percent (two within DrawWithin of the top = a draw). Each
/// player's rounds are counted by Steam id, the same in every game, and the first to RoundsToWin takes the match.
/// </summary>
public static class ArenaRoundModule
{
    public const int RoundsToWin = 2;

    /// <summary>
    /// A player at this HP or less is out of the round: down or dead.
    /// </summary>
    const uint BeatenHp = 0;

    /// <summary>
    /// The round clock: the limit, the warning before it, the overtime after it and its HP drain.
    /// </summary>
    const long RoundLimitMs = 180000;
    const long WarnLeftMs = 60000;
    const long OvertimeMs = 60000;
    const float OvertimeDrainPerSecond = 0.02f; // of the maximum HP: a full bar lasts 50 s
    const long DrainEveryMs = 250;

    /// <summary>
    /// From a team being out to the verdict: longer than a fall takes to reach the other games and back. Nobody can be hurt meanwhile.
    /// </summary>
    const long VerdictAfterMs = 600;

    /// <summary>
    /// A player not seen for this long has left the match.
    /// </summary>
    const long GoneMs = 10000;

    /// <summary>
    /// The first round waits this long for every player of the match to be here and ready, then starts with who is. With no rival to
    /// fight the screen comes back meanwhile. The later rounds, with everyone loaded, wait WaitForReadyMs.
    /// </summary>
    const long WaitForEveryoneMs = 30000;
    const long WaitForReadyMs = 15000;

    /// <summary>
    /// HP fractions closer than this are a draw when the overtime ends with both teams still up.
    /// </summary>
    const float DrawWithin = 0.005f;

    /// <summary>
    /// A gauge at this share of the needed charge or more is full.
    /// </summary>
    const float UltimateFullWithin = 0.999f;

    /// <summary>
    /// From the end of a round: everyone sees the result (the banners, the fallen player on the ground) for BlackScreenAfterMs, then
    /// the screen goes black on every game, then the player goes back to its spawn.
    /// </summary>
    const long BlackScreenAfterMs = 5000;
    const long ReturnToSpawnAfterMs = 6500;

    /// <summary>
    /// A player who goes down while a teammate fights on sees "YOU DIED" this long before they start watching that teammate.
    /// </summary>
    const long DeathBannerMs = 2500;

    /// <summary>
    /// The invincibility between rounds is never held longer than this from the end of a round, nor from the start of a countdown.
    /// </summary>
    const long MaxInvincibleMs = 30000;

    enum Step
    {
        Off,              // not in an Arena match, or the entry is not over yet
        WaitingForReady,  // on the spawn behind the black screen: waiting for every player to be ready
        Countdown,        // everyone ready: the screen is back, the player frozen, 3, 2, 1
        Fighting,         // a round is on
        RoundOver,        // the round is decided: black screen, then back to the spawns
        ReturningToSpawn, // waiting for ArenaModule to put the player on its spawn
        MatchOver,        // a side has RoundsToWin: the ending plays
    }

    internal enum Outcome { Won, Lost, Draw }

    static Step step = Step.Off;

    /// <summary>
    /// Rounds won by the local player's side, and the most any rival side has won (in a Free-for-All: the best of ffaWins).
    /// </summary>
    static int localWins, rivalWins;

    /// <summary>
    /// Rounds the local player's side won in this Arena match.
    /// </summary>
    public static int LocalWins => localWins;

    /// <summary>
    /// A Free-for-All: every other player is a side of their own, and the rounds each has won, by Steam id.
    /// </summary>
    static bool freeForAll;
    static readonly Dictionary<ulong, int> ffaWins = [];

    /// <summary>
    /// Rounds that somebody won (a draw is played again and does not count).
    /// </summary>
    static int roundsDecided;

    /// <summary>
    /// Rounds started in this match, a draw's replay too: the round our API is told (CurrentRound).
    /// </summary>
    static int roundsPlayed;

    /// <summary>
    /// The match is decided and its ending plays: the players go back to the Roundtable, not all at the same moment.
    /// </summary>
    internal static bool IsMatchOver => step == Step.MatchOver;

    internal static string DebugStatus => step == Step.Off
        ? step.ToString()
        : $"{step}  {localWins}-{rivalWins}  ({ClockSeconds(Environment.TickCount64)}s)";
    static bool everyoneSeenUp; // every player above BeatenHp since this round started
    static long waitingSinceMs; // on the spawn, waiting for every player to be ready
    static bool screenBackAlone; // no rival came to the first round in time: the screen is back meanwhile
    static long countdownSinceMs;
    static int countdownShown; // the last number shown

    /// <summary>
    /// Another player of this match, by session id, as this game last saw them.
    /// </summary>
    internal sealed class Fighter
    {
        public ulong SteamId;
        public bool IsTeammate;
        public bool IsOut; // was down or dead in this round
        public bool IsUp; // above BeatenHp now
        public float Health; // of their maximum
        public long LastSeenMs;
    }

    static readonly Dictionary<ulong, Fighter> fighters = [];
    static bool localOut;
    static long localOutAtMs;
    static bool localBack; // out, and up again since (stood up, or the game's respawn after a death)
    static bool backLateLogged;
    static long localDownSinceMs; // the local player is down since, 0 = not down
    static long localZeroSinceMs; // HP 0 outside a down since, 0 = not: a death once it lasts
    static bool standUpFailed; // the stand-up did not work: the down runs out and the game's respawn brings them back
    static long standUpAskedMs; // the stand-up was asked since, 0 = not yet
    static bool guardingRevives; // ReviveGuardService is on for the local player
    static bool downSpectateFailed; // the downed body did not reach the bench this round: they stand up first, then watch
    static bool rivalsCame; // since the match started
    static long fightSinceMs; // when this round started ("Fight!")
    static long teamOutSinceMs; // a team is out and the verdict waits, 0 = both teams fight
    static bool warned, overtimeSaid;
    static long lastDrainMs;
    static uint clockAtRoundEnd; // the seconds the clock showed when the round ended, held until the reset
    static long roundOverAtMs;
    static bool screenBlack;
    static long invincibleSinceMs; // when the invincible flag was seen ON, 0 = it is OFF

    // The rune counter shows the clock: whose rune count it was (the character and the world it was loaded in) and the count
    // from before the first write, null = not shown.
    static (ulong Handle, long WorldId, uint Runes)? savedRunes;

    // One ultimate per round: seen full this round, and the lowest charge since it was used (null = not used yet).
    static bool ultimateSeenFull;
    static float? ultimateLowSinceUsed;

    public static void Update(GameSnapshot snapshot)
    {
        List<Player> players = snapshot.Players;
        Player? local = snapshot.Local;
        if (local is null)
            return; // title screen or loading

        if (local.IsPlayerAtRoundtable || !MatchModeModule.Current.IsArena())
        {
            if (step != Step.Off)
                Stop();
            // Never leave the player immortal or invincible outside a match (the flags are saved with the game, so also after a quit).
            // In a Battle Royale match the BR modules hold them (the winner's immortality, the respawn's invincibility) and clear
            // them themselves; back at the Roundtable this cleans up anyway.
            bool battleRoyaleMatch = MatchModeModule.Current == MatchMode.BattleRoyale && !local.IsPlayerAtRoundtable;
            if (!battleRoyaleMatch)
            {
                TurnOff(GameFlags.Arena.ImmortalFlag, "immortal");
                TurnOff(GameFlags.Arena.InvincibleFlag, "invincible");
                TurnOff(GameFlags.Arena.DeathBannerFlag, "death banner");
                TurnOff(GameFlags.Arena.RoundWonBannerFlag, "round won banner");
                StopGuardingRevives();
            }
            invincibleSinceMs = 0;
            ArenaStartModule.Reset();
            ArenaSpectateModule.Stop();
            ArenaLoadoutModule.StopKeepingArenaLevel();
            ResetUltimate();
            savedRunes = null; // a new character or world: the old rune count belongs to the old one
            return;
        }

        long now = Environment.TickCount64;
        List<Player> rivals = [.. players.Where(MatchTeams.IsRival)];
        List<Player> team = [.. players.Where(MatchTeams.IsTeammate)];
        LimitInvincibility(now);

        switch (step)
        {
            case Step.Off:
                if (!ArenaModule.OnSpawn || ArenaLoadoutModule.IsArenaLoadoutPending)
                    return;
                localWins = rivalWins = roundsDecided = roundsPlayed = 0;
                freeForAll = MatchModeModule.Current == MatchMode.FreeForAll;
                ffaWins.Clear();
                fighters.Clear();
                rivalsCame = false;
                Log.Info($"[ROUND] {(freeForAll ? "Free-for-All" : "Arena")} match started (first to {RoundsToWin})");
                WaitForReady(now);
                break;

            case Step.WaitingForReady:
                UpdateWaitingForReady(local, rivals, team, now);
                break;

            case Step.Countdown:
                UpdateCountdown(now);
                break;

            case Step.Fighting:
                Watch(rivals, team, now);
                Fight(local, rivals, now);
                UpdateLocalOut(local, now);
                GuardRevives(local, rivals);
                if (localOut)
                    Spectate(local, freeForAll ? rivals : team);
                break;

            case Step.RoundOver:
                UpdateLocalOut(local, now);
                GuardRevives(local, rivals);
                if (ArenaSpectateModule.IsOn)
                    Spectate(local, freeForAll ? rivals : team);
                if (!screenBlack && now - roundOverAtMs >= BlackScreenAfterMs)
                {
                    EventFlagRepository.UpdateFlag(GameFlags.Arena.BlackScreenFlag, true);
                    screenBlack = true;
                }
                if (localOut && !localBack)
                {
                    if (screenBlack && ArenaSpectateModule.IsOn)
                    {
                        ArenaSpectateModule.Stop(); // a downed watcher stands up under the black screen
                    }
                    WaitUntilBack(now);
                    break;
                }
                if (now - roundOverAtMs >= ReturnToSpawnAfterMs)
                {
                    if (localOut)
                    {
                        // A stand-up or the game's respawn may have brought the screen back: black again before the move.
                        EventFlagRepository.UpdateFlag(GameFlags.Arena.BlackScreenFlag, true);
                    }
                    ArenaSpectateModule.Stop();
                    ArenaModule.ReturnToSpawn(local);
                    ResetUltimate();
                    step = Step.ReturningToSpawn;
                }
                break;

            case Step.ReturningToSpawn:
                if (!ArenaModule.OnSpawn || ArenaLoadoutModule.IsArenaLoadoutPending)
                    break;

                WaitForReady(now);
                break;

            case Step.MatchOver:
                break;
        }

        bool inPlay = step is not (Step.Off or Step.MatchOver);
        ShowClock(local, snapshot.WorldId, inPlay ? ClockSeconds(now) : null);
        if (inPlay)
        {
            ArenaLoadoutModule.KeepArenaLevel(local);
            OneUltimatePerRound(local);
        }
        else
        {
            ArenaLoadoutModule.StopKeepingArenaLevel();
            ResetUltimate();
        }
    }

    /// <summary>
    /// The player stands on its spawn behind the black screen: from now on this game waits for the others.
    /// </summary>
    private static void WaitForReady(long now)
    {
        waitingSinceMs = now;
        screenBackAlone = false;
        step = Step.WaitingForReady;
    }

    /// <summary>
    /// Waiting for every player to be ready: then the countdown, or the ending when the match is decided.
    /// </summary>
    private static void UpdateWaitingForReady(Player local, List<Player> rivals, List<Player> team, long now)
    {
        List<Player> others = [.. rivals, .. team];
        long waited = now - waitingSinceMs;
        long limit = WaitForReadyMs;

        if (roundsPlayed == 0 && MatchmakingModule.MatchedMode.IsArena())
        {
            limit = WaitForEveryoneMs;
            int here = 1 + others.Count;
            int expected = MatchTeams.PlayerCount ?? 2;
            if (!CanStartFirstRound(rivals, here, expected, waited))
            {
                if (waited >= WaitForEveryoneMs && !screenBackAlone)
                {
                    screenBackAlone = true;
                    EventFlagRepository.UpdateFlag(GameFlags.Arena.FadeInFlag, true);
                    Log.Info($"[ROUND] no rival to fight after {WaitForEveryoneMs / 1000} s: screen back, still waiting");
                    ToastRepository.ShowToast("Waiting for the other players");
                }
                return;
            }
            if (screenBackAlone)
            {
                // The player walked around meanwhile: black again, and back to the spawn as between two rounds.
                EventFlagRepository.UpdateFlag(GameFlags.Arena.BlackScreenFlag, true);
                ArenaModule.ReturnToSpawn(local);
                step = Step.ReturningToSpawn;
                return;
            }
            if (here < expected && waited >= WaitForEveryoneMs)
            {
                Log.Info($"[ROUND] only {here} of {expected} players after {WaitForEveryoneMs / 1000} s: starting without the others");
            }
        }

        List<Player> notReady = ArenaStartModule.GetPlayersNotReady(local, others, roundsPlayed + 1, now);
        if (notReady.Count > 0 && waited < limit)
        {
            return;
        }
        if (notReady.Count > 0)
        {
            string names = string.Join(", ", notReady.Select(player => player.IsLocalPlayer ? "this player" : player.SteamId.ToString()));
            Log.Error($"[ROUND] not ready after {limit / 1000} s: {names}. Going on anyway");
        }
        else
        {
            Log.Info($"[ROUND] everyone ready after {waited} ms");
        }

        if (IsMatchDecided(localWins, rivalWins))
        {
            EndMatch();
            return;
        }

        Log.Info("[ROUND] screen back, the countdown starts");
        ProtectPlayer(now);
        EventFlagRepository.UpdateFlag(GameFlags.Arena.FreezeFlag, true); // the screen back, the player still frozen
        countdownSinceMs = now;
        countdownShown = 0;
        step = Step.Countdown;
    }

    /// <summary>
    /// 3, 2, 1, then the player can move and the round is on.
    /// </summary>
    private static void UpdateCountdown(long now)
    {
        int count = ArenaStartModule.GetCountdown(now - countdownSinceMs);
        if (count == 0)
        {
            EventFlagRepository.UpdateFlag(GameFlags.Arena.FadeInFlag, true); // the screen is clear already: this lets the player go
            StartRound(now);
            return;
        }
        if (count != countdownShown)
        {
            ToastRepository.ShowToast(countdownShown == 0 ? $"Round {RoundNumber()}: {count}" : $"{count}");
            countdownShown = count;
        }
    }

    /// <summary>
    /// A side has RoundsToWin: this game plays its own ending, which also brings the screen back.
    /// </summary>
    private static void EndMatch()
    {
        bool won = localWins > rivalWins;
        uint endingFlag = won ? GameFlags.Arena.WinFlag : GameFlags.Arena.LoseFlag;
        MatchReportModule.AddMatchEvent(MatchEventType.MatchEnded, null, null, won ? SideSteamIds(true) : MatchWinners(), null);
        EventFlagRepository.UpdateFlag(endingFlag, true);
        step = Step.MatchOver;
        Log.Info($"[ROUND] match over: {(won ? "WON" : "LOST")} {localWins}-{rivalWins}, ending flag {endingFlag} ON");

        ulong winner = ffaWins.FirstOrDefault(entry => entry.Value >= RoundsToWin).Key;
        if (freeForAll && !won && winner != 0)
        {
            ToastRepository.ShowToast($"{ShortName(winner)} wins the match");
        }
    }

    /// <summary>
    /// Takes note of the other players: a short gap in what this game sees is no leave.
    /// </summary>
    static void Watch(List<Player> rivals, List<Player> team, long now)
    {
        rivalsCame |= rivals.Count > 0;
        foreach (Player player in (Player[])[.. rivals, .. team])
        {
            if (!fighters.TryGetValue(player.SessionId, out Fighter? fighter))
                fighters[player.SessionId] = fighter = new Fighter();
            fighter.SteamId = player.SteamId;
            fighter.IsTeammate = MatchTeams.IsTeammate(player);
            fighter.LastSeenMs = now;
            fighter.IsUp = player.HealthPoints > BeatenHp;
            fighter.Health = (float)player.HealthPoints / Math.Max(1u, player.MaxHealthPoints);
            if (everyoneSeenUp && !fighter.IsOut && !fighter.IsUp)
            {
                fighter.IsOut = true;
                Log.Info($"[ROUND] {(fighter.IsTeammate ? "teammate" : "rival")} {player.SessionId:X} is out of the round");
            }
        }
        foreach ((ulong id, Fighter fighter) in fighters.Where(entry => HasLeft(entry.Value, now)).ToList())
        {
            fighters.Remove(id);
            MatchReportModule.AddMatchEvent(MatchEventType.PlayerLeft, roundsPlayed, fighter.SteamId, null, null);
            Log.Info($"[ROUND] {(fighter.IsTeammate ? "teammate" : "rival")} {id:X} not seen for {GoneMs / 1000} s: left the match");
        }
    }

    /// <summary>
    /// The local player is out: watches the team, which still fights or fought until a moment ago (in a Free-for-All `team` is
    /// every other player, so they watch whoever still stands).
    /// </summary>
    private static void Spectate(Player local, List<Player> team)
    {
        List<Player> standing = [.. team.Where(player => fighters.TryGetValue(player.SessionId, out Fighter? fighter) && !fighter.IsOut)];
        if (!ArenaSpectateModule.IsOn)
        {
            bool downed = local.CombatState == 1 && !downSpectateFailed;
            long now = Environment.TickCount64;
            if (step != Step.Fighting || standing.Count == 0 || (!localBack && !downed) || now - localOutAtMs < DeathBannerMs)
                return;
            ArenaSpectateModule.Start(freeForAll ? "the players still standing" : "your team");
        }
        ArenaSpectateModule.Update(local, team, standing);

        if (ArenaSpectateModule.IsStuck && !localBack && !downSpectateFailed)
        {
            downSpectateFailed = true;
            ArenaSpectateModule.Stop();
            Log.Info("[ROUND] the downed body did not reach the bench: the player stands up first, then watches");
        }
    }

    /// <summary>
    /// A round is on: who is out, the warning, the overtime with its drain and its HP judgement.
    /// </summary>
    private static void Fight(Player local, List<Player> rivals, long now)
    {
        Fighter[] team = [.. fighters.Values.Where(fighter => fighter.IsTeammate)];
        Fighter[] against = [.. fighters.Values.Where(fighter => !fighter.IsTeammate)];
        if (against.Length == 0)
        {
            // Nobody ever came (a match without matchmaking): wait. Everyone left: GoneMs is over, the match is won.
            if (EveryRivalLeft(rivalsCame, against))
            {
                WinWithoutRivals(now);
            }
            return;
        }

        if (!everyoneSeenUp)
        {
            // After a reset the others' HP reaches this game a moment later: wait until everyone is really up.
            if (local.HealthPoints > BeatenHp && fighters.Values.All(fighter => fighter.IsUp))
            {
                everyoneSeenUp = true;
                Log.Info($"[ROUND] round {RoundNumber()}: everyone up ({1 + team.Length} against {against.Length}), fight");
            }
            return;
        }

        long fought = now - fightSinceMs;
        bool overtime = fought >= RoundLimitMs;
        if (!localOut && local.HealthPoints <= BeatenHp)
        {
            localOut = true;
            localOutAtMs = now;
            EventFlagRepository.UpdateFlag(GameFlags.Arena.DeathBannerFlag, true);
            Log.Info("[ROUND] the local player is out of the round: YOU DIED");
            // The killfeed: the loser's game reports it, as in a Battle Royale. Who the overtime takes out is no kill.
            if (!overtime)
                KillFeedModule.ReportArenaKill(local, KillerOf(local, rivals));
            else
                MatchReportModule.AddCombatEvent(CombatEventType.Died, null);
        }

        if ((freeForAll ? FreeForAllDecided(localOut, against) : TeamsDecided(localOut, team, against)) is { } decided)
        {
            if (teamOutSinceMs == 0)
            {
                teamOutSinceMs = now;
                ProtectPlayer(now);
            }
            if (!IsVerdictDue(teamOutSinceMs, now))
            {
                return;
            }
            EndRound(decided.Outcome, timed: overtime, now, decided.Winner);
            return;
        }

        if (!overtime)
        {
            if (!warned && fought >= RoundLimitMs - WarnLeftMs)
            {
                warned = true;
                ToastRepository.ShowToast("One minute left!");
            }
            return;
        }

        if (!overtimeSaid)
        {
            overtimeSaid = true;
            lastDrainMs = now;
            ToastRepository.ShowToast("Overtime! HP drains until someone falls");
            Log.Info("[ROUND] overtime: HP drains");
        }

        if (fought >= RoundLimitMs + OvertimeMs)
        {
            // No team fell in the overtime: the one with more HP wins.
            float own = localOut ? 0f : (float)local.HealthPoints / Math.Max(1u, local.MaxHealthPoints);
            if (freeForAll)
            {
                (Outcome judged, ulong winner) = JudgeFreeForAll(localOut, own, against);
                EndRound(judged, timed: true, now, winner);
                return;
            }
            EndRound(JudgeTeams(own, team, against), timed: true, now);
            return;
        }

        // Drain this game's own player down to 0 HP: they go down and are out.
        long elapsed = now - lastDrainMs;
        if (localOut || elapsed < DrainEveryMs)
            return;
        lastDrainMs = now;
        uint drained = GetDrainedHealthPoints(local, elapsed);
        PlayerRepository.UpdateCurrentHealthPoints(local, (int)drained - (int)local.HealthPoints);
    }

    /// <summary>
    /// The first round of a found match starts: every rival here is marked as one, and everyone came or WaitForEveryoneMs is over.
    /// `here` and `expected`: how many players of the match are here, the local one too, and how many it has.
    /// </summary>
    internal static bool CanStartFirstRound(List<Player> rivals, int here, int expected, long waitedMs)
    {
        if (rivals.Count == 0 || rivals.Any(rival => rival.Team != TeamType.Indiscriminate))
        {
            return false;
        }
        return here >= expected || waitedMs >= WaitForEveryoneMs;
    }

    /// <summary>
    /// The HP the overtime leaves the player after this long: at least 1 less, never below 0.
    /// </summary>
    internal static uint GetDrainedHealthPoints(Player player, long elapsedMs)
    {
        uint take = (uint)Math.Max(1, Math.Round(player.MaxHealthPoints * OvertimeDrainPerSecond * elapsedMs / 1000.0));
        return player.HealthPoints > take ? player.HealthPoints - take : 0;
    }

    static float HealthLeft(Fighter fighter) => fighter.IsOut ? 0f : fighter.Health;

    /// <summary>
    /// The local player is out: a down is held (the bleed-out stands still). While they watch from the down nothing else happens;
    /// otherwise, from StandUpAfterMs after the fall, this game stands them up the way a revive does (the revive bar at 0). A stand-up
    /// that does not work in StandUpGiveUpMs lets the down run out: the game's respawn then brings them back (its loading waits cut).
    /// Any later down of an out player is held and stood up the same way.
    /// </summary>
    private static void UpdateLocalOut(Player local, long now)
    {
        const long StandUpAfterMs = 3000; // the fall and "YOU DIED" play first
        const long StandUpGiveUpMs = 6000;
        const float HoldSeconds = 1f; // the bleed-out stands still this long, set again every tick
        const float BleedOutNow = 0.05f; // 0 might not count as running out
        const long DeathAfterMs = 800; // HP 0 outside a down this long = a death (a down follows HP 0 within 100 ms)

        if (!localOut)
        {
            return;
        }

        if (local.CombatState == 1)
        {
            localZeroSinceMs = 0;
            if (localDownSinceMs == 0)
            {
                localDownSinceMs = now;
            }

            if (standUpFailed || (standUpAskedMs != 0 && now - standUpAskedMs >= StandUpGiveUpMs))
            {
                if (!standUpFailed)
                {
                    standUpFailed = true;
                    Log.Error($"[ROUND] the local player did not stand up in {StandUpGiveUpMs / 1000} s: the down runs out, the game's respawn brings them back");
                }
                DownedRepository.UpdateBleedOutPause(local, 0f);
                DownedRepository.UpdateBleedOutClock(local, BleedOutNow);
                return;
            }

            DownedRepository.UpdateBleedOutPause(local, HoldSeconds);
            // During the round only when the downed body could not go to the bench; at the round's end only under the black screen.
            if (!ArenaSpectateModule.IsOn && now - localDownSinceMs >= StandUpAfterMs && (step == Step.Fighting || screenBlack))
            {
                if (standUpAskedMs == 0)
                {
                    standUpAskedMs = now;
                }
                StopGuardingRevives(); // the guard would stop this stand-up too: with no reviver the game names the last attacker
                DownedRepository.UpdateReviveBar(local, 0f);
            }
            return;
        }
        localDownSinceMs = 0;
        standUpAskedMs = 0;

        if (local.HealthPoints == 0)
        {
            if (localZeroSinceMs == 0)
            {
                localZeroSinceMs = now;
            }
            return;
        }

        bool died = localZeroSinceMs != 0 && now - localZeroSinceMs >= DeathAfterMs;
        localZeroSinceMs = 0;
        if (localBack || local.CombatState != 0)
        {
            return; // already back, or still getting up (state 2)
        }

        localBack = true;
        if (died)
        {
            RespawnRepository.SkipLoadingWaits();
            Log.Info("[ROUND] the game's respawn brought the local player back: its loading waits are cut");
        }
        else
        {
            Log.Info("[ROUND] the local player stood up");
        }
    }

    /// <summary>
    /// Every tick of a round: nobody revives the local player, as in a Battle Royale match without a teammate (ReviveGuardService:
    /// a rival's hit on a downed player is the game's rescue). Revives are not part of the Arena, so a teammate does not revive
    /// either. Off once this game stands the player up itself.
    /// </summary>
    private static void GuardRevives(Player local, List<Player> rivals)
    {
        if (standUpAskedMs != 0 || localBack)
        {
            StopGuardingRevives();
            return;
        }
        ReviveGuardService.GuardDownedPlayer(local, [.. rivals.Select(rival => rival.Handle)], hasTeammate: false);
        guardingRevives = true;
    }

    private static void StopGuardingRevives()
    {
        if (guardingRevives)
        {
            ReviveGuardService.StopGuarding();
            guardingRevives = false;
        }
    }

    /// <summary>
    /// The round is over and the local player is not up yet: the move back to the spawn waits for them.
    /// </summary>
    private static void WaitUntilBack(long now)
    {
        const long LateAfterMs = 30000;

        if (backLateLogged || now - roundOverAtMs < LateAfterMs)
        {
            return;
        }
        backLateLogged = true;
        Log.Error($"[ROUND] the local player is still not up {LateAfterMs / 1000} s after the round ended");
    }

    /// <summary>
    /// Not seen for GoneMs: this player left the match.
    /// </summary>
    internal static bool HasLeft(Fighter fighter, long now)
    {
        return now - fighter.LastSeenMs >= GoneMs;
    }

    /// <summary>
    /// There were rivals in this match and none is left. False while nobody came yet.
    /// </summary>
    internal static bool EveryRivalLeft(bool rivalsCame, Fighter[] against)
    {
        return rivalsCame && against.Length == 0;
    }

    /// <summary>
    /// The verdict waits VerdictAfterMs after a side is out: the other side may still fall in that time, and it is a draw.
    /// </summary>
    internal static bool IsVerdictDue(long teamOutSinceMs, long now)
    {
        return now - teamOutSinceMs >= VerdictAfterMs;
    }

    /// <summary>
    /// The rounds each side has won after a round with this outcome: a draw gives nobody a round.
    /// </summary>
    internal static (int LocalWins, int RivalWins) GetScoreAfter(Outcome outcome, int localWins, int rivalWins)
    {
        return outcome switch
        {
            Outcome.Won => (localWins + 1, rivalWins),
            Outcome.Lost => (localWins, rivalWins + 1),
            _ => (localWins, rivalWins),
        };
    }

    /// <summary>
    /// A side has won RoundsToWin rounds.
    /// </summary>
    internal static bool IsMatchDecided(int localWins, int rivalWins)
    {
        return localWins >= RoundsToWin || rivalWins >= RoundsToWin;
    }

    /// <summary>
    /// Two teams: the round is decided once every player of a team is out (both at once = a draw); null while both fight.
    /// `isLocalOut`: the local player, who is not in `team`, is out.
    /// </summary>
    internal static (Outcome Outcome, ulong Winner)? TeamsDecided(bool isLocalOut, Fighter[] team, Fighter[] against)
    {
        bool teamOut = isLocalOut && team.All(fighter => fighter.IsOut);
        bool rivalsOut = against.All(fighter => fighter.IsOut);
        if (!teamOut && !rivalsOut)
            return null;
        return (teamOut && rivalsOut ? Outcome.Draw : rivalsOut ? Outcome.Won : Outcome.Lost, 0);
    }

    /// <summary>
    /// A Free-for-All: the round is decided once one player or nobody stands; that player won it (0 = the local player or nobody).
    /// Null while two or more stand.
    /// </summary>
    internal static (Outcome Outcome, ulong Winner)? FreeForAllDecided(bool isLocalOut, Fighter[] against)
    {
        Fighter[] standing = [.. against.Where(fighter => !fighter.IsOut)];
        int count = standing.Length + (isLocalOut ? 0 : 1);
        if (count > 1)
            return null;
        return !isLocalOut ? (Outcome.Won, 0) : standing.Length == 1 ? (Outcome.Lost, standing[0].SteamId) : (Outcome.Draw, 0);
    }

    /// <summary>
    /// The overtime is over with both teams standing: the team with more HP wins, the average of its players in percent of their
    /// maximum (closer than DrawWithin = a draw). `own`: the local player's share (0 when out).
    /// </summary>
    internal static Outcome JudgeTeams(float own, Fighter[] team, Fighter[] against)
    {
        float localShare = team.Select(HealthLeft).Append(own).Average();
        float rivalShare = against.Average(HealthLeft);
        Log.Info($"[ROUND] overtime over: HP {localShare:P1} / {rivalShare:P1}");
        if (Math.Abs(localShare - rivalShare) < DrawWithin)
        {
            return Outcome.Draw;
        }
        return localShare > rivalShare ? Outcome.Won : Outcome.Lost;
    }

    /// <summary>
    /// A Free-for-All's overtime is over with two or more standing: the one with the most HP in percent of their maximum won the
    /// round; a second one within DrawWithin of the top makes it a draw. `own`: the local player's share (0 when out).
    /// </summary>
    internal static (Outcome Outcome, ulong Winner) JudgeFreeForAll(bool isLocalOut, float own, Fighter[] against)
    {
        var shares = against.Where(fighter => !fighter.IsOut).Select(fighter => (fighter.SteamId, Share: fighter.Health)).ToList();
        if (!isLocalOut)
            shares.Add((0, own));
        shares.Sort((a, b) => b.Share.CompareTo(a.Share));
        Log.Info($"[ROUND] overtime over: HP {string.Join(", ", shares.Select(entry => $"{(entry.SteamId == 0 ? "this player" : entry.SteamId.ToString())} {entry.Share:P1}"))}");
        if (shares.Count == 0 || (shares.Count > 1 && shares[0].Share - shares[1].Share < DrawWithin))
            return (Outcome.Draw, 0);
        return shares[0].SteamId == 0 ? (Outcome.Won, 0) : (Outcome.Lost, shares[0].SteamId);
    }

    /// <summary>
    /// The rival whose hit was the last one, else the only rival there is, else nobody: the feed then names no killer.
    /// </summary>
    internal static Player? KillerOf(Player local, List<Player> rivals)
    {
        ulong? attacker = local.LastAttacker;
        return rivals.FirstOrDefault(rival => rival.Handle == attacker) ?? (rivals.Count == 1 ? rivals[0] : null);
    }

    static void WinWithoutRivals(long now)
    {
        localWins = RoundsToWin;
        Log.Info("[ROUND] no rival left: the match is won");
        ToastRepository.ShowToast("Every rival left: you win!");
        StopRound(now);
    }

    static void StartRound(long now)
    {
        everyoneSeenUp = localOut = localBack = backLateLogged = standUpFailed = downSpectateFailed = false;
        localDownSinceMs = localZeroSinceMs = standUpAskedMs = 0;
        teamOutSinceMs = 0;
        RespawnRepository.WaitForLoadingAgain(); // the cut waits were only for the last respawn
        foreach (Fighter fighter in fighters.Values)
        {
            fighter.IsOut = false;
            fighter.LastSeenMs = now; // nobody was looked at during the reset
        }
        screenBlack = false;
        warned = overtimeSaid = false;
        ResetUltimate(); // the loadout was just applied: the gauge is filled for this round from here
        fightSinceMs = now;
        step = Step.Fighting;
        roundsPlayed++;
        Log.Info($"[ROUND] round {RoundNumber()} starts, score {localWins}-{rivalWins} (this player first)");
        ToastRepository.ShowToast("Fight!");
    }

    /// <summary>
    /// The fight is over: an attack still on its way must not count, not now and not in the next round.
    /// </summary>
    static void ProtectPlayer(long now)
    {
        EventFlagRepository.UpdateFlag(GameFlags.Arena.InvincibleFlag, true);
        invincibleSinceMs = now;
    }

    static void StopRound(long now)
    {
        ProtectPlayer(now);
        clockAtRoundEnd = ClockSeconds(now);
        roundOverAtMs = now;
        step = Step.RoundOver;
    }

    /// <summary>
    /// `winner`: in a Free-for-All the Steam id of the rival who won the round (0 when the local player won it, or a draw).
    /// </summary>
    static void EndRound(Outcome outcome, bool timed, long now, ulong winner = 0)
    {
        StopRound(now);
        List<ulong> winners = outcome switch
        {
            Outcome.Won => SideSteamIds(true),
            Outcome.Lost when freeForAll => [winner],
            Outcome.Lost => SideSteamIds(false),
            _ => [],
        };
        MatchReportModule.AddMatchEvent(MatchEventType.RoundEnded, roundsPlayed, null, winners, timed);
        int round = RoundNumber(); // before the score changes
        if (outcome != Outcome.Draw)
            roundsDecided++;
        (int LocalWins, int RivalWins) score = GetScoreAfter(outcome, localWins, rivalWins);
        localWins = score.LocalWins;
        rivalWins = score.RivalWins;
        if (outcome == Outcome.Won && !localOut)
        {
            EventFlagRepository.UpdateFlag(GameFlags.Arena.RoundWonBannerFlag, true);
        }
        if (outcome == Outcome.Lost && freeForAll)
        {
            // Every rival counts their own rounds: the best of them is the rivals' score.
            ffaWins[winner] = ffaWins.GetValueOrDefault(winner) + 1;
            rivalWins = ffaWins.Values.Max();
        }

        string what = outcome switch
        {
            Outcome.Won => "you won",
            Outcome.Lost when freeForAll => $"{ShortName(winner)} won",
            Outcome.Lost => "you lost",
            _ => "draw, played again",
        };
        string line = $"Round {round}: {(timed ? "time! " : "")}{what} ({Score()})";
        Log.Info($"[ROUND] round over: {line}{(freeForAll ? $", rounds by player: this player {localWins}, {string.Join(", ", ffaWins.Select(entry => $"{entry.Key} {entry.Value}"))}" : "")}");
        ToastRepository.ShowToast(line);
    }

    /// <summary>
    /// "1-0" between two sides; in a Free-for-All the local player and the best rivals: "you 1, Sam 1".
    /// </summary>
    static string Score()
    {
        if (!freeForAll)
            return $"{localWins}-{rivalWins}";
        IEnumerable<string> best = ffaWins.Where(entry => entry.Value > 0).OrderByDescending(entry => entry.Value).Take(3)
            .Select(entry => $"{ShortName(entry.Key)} {entry.Value}");
        return string.Join(", ", best.Prepend($"you {localWins}"));
    }

    /// <summary>
    /// A player's Steam name, short enough for a toast.
    /// </summary>
    static string ShortName(ulong player)
    {
        return GetShortName(CustomRoomModule.NameOf(player));
    }

    internal static string GetShortName(string name)
    {
        return name.Length <= 14 ? name : name[..13] + ".";
    }

    /// <summary>
    /// The round being played: a draw is played again under the same number.
    /// </summary>
    static int RoundNumber() => roundsDecided + 1;

    /// <summary>
    /// The round being played (1 = the first), null outside an Arena match and before its first round.
    /// </summary>
    public static int? CurrentRound => step == Step.Off || roundsPlayed == 0 ? null : roundsPlayed;

    /// <summary>
    /// The Steam ids of the local player's side (the local player and the teammates), or of every rival.
    /// </summary>
    static List<ulong> SideSteamIds(bool localSide)
    {
        if (localSide)
        {
            return [SteamService.GetLocalInstanceSteamId(), .. fighters.Values.Where(fighter => fighter.IsTeammate).Select(fighter => fighter.SteamId)];
        }
        return [.. fighters.Values.Where(fighter => !fighter.IsTeammate).Select(fighter => fighter.SteamId)];
    }

    /// <summary>
    /// The match is lost: who won it. In a Free-for-All the player with RoundsToWin, otherwise the rivals.
    /// </summary>
    static List<ulong> MatchWinners()
    {
        if (!freeForAll)
        {
            return SideSteamIds(false);
        }
        return [.. ffaWins.Where(entry => entry.Value >= RoundsToWin).Select(entry => entry.Key)];
    }

    /// <summary>
    /// The seconds the clock shows: counting down while a round is fought (0 in the overtime), held at the round end until the
    /// player goes back to its spawn, then the next round's full limit.
    /// </summary>
    static uint ClockSeconds(long now) => step switch
    {
        Step.Fighting => GetSecondsLeft(now - fightSinceMs),
        Step.RoundOver => clockAtRoundEnd,
        _ => (uint)(RoundLimitMs / 1000),
    };

    /// <summary>
    /// The round's seconds left after this long, rounded up; 0 in the overtime.
    /// </summary>
    internal static uint GetSecondsLeft(long foughtMs)
    {
        return (uint)((Math.Max(0, RoundLimitMs - foughtMs) + 999) / 1000);
    }

    /// <summary>
    /// The rune counter shows `seconds`; null = no clock: the rune count from before the clock comes back.
    /// </summary>
    private static void ShowClock(Player local, long worldId, uint? seconds)
    {
        if (local.Stats is not { } stats)
            return; // the player's data is still loading
        if (seconds is null)
        {
            if (savedRunes is { } saved)
            {
                if (saved.Handle == local.Handle && saved.WorldId == worldId && PlayerRepository.UpdateRunes(local, saved.Runes))
                    Log.Info($"[ROUND] clock off: rune count {saved.Runes} put back");
                savedRunes = null;
            }
            return;
        }

        uint runes = stats.Runes;
        if (savedRunes is null)
        {
            savedRunes = (local.Handle, worldId, runes);
            Log.Info($"[ROUND] clock on: rune count {runes} kept, the counter shows the round's seconds left");
        }
        if (runes != seconds.Value)
            PlayerRepository.UpdateRunes(local, seconds.Value);
    }

    /// <summary>
    /// Every round starts with the ultimate full; once it was full and drops (used), it may fall further (an ultimate that drains
    /// as it plays is never cut short) but never rise again (no recharge from hits) until the next round.
    /// </summary>
    private static void OneUltimatePerRound(Player local)
    {
        if (local.Ultimate is not { } ultimate)
            return;
        float charge = ultimate.ChargeCurrentAmount, needed = ultimate.ChargeTotalAmountRequired;

        bool wasUsed = ultimateLowSinceUsed != null;
        var next = GetUltimate(charge, needed, ultimateSeenFull, ultimateLowSinceUsed);
        ultimateSeenFull = next.SeenFull;
        ultimateLowSinceUsed = next.LowSinceUsed;
        if (next.NewCharge != null)
        {
            PlayerRepository.UpdateUltimateCharge(local, next.NewCharge.Value);
        }

        if (!wasUsed && next.LowSinceUsed != null)
        {
            Log.Info($"[ROUND] ultimate used ({charge:F1} / {needed:F1}): none more this round");
        }
        else if (!wasUsed && next.NewCharge != null)
        {
            Log.Info($"[ROUND] ultimate filled for this round ({charge:F1} -> {needed:F1})");
        }
    }

    /// <summary>
    /// What becomes of the ultimate's gauge: whether it was full in this round, its lowest charge since it was used (null = not
    /// used yet), and the charge to give it (null = leave it).
    /// </summary>
    internal static (bool SeenFull, float? LowSinceUsed, float? NewCharge) GetUltimate(
        float charge, float needed, bool seenFull, float? lowSinceUsed)
    {
        if (lowSinceUsed != null)
        {
            if (charge > lowSinceUsed.Value)
            {
                return (seenFull, lowSinceUsed, lowSinceUsed); // no recharge
            }
            return (seenFull, charge, null);
        }
        if (charge >= needed * UltimateFullWithin)
        {
            return (true, null, null);
        }
        if (seenFull)
        {
            return (true, charge, null); // used just now
        }
        return (false, null, needed);
    }

    static void ResetUltimate()
    {
        ultimateSeenFull = false;
        ultimateLowSinceUsed = null;
    }

    /// <summary>
    /// Every tick in the arena: the invincible flag may be ON only between a team being out and the next round's "Fight!" (or the
    /// ending, after the last round), during the first round's countdown, and never longer than MaxInvincibleMs. Anything else (the
    /// next round is on, a flag left from an earlier game) turns it OFF at once.
    /// </summary>
    static void LimitInvincibility(long now)
    {
        if (EventFlagRepository.IsFlagOn(GameFlags.Arena.InvincibleFlag) != true)
        {
            invincibleSinceMs = 0;
            return;
        }
        if (invincibleSinceMs == 0)
            invincibleSinceMs = now; // ON without a round end of ours: the rules below turn it OFF

        string? reason = null;
        if (now - invincibleSinceMs >= MaxInvincibleMs)
            reason = $"held {MaxInvincibleMs / 1000} s";
        else if (step == Step.Off)
            reason = "no match on";
        else if (step == Step.Fighting && teamOutSinceMs == 0)
            reason = $"round {RoundNumber()} is on";

        if (reason is null)
            return;

        EventFlagRepository.UpdateFlag(GameFlags.Arena.InvincibleFlag, false);
        Log.Info($"[ROUND] invincible flag {GameFlags.Arena.InvincibleFlag} OFF: {reason} ({(now - invincibleSinceMs) / 1000.0:F1} s ON)");
        invincibleSinceMs = 0;
    }

    static void TurnOff(uint flag, string name)
    {
        if (EventFlagRepository.IsFlagOn(flag) != true)
            return;
        EventFlagRepository.UpdateFlag(flag, false);
        Log.Info($"[ROUND] {name} flag {flag} OFF");
    }

    /// <summary>
    /// Out of the Arena match: forget it (Update turns the immortal and invincible flags OFF).
    /// </summary>
    static void Stop()
    {
        Log.Info($"[ROUND] Arena match left (step {step}, score {localWins}-{rivalWins})");
        RespawnRepository.WaitForLoadingAgain();
        step = Step.Off;
    }
}
