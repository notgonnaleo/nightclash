using Nightclash.Mod.Models;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The rounds of an Arena match between two teams of any size (MatchTeams), first to RoundsToWin. Every game runs the same rules
/// on what it sees and acts only on its own player and screen, so all the games agree without talking:
/// - For the whole match the local player is immortal (ImmortalFlag): a hit stops at 1 HP, nobody goes down.
/// - A player at 1 HP is out until the next round, whatever happens to their HP after that. The round ends when every player of a
///   team is out: the local team = round lost, the rivals = round won, both at once = a draw (nobody scores, the round is played
///   again). The verdict waits VerdictAfterMs, so that two last hits at nearly the same time are a draw in every game, also in the
///   one that saw its own player fall first. It only counts once everyone was seen above 1 HP in this round.
/// - Out while a teammate fights on: the player watches them (ArenaSpectateModule).
/// - A player who leaves counts for nothing after GoneMs: the team plays on without them. A match with no rival left is won.
/// - A round lasts RoundLimitMs ("One minute left!" a minute before). Then the overtime: for up to OvertimeMs each game drains
///   its own player's HP (OvertimeDrainPerSecond of the maximum), so the first team at 1 HP loses; none by then = the team with
///   more HP wins, the average of its players in percent of their maximum (closer than DrawWithin = a draw).
/// - The rune counter shows the round's seconds left (the real rune count comes back when the match is over).
/// - One ultimate per round: every round starts with the gauge full; once used it does not charge again until the next round.
/// - The level stays at 15 while the rounds are played (ArenaLoadoutModule.HoldLevel).
/// - Between rounds the screen goes black (the player frozen), the player goes back to its spawn, the kit is applied again
///   (level 15, the used consumables back, HP / FP / flasks full) and the screen comes back. The next round starts once the
///   kit is applied.
/// - From the moment a team is out until InvincibleAfterStartMs into the next round the player takes no damage (InvincibleFlag), so an
///   attack thrown at the end of a round cannot land in the next; after the last round it stays through the ending. The flag
///   is only ever ON in that window and never longer than MaxInvincibleMs: every tick checks it and turns it OFF otherwise.
/// - Once a side has RoundsToWin the last reset still runs, then each game plays its own ending (WinFlag / LoseFlag: the player
///   frozen, the victory or failure banner, 10 s later the expedition result and the way back to the Roundtable).
/// The messages ("Round 1: fight!", "Round 1: you won (1-0)", ...) are the game's toasts (ToastService).
/// A Free-for-All (Leonardo 2026-12-04, PROJECT_SCOPE Arena 1b) plays the same rounds with everyone alone: the round ends when one
/// player (or nobody, a draw) is left standing, and that player won it; a player out earlier watches the ones still standing. The
/// overtime's end goes to the standing player with the most HP in percent (two within DrawWithin of the top = a draw). Each
/// player's rounds are counted by Steam id, the same in every game, and the first to RoundsToWin takes the match.
/// </summary>
public static class ArenaRoundModule
{
    public const int RoundsToWin = 2;

    /// <summary>
    /// A player at this HP or less is out of the round (immortality stops a hit at 1 HP).
    /// </summary>
    const uint BeatenHp = 1;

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
    /// The first round waits this long for every player of the match to be here, then starts with who is.
    /// </summary>
    const long WaitForEveryoneMs = 30000;

    /// <summary>
    /// HP fractions closer than this are a draw when the overtime ends with both teams still up.
    /// </summary>
    const float DrawWithin = 0.005f;

    /// <summary>
    /// A gauge at this share of the needed charge or more is full.
    /// </summary>
    const float UltimateFullWithin = 0.999f;

    /// <summary>
    /// From the end of a round: the screen goes black, then the player goes back to its spawn.
    /// </summary>
    const long BlackScreenAfterMs = 1000;
    const long ReturnToSpawnAfterMs = 2500;

    /// <summary>
    /// The invincibility between rounds ends this long after the next round starts (the screen is back by then), and is
    /// never held longer than MaxInvincibleMs in all (a normal round change takes about 6 s).
    /// </summary>
    const long InvincibleAfterStartMs = 1500;
    const long MaxInvincibleMs = 15000;

