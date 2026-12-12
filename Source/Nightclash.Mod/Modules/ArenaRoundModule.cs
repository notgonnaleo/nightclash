using Nightclash.Mod.Game;
using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;
using Nightclash.Mod.Services;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The rounds of a 1v1 Arena match, first to RoundsToWin. Every game runs the same rules on what it sees and acts only on its
/// own player and screen, so the two games agree without talking:
/// - For the whole match the local player is immortal (ImmortalFlag): a hit stops at 1 HP, nobody goes down.
/// - A round ends when a player is at 1 HP: the local player = round lost, the rival = round won, both at once = a draw
///   (nobody scores, the round is played again). It only counts once both players were seen above 1 HP in this round.
/// - A round lasts RoundLimitMs ("One minute left!" a minute before). Then the overtime: for up to OvertimeMs each game drains
///   its own player's HP (OvertimeDrainPerSecond of the maximum), so the first at 1 HP loses; nobody by then = the side with
///   more HP in percent of its maximum wins (closer than DrawWithin = a draw).
/// - The rune counter shows the round's seconds left (the real rune count comes back when the match is over).
/// - One ultimate per round: every round starts with the gauge full; once used it does not charge again until the next round.
/// - The level stays at 15 while the rounds are played (ArenaLoadoutModule.HoldLevel).
/// - Between rounds the screen goes black (the player frozen), the player goes back to its spawn, the kit is applied again
///   (level 15, the used consumables back, HP / FP / flasks full) and the screen comes back. The next round starts once the
///   kit is applied.
/// - From the round end until InvincibleAfterStartMs into the next round the player takes no damage (InvincibleFlag), so an
///   attack thrown at the end of a round cannot land in the next; after the last round it stays through the ending. The flag
///   is only ever ON in that window and never longer than MaxInvincibleMs: every tick checks it and turns it OFF otherwise.
/// - Once a side has RoundsToWin the last reset still runs, then each game plays its own ending (WinFlag / LoseFlag: the player
///   frozen, the victory or failure banner, 10 s later the expedition result and the way back to the Roundtable).
/// The messages ("Round 1: fight!", "Round 1: you won (1-0)", ...) are the game's toasts (ToastService).
/// </summary>
public static class ArenaRoundModule
{
    public const int RoundsToWin = 2;

    /// <summary>
    /// A player at this HP or less lost the round (immortality stops a hit at 1 HP).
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
    /// HP fractions closer than this are a draw when the overtime ends with nobody at 1 HP.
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
    static int localWins, rivalWins;

    internal static string DebugStatus => step == Step.Off
        ? step.ToString()
        : $"{step}  {localWins}-{rivalWins}  ({ClockSeconds(Environment.TickCount64)}s)";
    static bool bothSeenUp; // both players above BeatenHp since this round started
    static long fightSinceMs; // when this round started (the screen came back)
    static bool warned, overtimeSaid;
    static long lastDrainMs;
    static uint clockAtRoundEnd; // the seconds the clock showed when the round ended, held until the reset
    static long roundOverAtMs;
    static bool screenBlack;
    static long invincibleSinceMs; // when the invincible flag was seen ON, 0 = it is OFF
    static long invincibleUntilMs; // when the next round's invincibility ends, 0 = no round started since the flag went ON

    // The rune counter shows the clock: the player data and its rune count from before the first write, null = not shown.
    static (nint GameData, uint Runes)? savedRunes;

    // One ultimate per round: seen full this round, and the lowest charge since it was used (null = not used yet).
    static bool ultimateSeenFull;
    static float? ultimateLowSinceUsed;

