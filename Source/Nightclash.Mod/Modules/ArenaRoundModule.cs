using Nightclash.Mod.Models;
using Nightclash.Mod.Services;
using Nightclash.Shared;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The rounds of an Arena match between two teams of any size (MatchTeams), first to RoundsToWin. Every game runs the same rules
/// on what it sees and acts only on its own player and screen, so all the games agree without talking:
/// - A player who goes down is out until the next round, whatever HP they fell with (IsBeaten) and whatever happens to it after that. Nobody dies in the
///   Arena: the down is held (the bleed-out stands still) and their own game stands them up again, as a revive would: behind the
///   score at the round's end, or a moment after the fall when nobody of theirs fights on. A player who dies anyway comes
///   back with the game's own respawn (its loading waits cut). The round ends when every player of a
///   team is out: the local team = round lost, the rivals = round won, both at once = a draw (nobody scores, the round is played
///   again). The verdict waits VerdictAfterMs, so that two last hits at nearly the same time are a draw in every game, also in the
///   one that saw its own player fall first. It only counts once everyone was seen above 1 HP in this round.
/// - Out while a teammate fights on: the player watches them (ArenaSpectateModule). Their downed body goes to the bench and stands up there,
///   where nobody sees it, with 1 HP. One that cannot be moved to the bench stands up where it is.
/// - A player who leaves counts for nothing after GoneMs: the team plays on without them. A match with no rival left is won.
/// - A round lasts RoundLimitMs ("One minute left!" a minute before). Then the overtime: for up to OvertimeMs each game drains
///   its own player's HP (OvertimeDrainPerSecond of the maximum), so the first team down loses; none by then = the team with
///   more HP wins, the average of its players in percent of their maximum (closer than DrawWithin = a draw).
/// - The clock on the combat screen shows the round, the score and the time left, red in the overtime (HudTimerModule).
/// - One ultimate per round: every round starts with the gauge full; once used it does not charge again until the next round.
/// - The level stays at 15 while the rounds are played (ArenaLoadoutModule.KeepArenaLevel).
/// - Between rounds the score covers the scene (ArenaScoreScreen, the player frozen) while a player who is out stands up; then the screen
///   goes black, the player goes back to its spawn and the loadout is applied again (level 15, the used consumables back, HP / FP / flasks full; ArenaModule).
/// - Behind the score the Revenant's family is sent away (DismissSummonsFlag), with full HP: she summons them again in the next round.
/// - Every round, the first too, starts together (ArenaStartModule): behind the black screen each game waits until all the others said
///   that their player is ready, so nobody sees another stand up or heal. Then the screen comes back with everyone frozen, a countdown
///   runs (3, 2, 1) and "Fight!" lets them go. A game that never says it is waited for WaitForReadyMs (the first round: WaitForEveryoneMs).
/// - From the moment a team is out until the next round's "Fight!" the player takes no damage (InvincibleFlag), so an
///   attack thrown at the end of a round cannot land in the next; after the last round it stays through the ending. The flag
///   is only ever ON in that window and never longer than MaxInvincibleMs: every tick checks it and turns it OFF otherwise.
/// - Once a side has RoundsToWin the last reset still runs, then each game plays its own ending (WinFlag / LoseFlag: the player
///   frozen, the victory or failure banner, 10 s later the expedition result and the way back to the Roundtable).
/// The countdown is a banner in the middle of the screen (ArenaCountdown), as the score between two rounds; the messages ("Round 1: you won (1-0)", ...) are the
/// game's toasts (ToastRepository.ShowToast).
/// A Free-for-All (Leonardo 2026-12-04, PROJECT_SCOPE Arena 1b) plays the same rounds with everyone alone: the round ends when one
/// player (or nobody, a draw) is left standing, and that player won it; a player out earlier watches the ones still standing. The
/// overtime's end goes to the standing player with the most HP in percent (two within DrawWithin of the top = a draw). Each
/// player's rounds are counted by Steam id, the same in every game, and the first to RoundsToWin takes the match.
/// </summary>
public static class ArenaRoundModule
{
    public const int RoundsToWin = 2;