    enum Step
    {
        Off,              // not in an Arena match, or the entry is not over yet
        Fighting,         // a round is on
        RoundOver,        // the round is decided: black screen, then back to the spawns
        ReturningToSpawn, // waiting for ArenaModule to put the player on its spawn and bring the screen back
        MatchOver,        // a side has RoundsToWin: the ending plays
    }

    enum Outcome { Won, Lost, Draw }

    static Step step = Step.Off;

    /// <summary>
    /// Rounds won by the local player's side, and the most any rival side has won (in a Free-for-All: the best of ffaWins).
    /// </summary>
    internal static bool Eliminated(Player player) =>
        player.HealthPoints <= BeatenHp || (player.IsLocalPlayer ? localOut :
            fighters.TryGetValue(player.SessionId, out var fighter) && fighter.IsOut);

    internal static bool Fighting => step == Step.Fighting;
    static int localWins, rivalWins;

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
    /// The match is decided and its ending plays: the players go back to the Roundtable, not all at the same moment.
    /// </summary>
    internal static bool IsMatchOver => step == Step.MatchOver;

    internal static string DebugStatus => step == Step.Off
        ? step.ToString()
        : $"{step}  {localWins}-{rivalWins}  ({ClockSeconds(Environment.TickCount64)}s)";
    static bool everyoneSeenUp; // every player above BeatenHp since this round started
    static long readySinceMs; // when the local player was ready for the first round, 0 = not yet

    /// <summary>
    /// Another player of this match, by session id, as this game last saw them.
    /// </summary>
    sealed class Fighter
    {
        public ulong SteamId;
        public bool IsTeammate;
        public bool IsOut; // was at BeatenHp in this round
        public bool IsUp; // above BeatenHp now
        public float Health; // of their maximum
        public long LastSeenMs;
    }

    static readonly Dictionary<ulong, Fighter> fighters = [];
    static bool localOut;
    static bool rivalsCame; // since the match started
    static long fightSinceMs; // when this round started (the screen came back)
    static long teamOutSinceMs; // a team is out and the verdict waits, 0 = both teams fight
    static bool warned, overtimeSaid;
    static long lastDrainMs;
    static uint clockAtRoundEnd; // the seconds the clock showed when the round ended, held until the reset
    static long roundOverAtMs;
    static bool screenBlack;
    static long invincibleSinceMs; // when the invincible flag was seen ON, 0 = it is OFF
    static long invincibleUntilMs; // when the next round's invincibility ends, 0 = no round started since the flag went ON

    // The rune counter shows the clock: the player data and its rune count from before the first write, null = not shown.
    static (LocalPlayerData Data, uint Runes)? savedRunes;

    // One ultimate per round: seen full this round, and the lowest charge since it was used (null = not used yet).
    static bool ultimateSeenFull;
    static float? ultimateLowSinceUsed;