    public static void Update(nint exeBase, List<Player> players)
    {
        Player? local = players.FirstOrDefault(p => p.IsLocalPlayer);
        if (local is null)
            return; // title screen or loading

        if (local.IsPlayerAtRoundtable || MatchModeModule.Current != MatchMode.Arena)
        {
            if (step != Step.Off)
                Stop();
            // Never leave the player immortal or invincible outside a match (the flags are saved with the game, so also after a quit).
            // In a Battle Royale match the BR modules hold them (the winner's immortality, the respawn's invincibility) and clear
            // them themselves; back at the Roundtable this cleans up anyway.
            bool battleRoyaleMatch = MatchModeModule.Current == MatchMode.BattleRoyale && !local.IsPlayerAtRoundtable;
            if (!battleRoyaleMatch)
            {
                TurnOff(exeBase, GameFlags.Arena.ImmortalFlag, "immortal");
                TurnOff(exeBase, GameFlags.Arena.InvincibleFlag, "invincible");
            }
            invincibleSinceMs = invincibleUntilMs = 0;
            ArenaLoadoutModule.ForgetLevelHold();
            ResetUltimate();
            savedRunes = null; // a new PlayerGameData: the old rune count belongs to it
            return;
        }

        long now = Environment.TickCount64;
        Player? rival = players.FirstOrDefault(p => !p.IsLocalPlayer);
        LimitInvincibility(exeBase, now);

        switch (step)
        {
            case Step.Off:
                if (!ArenaModule.OnSpawn || ArenaLoadoutModule.ApplyPending)
                    return;
                if (MatchmakingModule.MatchedMode == MatchMode.Arena && rival is not { Team: TeamType.Indiscriminate })
                    return;

                EventFlagRepository.Set(exeBase, GameFlags.Arena.ImmortalFlag, true);
                localWins = rivalWins = 0;
                Log.Info($"[ROUND] Arena match started (first to {RoundsToWin}), immortal flag {GameFlags.Arena.ImmortalFlag} ON");
                StartRound(now);
                break;

            case Step.Fighting:
                Fight(exeBase, local, rival, now);
                break;

            case Step.RoundOver:
                if (!screenBlack && now - roundOverAtMs >= BlackScreenAfterMs)
                {
                    EventFlagRepository.Set(exeBase, GameFlags.Arena.BlackScreenFlag, true);
                    screenBlack = true;
                }
                if (now - roundOverAtMs >= ReturnToSpawnAfterMs)
                {
                    ArenaModule.ReturnToSpawn(exeBase, local);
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
                    EventFlagRepository.Set(exeBase, won ? GameFlags.Arena.WinFlag : GameFlags.Arena.LoseFlag, true);
                    step = Step.MatchOver;
                    Log.Info($"[ROUND] match over: {(won ? "WON" : "LOST")} {localWins}-{rivalWins}, ending flag {(won ? GameFlags.Arena.WinFlag : GameFlags.Arena.LoseFlag)} ON");
                    break;
                }
                StartRound(now);
                break;

            case Step.MatchOver:
                break;
        }

        bool inPlay = step is Step.Fighting or Step.RoundOver or Step.ReturningToSpawn;
        ShowClock(exeBase, local, inPlay ? ClockSeconds(now) : null);
        if (inPlay)
        {
            ArenaLoadoutModule.HoldLevel(exeBase, local);
            OneUltimatePerRound(local);
        }
        else
        {
            ArenaLoadoutModule.ForgetLevelHold();
            ResetUltimate();
        }
    }

    /// <summary>
    /// A round is on: the 1 HP rule, the warning, the overtime with its drain and its HP judgement.
    /// </summary>
    static void Fight(nint exeBase, Player local, Player? rival, long now)
    {
        if (rival is null)
            return; // the rival's character is not loaded (yet)

        bool localBeaten = local.HealthPoints <= BeatenHp;
        bool rivalBeaten = rival.HealthPoints <= BeatenHp;
        if (!bothSeenUp)
        {
            // After a reset the rival's HP reaches this game a moment later: wait until both are really up.
            if (!localBeaten && !rivalBeaten)
            {
                bothSeenUp = true;
                Log.Info($"[ROUND] round {RoundNumber()}: both players up (HP {local.HealthPoints} / {rival.HealthPoints}), fight");
            }
            return;
        }

        long fought = now - fightSinceMs;
        bool overtime = fought >= RoundLimitMs;
        if (localBeaten || rivalBeaten)
        {
            Outcome outcome = localBeaten && rivalBeaten ? Outcome.Draw : rivalBeaten ? Outcome.Won : Outcome.Lost;
            EndRound(exeBase, local, rival, outcome, timed: overtime, now);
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
            // Nobody fell in the overtime: the side with more HP in percent of its maximum wins.
            float localShare = (float)local.HealthPoints / Math.Max(1u, local.MaxHealthPoints);
            float rivalShare = (float)rival.HealthPoints / Math.Max(1u, rival.MaxHealthPoints);
            Outcome outcome = Math.Abs(localShare - rivalShare) < DrawWithin ? Outcome.Draw : localShare > rivalShare ? Outcome.Won : Outcome.Lost;
            Log.Info($"[ROUND] overtime over: HP {localShare:P1} / {rivalShare:P1}");
            EndRound(exeBase, local, rival, outcome, timed: true, now);
            return;
        }

        // Drain this game's own player, never below 1 HP: the 1 HP rule then ends the round.
        long elapsed = now - lastDrainMs;
        if (elapsed < DrainEveryMs)
            return;
        lastDrainMs = now;
        uint take = (uint)Math.Max(1, Math.Round(local.MaxHealthPoints * OvertimeDrainPerSecond * elapsed / 1000.0));
        uint drained = local.HealthPoints > take + BeatenHp ? local.HealthPoints - take : BeatenHp;
        PlayerRepository.SetLocalHp(local, drained);
    }