    /// <summary>
    /// A player at this HP or less is out of the round, as is one who is down (IsBeaten).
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
    /// A player whose game still says it is there while nobody sees them is loading: they are waited for up to WaitForLoadingMs.
    /// </summary>
    const long WaitForEveryoneMs = 30000;
    private const long WaitForLoadingMs = 60000;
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
    /// From the end of a round: everyone sees the result (the banners, 3 s long, and the fallen player on the ground) for
    /// SceneCoveredAfterMs. Then the score covers the scene, or the black screen when the score cannot be shown. The player goes back
    /// to its spawn under the black screen, which follows the score.
    /// </summary>
    const long SceneCoveredAfterMs = 3000;
    const long ReturnToSpawnAfterMs = 4500;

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
    /// The player who won the last round of a Free-for-All, by Steam id, 0 = nobody (a draw).
    /// </summary>
    static ulong lastRoundWinner;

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
        : $"{step}  {localWins}-{rivalWins}  ({GetSecondsLeft(GetFoughtMs(Environment.TickCount64))}s)";
    static bool everyoneSeenUp; // every player was up since this round started
    static long waitingSinceMs; // on the spawn, waiting for every player to be ready
    private static long lastLoadingMs; // when a player of the match was last still loading
    static bool screenBackAlone; // no rival came to the first round in time: the screen is back meanwhile
    static long countdownSinceMs;
    static int countdownShown; // the last number shown as a toast
    static bool countdownBannerSet; // the borrowed banner row plays our countdown: given back outside the Arena
    static bool scoreBannerSet; // the same for the score

    /// <summary>
    /// Another player of this match, by session id, as this game last saw them.
    /// </summary>
    internal sealed class Fighter
    {
        public ulong SteamId;
        public bool IsTeammate;
        public bool IsOut; // was down or dead in this round
        public bool IsUp; // not beaten now (IsBeaten)
        public float Health; // of their maximum
        public long LastSeenMs;
    }