    public static void Update(Session session)
    {
        List<Player> players = session.Players;
        LocalPlayer? local = session.Local;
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
            }
            invincibleSinceMs = invincibleUntilMs = 0;
            readySinceMs = 0;
            ArenaSpectateModule.Stop();
            ArenaLoadoutModule.ForgetLevelHold();
            ResetUltimate();
            savedRunes = null; // a new PlayerGameData: the old rune count belongs to it
            return;
        }

        if (MatchmakingModule.BotMatch is { Ready: false })
            return;

        long now = Environment.TickCount64;
        List<Player> rivals = [.. players.Where(MatchTeams.IsRival)];
        List<Player> team = [.. players.Where(MatchTeams.IsTeammate)];
        LimitInvincibility(now);

        switch (step)
        {
            case Step.Off:
                if (!ArenaModule.OnSpawn || ArenaLoadoutModule.ApplyPending)
                    return;
                if (readySinceMs == 0)
                    readySinceMs = now;
                if (MatchmakingModule.MatchedMode.IsArena())
                {
                    if (rivals.Count == 0 || rivals.Any(rival => rival.Team !=
                        (RoomBot.IsBot(MatchTeams.Participant(rival)) ? TeamType.Enemy : TeamType.Indiscriminate)))
                        return;
                    int here = 1 + rivals.Count + team.Count, expected = MatchTeams.PlayerCount ?? 2;
                    if (here < expected)
                    {
                        if (MatchmakingModule.BotMatch != null || now - readySinceMs < WaitForEveryoneMs)
                            return;
                        Log.Info($"[ROUND] only {here} of {expected} players after {WaitForEveryoneMs / 1000} s: starting without the others");
                    }
                }

                EventFlagRepository.Set(GameFlags.Arena.ImmortalFlag, true);
                localWins = rivalWins = roundsDecided = 0;
                freeForAll = MatchModeModule.Current == MatchMode.FreeForAll;
                ffaWins.Clear();
                fighters.Clear();
                rivalsCame = false;
                Log.Info($"[ROUND] {(freeForAll ? "Free-for-All" : "Arena")} match started (first to {RoundsToWin}), immortal flag {GameFlags.Arena.ImmortalFlag} ON");
                StartRound(now);
                break;

            case Step.Fighting:
                Watch(rivals, team, now);
                Fight(local, rivals, now);
                if (localOut)
                    Spectate(local, freeForAll ? rivals : team);
                break;

            case Step.RoundOver:
                if (ArenaSpectateModule.IsOn)
                    Spectate(local, freeForAll ? rivals : team);
                if (!screenBlack && now - roundOverAtMs >= BlackScreenAfterMs)
                {
                    EventFlagRepository.Set(GameFlags.Arena.BlackScreenFlag, true);
                    screenBlack = true;
                }
                if (now - roundOverAtMs >= ReturnToSpawnAfterMs)
                {
                    ArenaSpectateModule.Stop();
                    if (MatchmakingModule.BotMatch != null && localWins < RoundsToWin && rivalWins < RoundsToWin)
                    {
                        MatchmakingModule.ResetArenaBots();
                        fighters.Clear();
                        rivalsCame = false;
                    }
                    ArenaModule.ReturnToSpawn(local);
                    ResetUltimate();
                    step = Step.ReturningToSpawn;
                }
                break;

            case Step.ReturningToSpawn:
                if (!ArenaModule.OnSpawn || ArenaLoadoutModule.ApplyPending)
                    break;

                if (localWins >= RoundsToWin || rivalWins >= RoundsToWin)
                {
                    bool won = localWins > rivalWins;
                    MatchmakingModule.FinishBotMatch();
                    EventFlagRepository.Set(won ? GameFlags.Arena.LoseFlag : GameFlags.Arena.WinFlag, false);
                    EventFlagRepository.Set(won ? GameFlags.Arena.WinFlag : GameFlags.Arena.LoseFlag, true);
                    ToastService.Show($"{(won ? "Victory" : "Defeat")}  {localWins}-{rivalWins}");
                    step = Step.MatchOver;
                    Log.Info($"[ROUND] match over: {(won ? "WON" : "LOST")} {localWins}-{rivalWins}, ending flag {(won ? GameFlags.Arena.WinFlag : GameFlags.Arena.LoseFlag)} ON");
                    if (freeForAll && !won && ffaWins.FirstOrDefault(entry => entry.Value >= RoundsToWin) is { Key: not 0 } winner)
                        ToastService.Show($"{ShortName(winner.Key)} wins the match");
                    break;
                }
                StartRound(now);
                break;

            case Step.MatchOver:
                break;
        }

        bool inPlay = step is Step.Fighting or Step.RoundOver or Step.ReturningToSpawn;
        ShowClock(local, inPlay ? ClockSeconds(now) : null);
        if (inPlay)
        {
            ArenaLoadoutModule.HoldLevel(local);
            OneUltimatePerRound(local);
        }
        else
        {
            ArenaLoadoutModule.ForgetLevelHold();
            ResetUltimate();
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
        foreach ((ulong id, Fighter fighter) in fighters.Where(entry => now - entry.Value.LastSeenMs >= GoneMs).ToList())
        {
            fighters.Remove(id);
            Log.Info($"[ROUND] {(fighter.IsTeammate ? "teammate" : "rival")} {id:X} not seen for {GoneMs / 1000} s: left the match");
        }
    }

    /// <summary>
    /// The local player is out: watches the team, which still fights or fought until a moment ago (in a Free-for-All `team` is
    /// every other player, so they watch whoever still stands).
    /// </summary>
    static void Spectate(LocalPlayer local, List<Player> team)
    {
        List<Player> standing = [.. team.Where(player => fighters.TryGetValue(player.SessionId, out Fighter? fighter) && !fighter.IsOut)];
        if (!ArenaSpectateModule.IsOn)
        {
            if (step != Step.Fighting || standing.Count == 0)
                return;
            ArenaSpectateModule.Start(freeForAll ? "the players still standing" : "your team");
        }
        ArenaSpectateModule.Update(local, team, standing);
    }

    /// <summary>
    /// A round is on: who is out, the warning, the overtime with its drain and its HP judgement.
    /// </summary>
    static void Fight(LocalPlayer local, List<Player> rivals, long now)
    {
        var sync = MatchmakingModule.BotMatch;
        if (sync is { Host: false } && sync.TryReceive(out int winner, out bool timed))
        {
            Outcome verdict = winner == -1 ? Outcome.Draw : winner == MatchTeams.Own?.Team ? Outcome.Won : Outcome.Lost;
            ProtectPlayer(now);
            EndRound(verdict, timed, now);
            return;
        }
        Fighter[] team = [.. fighters.Values.Where(fighter => fighter.IsTeammate)];
        Fighter[] against = [.. fighters.Values.Where(fighter => !fighter.IsTeammate)];
        if (against.Length == 0)
        {
            // Nobody ever came (a match without matchmaking): wait. Everyone left: GoneMs is over, the match is won.
            if (rivalsCame && sync == null)
                WinWithoutRivals(now);
            else if (rivalsCame && sync is { Host: true })
                EndRound(Outcome.Won, false, now);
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
            Log.Info("[ROUND] the local player is out of the round");
            // The killfeed: the loser's game reports it, as in a Battle Royale. Who the overtime takes out is no kill.
            if (!overtime)
                KillFeedModule.ReportArenaKill(local, KillerOf(local, rivals));
        }

        if ((freeForAll ? FreeForAllDecided(against) : TeamsDecided(team, against)) is { } decided)
        {
            if (teamOutSinceMs == 0)
            {
                teamOutSinceMs = now;
                ProtectPlayer(now);
            }
            if (sync is { Host: false } || now - teamOutSinceMs < VerdictAfterMs)
                return;
            EndRound(decided.Outcome, timed: overtime, now, decided.Winner);
            return;
        }

        if (!overtime)
        {
            if (!warned && fought >= RoundLimitMs - WarnLeftMs)
            {
                warned = true;
                ToastService.Show("One minute left!");
            }
            return;
        }

        if (!overtimeSaid)
        {
            overtimeSaid = true;
            lastDrainMs = now;
            ToastService.Show("Overtime! HP drains until someone falls");
            Log.Info("[ROUND] overtime: HP drains");
        }

        if (fought >= RoundLimitMs + OvertimeMs)
        {
            if (sync is { Host: false })
                return;
            // No team fell in the overtime: the one with more HP wins.
            float own = localOut ? 0f : (float)local.HealthPoints / Math.Max(1u, local.MaxHealthPoints);
            if (freeForAll)
            {
                (Outcome judged, ulong winnerB) = JudgeFreeForAll(own, against);
                EndRound(judged, timed: true, now, winnerB);
                return;
            }
            float localShare = team.Select(HealthLeft).Append(own).Average();
            float rivalShare = against.Average(HealthLeft);
            Outcome outcome = Math.Abs(localShare - rivalShare) < DrawWithin ? Outcome.Draw : localShare > rivalShare ? Outcome.Won : Outcome.Lost;
            Log.Info($"[ROUND] overtime over: HP {localShare:P1} / {rivalShare:P1}");
            EndRound(outcome, timed: true, now);
            return;
        }

        // Drain this game's own player, never below 1 HP: the 1 HP rule then takes them out.
        long elapsed = now - lastDrainMs;
        if (localOut || elapsed < DrainEveryMs)
            return;
        lastDrainMs = now;
        uint take = (uint)Math.Max(1, Math.Round(local.MaxHealthPoints * OvertimeDrainPerSecond * elapsed / 1000.0));
        uint drained = local.HealthPoints > take + BeatenHp ? local.HealthPoints - take : BeatenHp;
        local.SetHealthPoints(drained);
    }

    static float HealthLeft(Fighter fighter) => fighter.IsOut ? 0f : fighter.Health;

    /// <summary>
    /// Two teams: the round is decided once every player of a team is out (both at once = a draw); null while both fight.
    /// </summary>
    static (Outcome Outcome, ulong Winner)? TeamsDecided(Fighter[] team, Fighter[] against)
    {
        bool teamOut = localOut && team.All(fighter => fighter.IsOut);
        bool rivalsOut = against.All(fighter => fighter.IsOut);
        if (!teamOut && !rivalsOut)
            return null;
        return (teamOut && rivalsOut ? Outcome.Draw : rivalsOut ? Outcome.Won : Outcome.Lost, 0);
    }

    /// <summary>
    /// A Free-for-All: the round is decided once one player or nobody stands; that player won it (0 = the local player or nobody).
    /// Null while two or more stand.
    /// </summary>
    static (Outcome Outcome, ulong Winner)? FreeForAllDecided(Fighter[] against)
    {
        Fighter[] standing = [.. against.Where(fighter => !fighter.IsOut)];
        int count = standing.Length + (localOut ? 0 : 1);
        if (count > 1)
            return null;
        return !localOut ? (Outcome.Won, 0) : standing.Length == 1 ? (Outcome.Lost, standing[0].SteamId) : (Outcome.Draw, 0);
    }

    /// <summary>
    /// A Free-for-All's overtime is over with two or more standing: the one with the most HP in percent of their maximum won the
    /// round; a second one within DrawWithin of the top makes it a draw. `own`: the local player's share (0 when out).
    /// </summary>
    static (Outcome, ulong Winner) JudgeFreeForAll(float own, Fighter[] against)
    {
        var shares = against.Where(fighter => !fighter.IsOut).Select(fighter => (fighter.SteamId, Share: fighter.Health)).ToList();
        if (!localOut)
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
    static Player? KillerOf(LocalPlayer local, List<Player> rivals)
    {
        ulong attacker = local.LastAttacker;
        return rivals.FirstOrDefault(rival => rival.Handle == attacker) ?? (rivals.Count == 1 ? rivals[0] : null);
    }

    static void WinWithoutRivals(long now)
    {
        localWins = RoundsToWin;
        Log.Info("[ROUND] no rival left: the match is won");
        ToastService.Show("Every rival left: you win!");
        StopRound(now);
    }

    static void StartRound(long now)
    {
        everyoneSeenUp = localOut = false;
        teamOutSinceMs = 0;
        foreach (Fighter fighter in fighters.Values)
        {
            fighter.IsOut = false;
            fighter.LastSeenMs = now; // nobody was looked at during the reset
        }
        screenBlack = false;
        warned = overtimeSaid = false;
        ResetUltimate(); // the kit was just applied: the gauge is filled for this round from here
        fightSinceMs = now;
        invincibleUntilMs = now + InvincibleAfterStartMs;
        step = Step.Fighting;
        Log.Info($"[ROUND] round {RoundNumber()} starts, score {localWins}-{rivalWins} (this player first)");
        ToastService.Show($"Round {RoundNumber()}: fight!");
    }

    /// <summary>
    /// The fight is over: an attack still on its way must not count, not now and not in the next round.
    /// </summary>
    static void ProtectPlayer(long now)
    {
        EventFlagRepository.Set(GameFlags.Arena.InvincibleFlag, true);
        invincibleSinceMs = now;
        invincibleUntilMs = 0;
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
        if (MatchmakingModule.BotMatch is { Host: true } sync)
        {
            if (MatchTeams.Own is not { } own)
                return;
            int winnerC = outcome == Outcome.Draw ? -1 : outcome == Outcome.Won ? own.Team : 1 - own.Team;
            if (!sync.Publish(winnerC, timed))
                return;
        }
        StopRound(now);
        int round = RoundNumber(); // before the score changes
        if (outcome != Outcome.Draw)
            roundsDecided++;
        if (outcome == Outcome.Won)
            localWins++;
        else if (outcome == Outcome.Lost && !freeForAll)
            rivalWins++;
        else if (outcome == Outcome.Lost)
        {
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
        ToastService.Show(line);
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
        string name = CustomRoomModule.NameOf(player);
        return name.Length <= 14 ? name : name[..13] + ".";
    }

    /// <summary>
    /// The round being played: a draw is played again under the same number.
    /// </summary>
    static int RoundNumber() => roundsDecided + 1;

    /// <summary>
    /// The seconds the clock shows: counting down while a round is fought (0 in the overtime), held at the round end until the
    /// player goes back to its spawn, then the next round's full limit.
    /// </summary>
    static uint ClockSeconds(long now) => step switch
    {
        Step.Fighting => (uint)((Math.Max(0, RoundLimitMs - (now - fightSinceMs)) + 999) / 1000),
        Step.RoundOver => clockAtRoundEnd,
        _ => (uint)(RoundLimitMs / 1000),
    };

    /// <summary>
    /// The rune counter shows `seconds`; null = no clock: the rune count from before the clock comes back.
    /// </summary>
    static void ShowClock(LocalPlayer local, uint? seconds)
    {
        LocalPlayerData data = local.GetData();
        if (seconds is null)
        {
            if (savedRunes is { } saved)
            {
                if (saved.Data.IsSame(data))
                {
                    data.Runes = saved.Runes;
                    Log.Info($"[ROUND] clock off: rune count {saved.Runes} put back");
                }
                savedRunes = null;
            }
            return;
        }

        uint runes = data.Runes;
        if (savedRunes is null)
        {
            savedRunes = (data, runes);
            Log.Info($"[ROUND] clock on: rune count {runes} kept, the counter shows the round's seconds left");
        }
        if (runes != seconds.Value)
            data.Runes = seconds.Value;
    }

    /// <summary>
    /// Every round starts with the ultimate full; once it was full and drops (used), it may fall further (an ultimate that drains
    /// as it plays is never cut short) but never rise again (no recharge from hits) until the next round.
    /// </summary>
    static void OneUltimatePerRound(LocalPlayer local)
    {
        if (local.GetUltimate() is not { } ultimate)
            return;
        float charge = ultimate.Charge, needed = ultimate.Needed;

        if (ultimateLowSinceUsed is float low)
        {
            if (charge > low)
                ultimate.SetCharge(low);
            else
                ultimateLowSinceUsed = charge;
            return;
        }

        if (charge >= needed * UltimateFullWithin)
            ultimateSeenFull = true;
        else if (ultimateSeenFull)
        {
            ultimateLowSinceUsed = charge;
            Log.Info($"[ROUND] ultimate used ({charge:F1} / {needed:F1}): none more this round");
        }
        else
        {
            ultimate.SetCharge(needed);
            Log.Info($"[ROUND] ultimate filled for this round ({charge:F1} -> {needed:F1})");
        }
    }

    static void ResetUltimate()
    {
        ultimateSeenFull = false;
        ultimateLowSinceUsed = null;
    }

    /// <summary>
    /// Every tick in the arena: the invincible flag may be ON only between a team being out and InvincibleAfterStartMs into the next
    /// round (or the ending, after the last round), and never longer than MaxInvincibleMs. Anything else (the next round is on,
    /// a flag left from an earlier game) turns it OFF at once.
    /// </summary>
    static void LimitInvincibility(long now)
    {
        if (!EventFlagRepository.IsOn(GameFlags.Arena.InvincibleFlag))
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
        else if (step == Step.Fighting && teamOutSinceMs == 0 && (invincibleUntilMs == 0 || now >= invincibleUntilMs))
            reason = $"round {RoundNumber()} is on";

        if (reason is null)
            return;

        EventFlagRepository.Set(GameFlags.Arena.InvincibleFlag, false);
        Log.Info($"[ROUND] invincible flag {GameFlags.Arena.InvincibleFlag} OFF: {reason} ({(now - invincibleSinceMs) / 1000.0:F1} s ON)");
        invincibleSinceMs = 0;
        invincibleUntilMs = 0;
    }

    static void TurnOff(uint flag, string name)
    {
        if (!EventFlagRepository.IsOn(flag))
            return;
        EventFlagRepository.Set(flag, false);
        Log.Info($"[ROUND] {name} flag {flag} OFF");
    }

    /// <summary>
    /// Out of the Arena match: forget it (Update turns the immortal and invincible flags OFF).
    /// </summary>
    static void Stop()
    {
        Log.Info($"[ROUND] Arena match left (step {step}, score {localWins}-{rivalWins})");
        step = Step.Off;
    }
}