    static void StartRound(long now)
    {
        bothSeenUp = false;
        screenBlack = false;
        warned = overtimeSaid = false;
        ResetUltimate(); // the kit was just applied: the gauge is filled for this round from here
        fightSinceMs = now;
        invincibleUntilMs = now + InvincibleAfterStartMs;
        step = Step.Fighting;
        Log.Info($"[ROUND] round {RoundNumber()} starts, score {localWins}-{rivalWins} (this player first)");
        ToastService.Show($"Round {RoundNumber()}: fight!");
    }

    static void EndRound(nint exeBase, Player local, Player rival, Outcome outcome, bool timed, long now)
    {
        // At once, before anything else: an attack still on its way must not count in the next round.
        EventFlagRepository.Set(exeBase, GameFlags.Arena.InvincibleFlag, true);
        invincibleSinceMs = now;
        invincibleUntilMs = 0;

        clockAtRoundEnd = ClockSeconds(now);
        int round = RoundNumber(); // before the score changes
        if (outcome == Outcome.Won)
            localWins++;
        else if (outcome == Outcome.Lost)
            rivalWins++;

        string what = outcome switch
        {
            Outcome.Won => "you won",
            Outcome.Lost => "you lost",
            _ => "draw, played again",
        };
        string line = $"Round {round}: {(timed ? "time! " : "")}{what} ({localWins}-{rivalWins})";
        Log.Info($"[ROUND] round over: {line} (HP {local.HealthPoints} / {rival.HealthPoints})");
        ToastService.Show(line);

        // The killfeed: the loser's game reports it, as in a Battle Royale. A round lost on time is no kill.
        if (outcome == Outcome.Lost && !timed)
            KillFeedModule.ReportArenaKill(local, rival);

        roundOverAtMs = now;
        step = Step.RoundOver;
    }

    /// <summary>
    /// The round being played: a draw is played again under the same number.
    /// </summary>
    static int RoundNumber() => localWins + rivalWins + 1;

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
    static void ShowClock(nint exeBase, Player local, uint? seconds)
    {
        nint gameData = PlayerRepository.GetGameData(exeBase, local);
        if (seconds is null)
        {
            if (savedRunes is { } saved)
            {
                if (saved.GameData == gameData)
                {
                    GameMemory.Write(gameData + Offsets.PlayerGameData.Runes, saved.Runes);
                    Log.Info($"[ROUND] clock off: rune count {saved.Runes} put back");
                }
                savedRunes = null;
            }
            return;
        }

        uint runes = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.Runes);
        if (savedRunes is null)
        {
            savedRunes = (gameData, runes);
            Log.Info($"[ROUND] clock on: rune count {runes} kept, the counter shows the round's seconds left");
        }
        if (runes != seconds.Value)
            GameMemory.Write(gameData + Offsets.PlayerGameData.Runes, seconds.Value);
    }

    /// <summary>
    /// Every round starts with the ultimate full; once it was full and drops (used), it may fall further (an ultimate that drains
    /// as it plays is never cut short) but never rise again (no recharge from hits) until the next round.
    /// </summary>
    static void OneUltimatePerRound(Player local)
    {
        if (!PlayerRepository.TryGetUltimate(local, out nint gauges, out float charge, out float needed))
            return;

        if (ultimateLowSinceUsed is float low)
        {
            if (charge > low)
                PlayerRepository.SetUltimateCharge(gauges, low);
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
            PlayerRepository.SetUltimateCharge(gauges, needed);
            Log.Info($"[ROUND] ultimate filled for this round ({charge:F1} -> {needed:F1})");
        }
    }

    static void ResetUltimate()
    {
        ultimateSeenFull = false;
        ultimateLowSinceUsed = null;
    }

    /// <summary>
    /// Every tick in the arena: the invincible flag may be ON only between a round end and InvincibleAfterStartMs into the next
    /// round (or the ending, after the last round), and never longer than MaxInvincibleMs. Anything else (the next round is on,
    /// a flag left from an earlier game) turns it OFF at once.
    /// </summary>
    static void LimitInvincibility(nint exeBase, long now)
    {
        if (!EventFlagRepository.IsOn(exeBase, GameFlags.Arena.InvincibleFlag))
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
        else if (step == Step.Fighting && (invincibleUntilMs == 0 || now >= invincibleUntilMs))
            reason = $"round {RoundNumber()} is on";

        if (reason is null)
            return;

        EventFlagRepository.Set(exeBase, GameFlags.Arena.InvincibleFlag, false);
        Log.Info($"[ROUND] invincible flag {GameFlags.Arena.InvincibleFlag} OFF: {reason} ({(now - invincibleSinceMs) / 1000.0:F1} s ON)");
        invincibleSinceMs = 0;
        invincibleUntilMs = 0;
    }

    static void TurnOff(nint exeBase, uint flag, string name)
    {
        if (!EventFlagRepository.IsOn(exeBase, flag))
            return;
        EventFlagRepository.Set(exeBase, flag, false);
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