    static readonly Dictionary<ulong, Fighter> fighters = [];
    static bool localOut;
    static long localOutAtMs;
    static bool localBack; // out, and up again since (stood up, or the game's respawn after a death)
    static bool backLateLogged;
    static long localDownSinceMs; // the local player is down since, 0 = not down
    static string lastOutState = ""; // the last line of LogOutState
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
    static long foughtAtRoundEndMs; // how long the round was fought and its number, held for the clock until the reset
    static int roundAtRoundEnd;
    static long roundOverAtMs;
    static long sceneCoveredSinceMs; // the score, or the black screen, was asked to cover the round's end at, 0 = not yet
    static long scoreSinceMs; // the score was shown at, 0 = it is not on the screen
    static long blackScreenSinceMs; // the black screen was asked at, 0 = not in this round's end
    static long invincibleSinceMs; // when the invincible flag was seen ON, 0 = it is OFF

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
                TurnOff(GameFlags.Arena.CountdownFlag, "countdown");
                TurnOff(GameFlags.Arena.ScoreFlag, "score");
                TurnOff(GameFlags.Arena.DismissSummonsFlag, "dismiss summons");
                StopGuardingRevives();
            }
            invincibleSinceMs = 0;
            GiveBackBanners();
            ArenaStartModule.Reset();
            ArenaSpectateModule.Stop();
            ArenaLoadoutModule.StopKeepingArenaLevel();
            ResetUltimate();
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
                Watch(local, rivals, team, now);
                Fight(local, rivals, team, now);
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
                UpdateSceneCover(now);
                DismissSummons(now);
                if (localOut && !localBack)
                {
                    if (IsSceneHidden(sceneCoveredSinceMs, now) && ArenaSpectateModule.IsOn)
                    {
                        ArenaSpectateModule.Stop(); // a downed watcher stands up behind the score
                    }
                    WaitUntilBack(now);
                    break;
                }
                if (now - roundOverAtMs >= ReturnToSpawnAfterMs && IsScreenBlack(now))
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
        long readySinceMs = waitingSinceMs;

        if (roundsPlayed == 0 && MatchmakingModule.MatchedMode.IsArena())
        {
            limit = WaitForEveryoneMs;
            int here = 1 + others.Count;
            int expected = MatchTeams.PlayerCount ?? 2;
            bool isSomeoneLoading = waited < WaitForLoadingMs && MatchmakingModule.IsSomeoneLoading(others);
            if (isSomeoneLoading)
            {
                lastLoadingMs = now;
            }
            readySinceMs = Math.Max(waitingSinceMs, lastLoadingMs); // who came last still has to reach their spawn
            if (!CanStartFirstRound(rivals, here, expected, waited, isSomeoneLoading))
            {
                bool isWaitingForMore = rivals.Count > 0 && isSomeoneLoading;
                if (waited >= WaitForEveryoneMs && !screenBackAlone && !isWaitingForMore)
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
                Log.Info($"[ROUND] only {here} of {expected} players after {waited / 1000} s: starting without the others");
            }
        }

        bool areBotsReady = IsMatchDecided(localWins, rivalWins) || BotsModule.AreBotsReady(roundsPlayed + 1); // no bot comes back after the last round
        List<Player> notReady = ArenaStartModule.GetPlayersNotReady(local, others, roundsPlayed + 1, areBotsReady, now);
        if ((notReady.Count > 0 || !areBotsReady) && now - readySinceMs < limit)
        {
            return;
        }
        if (!areBotsReady)
        {
            Log.Error($"[ROUND] a bot is not ready after {waited / 1000} s. Going on anyway");
        }
        if (notReady.Count > 0)
        {
            string names = string.Join(", ", notReady.Select(player => player.IsLocalPlayer ? "this player" : player.SteamId.ToString()));
            Log.Error($"[ROUND] not ready after {waited / 1000} s: {names}. Going on anyway");
        }
        else
        {
            Log.Info($"[ROUND] everyone ready after {waited} ms");
        }

        TurnOff(GameFlags.Arena.DismissSummonsFlag, "dismiss summons"); // full HP for them, and she can summon them again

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

        int textId = GetRoundTitle(RoundNumber(), [localWins, .. RivalSideWins()]);
        countdownBannerSet = BannerRepository.UpdateBanner(ArenaCountdown.BannerRow, ArenaCountdown.Style, GetRoundSound(textId), textId);
        if (countdownBannerSet)
        {
            EventFlagRepository.UpdateFlag(GameFlags.Arena.CountdownFlag, true);
        }
        else
        {
            Log.Error("[ROUND] the countdown's banner row was not found: the countdown is shown as toasts");
        }
    }

    /// <summary>
    /// The banner rows the countdown and the score borrow play the game's own banners again.
    /// </summary>
    private static void GiveBackBanners()
    {
        if (countdownBannerSet)
        {
            countdownBannerSet = false;
            BannerRepository.UpdateBannerShown(ArenaCountdown.BannerRow, shown: true);
        }
        if (scoreBannerSet)
        {
            scoreBannerSet = false;
            BannerRepository.UpdateBannerShown(ArenaScoreScreen.BannerRow, shown: true);
        }
    }

    /// <summary>
    /// The end of a round, once everyone saw it: the score covers the scene, then the black screen takes its place.
    /// </summary>
    private static void UpdateSceneCover(long now)
    {
        if (sceneCoveredSinceMs == 0 && now - roundOverAtMs >= SceneCoveredAfterMs)
        {
            sceneCoveredSinceMs = now;
            if (freeForAll ? ShowFreeForAllScore() : ShowScore())
            {
                scoreSinceMs = now;
            }
            else
            {
                Log.Error("[ROUND] the score cannot be shown (its banner row or its texts were not found): black screen only");
                TurnScreenBlack(now);
            }
        }
        if (scoreSinceMs != 0 && now - scoreSinceMs >= ArenaScoreScreen.ShownMs)
        {
            scoreSinceMs = 0;
            TurnScreenBlack(now);
        }
    }

    /// <summary>
    /// Nothing of the scene is seen any more, on the rivals' screens either: the score had the time to come up and turn black.
    /// </summary>
    internal static bool IsSceneHidden(long coveredSinceMs, long now)
    {
        const long CoveredWithinMs = 500; // the score's fade-in takes about 0.25 s, and a rival's screen shows it a little later

        return coveredSinceMs != 0 && now - coveredSinceMs >= CoveredWithinMs;
    }

    /// <summary>
    /// Behind the score this game's player loses what they had summoned (the Revenant's family), so the next round starts without it.
    /// The game does it by itself only when she is too far from them, which the way back to the spawn is not.
    /// </summary>
    private static void DismissSummons(long now)
    {
        if (!IsSceneHidden(sceneCoveredSinceMs, now) || EventFlagRepository.IsFlagOn(GameFlags.Arena.DismissSummonsFlag) == true)
        {
            return;
        }
        if (EventFlagRepository.UpdateFlag(GameFlags.Arena.DismissSummonsFlag, true))
        {
            Log.Info($"[ROUND] dismiss summons flag {GameFlags.Arena.DismissSummonsFlag} ON");
        }
    }

    private static void TurnScreenBlack(long now)
    {
        EventFlagRepository.UpdateFlag(GameFlags.Arena.BlackScreenFlag, true);
        blackScreenSinceMs = now;
    }

    /// <summary>
    /// The black screen of this round's end is there: it was asked long enough ago for its event to have run.
    /// </summary>
    private static bool IsScreenBlack(long now)
    {
        const long EventRunsWithinMs = 200;

        return blackScreenSinceMs != 0 && now - blackScreenSinceMs >= EventRunsWithinMs;
    }

    /// <summary>
    /// "Leo   1 - 0   Sam" on black, the player frozen. False when the banner row or our texts are not there.
    /// </summary>
    private static bool ShowScore()
    {
        const int Length = ArenaScoreScreen.PlaceholderLength;

        bool hasTeam = fighters.Values.Any(fighter => fighter.IsTeammate);
        string localName = hasTeam ? "YOUR TEAM" : ShortName(SteamService.GetLocalInstanceSteamId());
        ulong bestRival = GetNamedRival(RivalWinsById());
        string rivalName = bestRival != 0 ? ShortName(bestRival) : "RIVALS";
        string score = $"{localWins} - {rivalWins}";

        if (!TextRepository.UpdatePlaceholderText(ArenaScoreScreen.LocalNameTextId, localName, Length)
            || !TextRepository.UpdatePlaceholderText(ArenaScoreScreen.ScoreTextId, score, Length)
            || !TextRepository.UpdatePlaceholderText(ArenaScoreScreen.RivalNameTextId, rivalName, Length))
        {
            return false;
        }
        scoreBannerSet = BannerRepository.UpdateBanner(ArenaScoreScreen.BannerRow, ArenaScoreScreen.Style, ArenaScoreScreen.SoundId,
            ArenaScoreScreen.LocalNameTextId, ArenaScoreScreen.ScoreTextId, ArenaScoreScreen.RivalNameTextId);
        if (!scoreBannerSet)
        {
            return false;
        }

        EventFlagRepository.UpdateFlag(GameFlags.Arena.ScoreFlag, true);
        Log.Info($"[ROUND] score on the screen: {localName} {score} {rivalName}");
        return true;
    }

    /// <summary>
    /// The same for a Free-for-All: who won the round over every player's rounds, on black, the player frozen.
    /// </summary>
    private static bool ShowFreeForAllScore()
    {
        const int Length = FreeForAllScoreScreen.PlaceholderLength;

        Dictionary<ulong, int> winsById = RivalWinsById();
        winsById[SteamService.GetLocalInstanceSteamId()] = localWins;
        List<ulong> players = GetPlayersByWins(winsById);
        string winner = lastRoundWinner != 0 ? ShortName(lastRoundWinner).ToUpperInvariant() : "NOBODY";
        string title = $"{winner} WINS THE ROUND";
        List<string> lines = GetPlayerLines([.. players.Select(player => $"{ShortName(player)} {winsById[player]}")]);
        string secondLine = lines.Count > 1 ? lines[1] : " ";

        if (!TextRepository.UpdatePlaceholderText(FreeForAllScoreScreen.WinnerTextId, title, Length)
            || !TextRepository.UpdatePlaceholderText(FreeForAllScoreScreen.PlayersTextId, lines[0], Length)
            || !TextRepository.UpdatePlaceholderText(FreeForAllScoreScreen.MorePlayersTextId, secondLine, Length))
        {
            return false;
        }
        scoreBannerSet = BannerRepository.UpdateBanner(ArenaScoreScreen.BannerRow, FreeForAllScoreScreen.Style, ArenaScoreScreen.SoundId,
            FreeForAllScoreScreen.WinnerTextId, FreeForAllScoreScreen.PlayersTextId, FreeForAllScoreScreen.MorePlayersTextId);
        if (!scoreBannerSet)
        {
            return false;
        }

        EventFlagRepository.UpdateFlag(GameFlags.Arena.ScoreFlag, true);
        Log.Info($"[ROUND] score on the screen: {title}: {string.Join(" / ", lines)}");
        return true;
    }

    /// <summary>
    /// The players of a Free-for-All, the most rounds first. Players with the same rounds are in the same order on every screen.
    /// </summary>
    internal static List<ulong> GetPlayersByWins(Dictionary<ulong, int> winsById)
    {
        return [.. winsById.OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key).Select(entry => entry.Key)];
    }

    /// <summary>
    /// The players in one line, or in two when there are more than fit in one.
    /// </summary>
    internal static List<string> GetPlayerLines(List<string> players)
    {
        const int MostInOneLine = 4;
        const string Separator = "   ·   ";

        if (players.Count <= MostInOneLine)
        {
            return [string.Join(Separator, players)];
        }
        int inFirstLine = (players.Count + 1) / 2;
        return [string.Join(Separator, players.Take(inFirstLine)), string.Join(Separator, players.Skip(inFirstLine))];
    }

    /// <summary>
    /// The rounds each rival still here has won, by Steam id. In a match of two teams every rival has their team's.
    /// </summary>
    private static Dictionary<ulong, int> RivalWinsById()
    {
        Dictionary<ulong, int> wins = [];
        foreach (Fighter rival in fighters.Values.Where(fighter => !fighter.IsTeammate))
        {
            wins[rival.SteamId] = freeForAll ? ffaWins.GetValueOrDefault(rival.SteamId) : rivalWins;
        }
        return wins;
    }

    /// <summary>
    /// The rounds of every rival side: one team, or each player of a Free-for-All.
    /// </summary>
    private static List<int> RivalSideWins()
    {
        return freeForAll ? [.. RivalWinsById().Values] : [rivalWins];
    }

    /// <summary>
    /// The rival the score names: the only one with the most rounds, 0 when there are several (or none).
    /// </summary>
    internal static ulong GetNamedRival(Dictionary<ulong, int> rivalWinsById)
    {
        if (rivalWinsById.Count == 0)
        {
            return 0;
        }
        int most = rivalWinsById.Values.Max();
        List<ulong> best = [.. rivalWinsById.Where(entry => entry.Value == most).Select(entry => entry.Key)];
        return best.Count == 1 ? best[0] : 0;
    }

    /// <summary>
    /// The text over a round's countdown: "FINAL ROUND" when every side wins the match with it, "MATCH POINT" when one does, else
    /// "ROUND 1", "ROUND 2"... `sideWins`: the rounds each side has won.
    /// </summary>
    internal static int GetRoundTitle(int round, List<int> sideWins)
    {
        if (sideWins.All(wins => wins == RoundsToWin - 1))
        {
            return ArenaCountdown.FinalRoundTextId;
        }
        if (sideWins.Any(wins => wins == RoundsToWin - 1))
        {
            return ArenaCountdown.MatchPointTextId;
        }
        return ArenaCountdown.FirstRoundTextId + Math.Min(round, ArenaCountdown.RoundTextCount) - 1;
    }

    /// <summary>
    /// The sound with a round's title: a round that can end the match has its own.
    /// </summary>
    internal static int GetRoundSound(int titleTextId)
    {
        bool canEndTheMatch = titleTextId is ArenaCountdown.MatchPointTextId or ArenaCountdown.FinalRoundTextId;
        return canEndTheMatch ? ArenaCountdown.DecisiveRoundSoundId : ArenaCountdown.RoundSoundId;
    }

    /// <summary>
    /// 3, 2, 1, then the player can move and the round is on. The numbers are in the banner's animation, which runs by itself.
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
        if (count != countdownShown && !countdownBannerSet)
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
        List<ulong> winners = won ? SideSteamIds(true) : MatchWinners();
        MatchReportModule.AddMatchEvent(MatchEventType.MatchEnded, null, null, winners, null);
        Dictionary<ulong, long> roundsWon = ffaWins.ToDictionary(entry => entry.Key, entry => (long)entry.Value);
        if (freeForAll)
        {
            roundsWon[SteamService.GetLocalInstanceSteamId()] = localWins;
        }
        MatchResultModule.DecideMatch(won, winners, $"{localWins} – {rivalWins}", roundsWon);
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
    static void Watch(Player local, List<Player> rivals, List<Player> team, long now)
    {
        rivalsCame |= rivals.Count > 0;
        foreach (Player player in (Player[])[.. rivals, .. team])
        {
            if (!fighters.TryGetValue(player.SessionId, out Fighter? fighter))
                fighters[player.SessionId] = fighter = new Fighter();
            fighter.SteamId = player.SteamId;
            fighter.IsTeammate = MatchTeams.IsTeammate(player);
            fighter.LastSeenMs = now;
            fighter.IsUp = !IsBeaten(player);
            fighter.Health = (float)player.HealthPoints / Math.Max(1u, player.MaxHealthPoints);
            if (everyoneSeenUp && !fighter.IsOut && !fighter.IsUp)
            {
                fighter.IsOut = true;
                Log.Info($"[ROUND] {(fighter.IsTeammate ? "teammate" : "rival")} {player.SessionId:X} is out of the round (HP {player.HealthPoints}/{player.MaxHealthPoints})");
                if (player.IsBot && BotsModule.PlaysBots && !IsOvertime(now - fightSinceMs)) // the game that plays it knows who hit it
                {
                    KillFeedModule.ReportBotDeath(player, BotsModule.GetArenaKiller(player, [local, .. rivals, .. team]), byTide: false);
                }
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
            ArenaSpectateModule.Start(local, freeForAll ? "the players still standing" : "your team");
        }
        ArenaSpectateModule.Update(local, team, standing, isRoundOver: step == Step.RoundOver);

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
    private static void Fight(Player local, List<Player> rivals, List<Player> teammates, long now)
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
            if (!IsBeaten(local) && fighters.Values.All(fighter => fighter.IsUp))
            {
                everyoneSeenUp = true;
                Log.Info($"[ROUND] round {RoundNumber()}: everyone up ({1 + team.Length} against {against.Length}), fight");
            }
            return;
        }

        long fought = now - fightSinceMs;
        bool overtime = IsOvertime(fought);
        if (!localOut && IsBeaten(local))
        {
            localOut = true;
            localOutAtMs = now;
            EventFlagRepository.UpdateFlag(GameFlags.Arena.DeathBannerFlag, true);
            Log.Info($"[ROUND] the local player is out of the round: YOU DIED (HP {local.HealthPoints}/{local.MaxHealthPoints})");
            if (local.HealthPoints > BeatenHp)
            {
                // Seen with the Eclipse Shotel only, most likely its Death Blight (testing-log 2026-12-25): it takes a player down at any HP.
                Log.Info($"[ROUND] the local player went down with HP left: {fought / 1000.0:F1} s into the round, last hit by {local.LastAttacker:X}, HP taken to 0 by {local.DowningAttacker:X}");
            }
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

        // Drain this game's own player and the bots it plays down to 0 HP: they go down and are out.
        long elapsed = now - lastDrainMs;
        if (elapsed < DrainEveryMs)
            return;
        lastDrainMs = now;
        List<Player> drainedPlayers = [.. rivals.Concat(teammates).Where(player => player.IsBot && BotsModule.PlaysBots && !IsBeaten(player))];
        if (!localOut)
        {
            drainedPlayers.Add(local);
        }
        foreach (Player player in drainedPlayers)
        {
            uint drained = GetDrainedHealthPoints(player, elapsed);
            PlayerRepository.UpdateCurrentHealthPoints(player, (int)drained - (int)player.HealthPoints);
        }
    }

    /// <summary>
    /// The player is down or dead. The game can put a player down who still has HP: that is a fall like any other.
    /// </summary>
    internal static bool IsBeaten(Player player)
    {
        return player.HealthPoints <= BeatenHp || player.CombatState == 1;
    }

    /// <summary>
    /// The player is out of this round. Out is not down: who watches the others is up again, with 1 HP.
    /// </summary>
    public static bool IsOutOfRound(Player player)
    {
        return player.IsLocalPlayer ? localOut : fighters.TryGetValue(player.SessionId, out Fighter? fighter) && fighter.IsOut;
    }

    /// <summary>
    /// The first round of a found match starts: every rival here is marked as one, and everyone came or WaitForEveryoneMs is over
    /// and nobody is still loading. `here` and `expected`: how many players of the match are here, the local one too, and how many it has.
    /// </summary>
    internal static bool CanStartFirstRound(List<Player> rivals, int here, int expected, long waitedMs, bool isSomeoneLoading)
    {
        if (rivals.Count == 0 || rivals.Any(rival => !MatchTeams.IsRivalTeamType(rival.Team)))
        {
            return false;
        }
        return here >= expected || (waitedMs >= WaitForEveryoneMs && !isSomeoneLoading);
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
    /// The local player is out: a down is held (the bleed-out stands still). From StandUpAfterMs after the fall, once nobody sees them
    /// (on the bench or behind the score), this game stands them up the way a revive does (the revive bar at 0). A stand-up
    /// that does not work in StandUpGiveUpMs lets the down run out: the game's respawn then brings them back (its loading waits cut).
    /// Any later down of an out player is held and stood up the same way.
    /// </summary>
    private static void UpdateLocalOut(Player local, long now)
    {
        const long StandUpAfterMs = 3000; // the fall and "YOU DIED" play first
        const long StandUpGiveUpMs = 6000;
        const float HoldSeconds = 1f; // the bleed-out stands still this long, set again every tick
        const float BleedOutNow = 0.05f; // 0 might not count as running out
        const int OutHp = 1; // of a player who is up again while the others fight on
        const long DeathAfterMs = 800; // HP 0 outside a down this long = a death (a down follows HP 0 within 100 ms)

        if (!localOut)
        {
            lastOutState = "";
            return;
        }
        LogOutState(local);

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
            // On the bench. Elsewhere during the round only when the body could not go there, and at the round's end only once nobody sees it.
            bool isUnseen = ArenaSpectateModule.IsOnBench || (!ArenaSpectateModule.IsOn && (step == Step.Fighting || IsSceneHidden(sceneCoveredSinceMs, now)));
            if (now - localDownSinceMs >= StandUpAfterMs && (isUnseen || standUpAskedMs != 0))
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
        if (local.CombatState == 0)
        {
            standUpAskedMs = 0; // not while they get up: the revive guard would put them down again
        }

        if (local.HealthPoints == 0)
        {
            if (localZeroSinceMs == 0)
            {
                localZeroSinceMs = now;
            }
            return;
        }

        if (ArenaSpectateModule.IsOn && local.HealthPoints > OutHp)
        {
            // A stand-up gives half the HP back, and the others would see that on their screens.
            PlayerRepository.UpdateCurrentHealthPoints(local, OutHp - (int)local.HealthPoints);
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
    /// One line each time the state of the beaten local player changes, from the fall until they are back: it tells a stand-up from a death.
    /// </summary>
    private static void LogOutState(Player local)
    {
        string state = $"state {local.CombatState}, {(local.HealthPoints == 0 ? "no HP" : "HP")}, watching {ArenaSpectateModule.DebugStatus}";
        if (state == lastOutState)
        {
            return;
        }
        lastOutState = state;
        Log.Info($"[ROUND] beaten player: {state}, bleed-out {local.Downed?.BleedOutClock:F1} s, revive bar {local.Downed?.ReviveBar:F0}, at {local.Position:F0}");
    }

    /// <summary>
    /// Every tick of a round: nobody revives the local player, as in a Battle Royale match without a teammate (ReviveGuardService:
    /// a rival's hit on a downed player is the game's rescue). Revives are not part of the Arena, so a teammate does not revive
    /// either. A rival may go on hitting the downed player, but that finishes nobody: a death costs the game's respawn, about 4 s more
    /// between the rounds. Off once this game stands the player up itself.
    /// </summary>
    private static void GuardRevives(Player local, List<Player> rivals)
    {
        if (standUpAskedMs != 0 || localBack)
        {
            StopGuardingRevives();
            return;
        }
        ReviveGuardService.GuardDownedPlayer(local, [.. rivals.Select(rival => rival.Handle)], hasTeammate: false, hitsFinish: false);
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
        sceneCoveredSinceMs = scoreSinceMs = blackScreenSinceMs = 0;
        warned = overtimeSaid = false;
        ResetUltimate(); // the loadout was just applied: the gauge is filled for this round from here
        fightSinceMs = now;
        step = Step.Fighting;
        roundsPlayed++;
        Log.Info($"[ROUND] round {RoundNumber()} starts, score {localWins}-{rivalWins} (this player first)");
        if (!countdownBannerSet)
        {
            ToastRepository.ShowToast("Fight!");
        }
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
        foughtAtRoundEndMs = GetFoughtMs(now);
        roundAtRoundEnd = RoundNumber(); // before the score changes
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
        lastRoundWinner = outcome == Outcome.Won ? SteamService.GetLocalInstanceSteamId() : winner;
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
    /// The players may fight each other now.
    /// </summary>
    internal static bool IsFighting => step == Step.Fighting;

    /// <summary>
    /// The round everybody is going back to their spawns for, or waits on them for (1 = the first, a draw's replay counts too). Null while
    /// one is fought, and when none comes any more.
    /// </summary>
    internal static int? UpcomingRound
    {
        get
        {
            bool isBetweenRounds = step is Step.ReturningToSpawn or Step.WaitingForReady or Step.Countdown;
            return isBetweenRounds && !IsMatchDecided(localWins, rivalWins) ? roundsPlayed + 1 : null;
        }
    }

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
    /// How long the round of the clock has been fought: held at the round end until the player goes back to its spawn, then 0 until
    /// the next round starts.
    /// </summary>
    static long GetFoughtMs(long now) => step switch
    {
        Step.Fighting => now - fightSinceMs,
        Step.RoundOver => foughtAtRoundEndMs,
        _ => 0,
    };

    /// <summary>
    /// The clock on the combat screen: the round, the score and the time left; in the overtime, red, the overtime's time left. Null
    /// outside a match and once it is decided.
    /// </summary>
    internal static HudTimer? GetHudTimer()
    {
        if (step is Step.Off or Step.MatchOver)
        {
            return null;
        }

        long fought = GetFoughtMs(Environment.TickCount64);
        bool overtime = IsOvertime(fought);
        int round = step == Step.RoundOver ? roundAtRoundEnd : RoundNumber();
        string title = overtime ? "Overtime" : $"Round {round}";
        return new HudTimer
        {
            IsCentered = true,
            IsRed = overtime,
            Title = $"{title} · {localWins} – {rivalWins}",
            Time = HudTimerModule.GetTimeText(GetSecondsLeft(fought)),
        };
    }

    internal static bool IsOvertime(long foughtMs)
    {
        return foughtMs >= RoundLimitMs;
    }

    /// <summary>
    /// The seconds left after this long, rounded up: the round's, then the overtime's.
    /// </summary>
    internal static uint GetSecondsLeft(long foughtMs)
    {
        long limit = IsOvertime(foughtMs) ? RoundLimitMs + OvertimeMs : RoundLimitMs;
        return (uint)((Math.Max(0, limit - foughtMs) + 999) / 1000);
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
