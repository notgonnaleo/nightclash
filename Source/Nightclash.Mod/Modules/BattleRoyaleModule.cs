using System.Diagnostics;
using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The Battle Royale match rules (re/PROJECT_SCOPE.md, Battle Royale). Runs in every game of the session; each game acts on
/// its own player and its own clock. Today: the free Day 1 and the deathmatch circle.
///
/// Free Day 1 (§1): Day 1 and Night 1 are one free phase with no Night's Tide. The clock is slowed so that 07:00 to
/// Day1End takes Day1Seconds of real time (the first circle starts at 12:30, so it never starts); at Day1End the host sets
/// the game's own "night 1 done" flag and the game's morning follows (Day 2 at 07:00, vanilla tide schedule).
///
/// Fast Day 2: once Day 2's morning is back, the clock runs so that 07:00 to 23:59:59 takes Day2Seconds of real time. The
/// circle is computed from the clock (MEMORY_MAP §16), so the whole vanilla tide schedule shrinks in proportion. The night bosses are removed by our event changes on the Battle Royale card (Nightclash.Tools
/// BattleRoyaleEvents), so Night 2 has no boss either.
///
/// Deathmatch (§1): when Night 2's circle reaches its vanilla final size (the night clock holds at 23:59:59, radius 40 m) the
/// deathmatch starts (a toast; from then on a death is a defeat, IsDeathmatch). After DeathmatchHoldSeconds the final circle
/// closes to 0 over DeathmatchCloseSeconds (a second toast), so the tide covers the whole map.
/// </summary>
public static class BattleRoyaleModule
{
    // The game's own flags (MEMORY_MAP §16, archive/research/M5-no-boss-nights.md).
    const uint NightOneDoneFlag = 7502; // set by the host: the night is over, the morning follows
    const uint NightOneIntervalFlag = 7503; // the host's events pass "night 1 over" to every game
    const uint DayTwoFlag = 7505;

    /// <summary>
    /// The host ends Day 1 at this time, well before the first circle (12:30).
    /// </summary>
    static readonly ClockTime Day1End = new(11, 50, 0);

    /// <summary>
    /// The game resets the clock to 07:00 about 20 s after Day 2's flag: the slow speed stays until the clock is back before
    /// this time, or at the latest until it reaches SlowUntil (the reset never came).
    /// </summary>
    static readonly ClockTime MorningBackBefore = new(10, 0, 0);
    static readonly ClockTime SlowUntil = new(12, 20, 0);

    /// <summary>
    /// The speed a normal expedition runs at, when we never read a faster one.
    /// </summary>
    const float VanillaSpeed = 72.9f;

    /// <summary>
    /// Real seconds of the free Day 1 (console variable br_day1_secs; 0 = vanilla clock). 7 minutes (Leonardo 2026-12-11).
    /// </summary>
    public static int Day1Seconds { get; set; } = 420;

    /// <summary>
    /// Real seconds of Day 2 from 07:00 to the night clock's hold at 23:59:59 (console variable br_day2_secs; 0 = vanilla
    /// speed, about 14 minutes). 7 minutes (Leonardo 2026-12-11).
    /// </summary>
    public static int Day2Seconds { get; set; } = 420;

    /// <summary>
    /// Clock seconds from 07:00 to 23:59:59.
    /// </summary>
    static readonly float DayClockSeconds = new ClockTime(23, 59, 59).TotalSeconds - new ClockTime(7, 0, 0).TotalSeconds;

    /// <summary>
    /// The night clock holds here once Night 2's circle is at its final size (MEMORY_MAP §16).
    /// </summary>
    static readonly ClockTime NightHold = new(23, 59, 59);

    const string DeathmatchToast = "Deathmatch started, you are on your own now.";
    const string NoMercyToast = "No mercy, good luck";

    /// <summary>
    /// Real seconds the deathmatch circle holds its vanilla final size (console br_dm_hold_secs; 2 minutes, Leonardo 2026-12-11).
    /// </summary>
    public static int DeathmatchHoldSeconds { get; set; } = 120;

    /// <summary>
    /// Real seconds the final circle takes to close from its size to 0 (console br_dm_close_secs).
    /// </summary>
    public static int DeathmatchCloseSeconds { get; set; } = 60;

    /// <summary>
    /// The deathmatch is on: from now a death is a defeat.
    /// </summary>
    public static bool IsDeathmatch => deathmatchSince is not null;

    /// <summary>
    /// Day 2 has begun (the game's own flag; before it: the free Day 1 and Night 1, no tide).
    /// </summary>
    public static bool IsDayTwo(nint exeBase) => EventFlagRepository.IsOn(exeBase, DayTwoFlag);

    /// <summary>
    /// No circle of the tide is closing: the free Day 1, or Day 2's morning before its first circle (12:30; the clock is back
    /// at 07:00 some 20 s after Day 2's flag). A place recorded on Day 1 is then inside the play area.
    /// </summary>
    public static bool NoCircleClosing(nint exeBase) =>
        !IsDayTwo(exeBase) || (dayTwoMorningSeen && NightTideRepository.GetClock(exeBase) is { } clock && clock.Time.IsBefore(SlowUntil));

    static float? vanillaSpeed;
    static bool slowed;
    static bool dayTwoSpeedLogged;
    static bool dayOneEndSent;
    static bool active;
    static bool dayTwoMorningSeen;
    static long? deathmatchSince; // Stopwatch timestamp
    static float closeFrom;
    static bool closing;
    static long lastCloseLog;

    public static void Update(nint exeBase, List<Player> players)
    {
        Player? local = players.Find(p => p.IsLocalPlayer);
        bool inMatch = MatchModeModule.Current == MatchMode.BattleRoyale && local is { IsPlayerAtRoundtable: false };
        if (!inMatch)
        {
            if (active)
                Reset("left the match");
            return;
        }

        PlayAreaClock? clock = NightTideRepository.GetClock(exeBase);
        if (clock is null)
            return;

        if (!active)
        {
            active = true;
            Log.Info($"[BR] match: clock {clock.Time} speed {clock.Speed:F1} radius {clock.Radius:F1}");
        }

        UpdateFreeDayOne(exeBase, clock);
        UpdateDeathmatch(exeBase, clock);
    }

    static void UpdateDeathmatch(nint exeBase, PlayAreaClock clock)
    {
        if (deathmatchSince is null)
        {
            if (!EventFlagRepository.IsOn(exeBase, DayTwoFlag))
                return;

            // Day 2's flag comes about 20 s before the game resets the clock to the morning: a night clock in that window
            // (only a console jump makes one) is still Day 1's.
            if (clock.Time.IsBefore(MorningBackBefore))
                dayTwoMorningSeen = true;
            if (!dayTwoMorningSeen || clock.Time.IsBefore(NightHold) || clock.Radius <= 0)
                return;

            deathmatchSince = Stopwatch.GetTimestamp();
            closeFrom = clock.Radius;
            ToastService.Show(DeathmatchToast);
            Log.Info($"[BR] deathmatch started at {clock.Time}, radius {clock.Radius:F2}: closes in {DeathmatchHoldSeconds} s");
            return;
        }

        double elapsed = Stopwatch.GetElapsedTime(deathmatchSince.Value).TotalSeconds;
        if (elapsed < DeathmatchHoldSeconds)
            return;

        if (!closing)
        {
            closing = true;
            ToastService.Show(NoMercyToast);
            Log.Info($"[BR] deathmatch: the circle closes from {closeFrom:F2} to 0 in {DeathmatchCloseSeconds} s");
        }

        double progress = DeathmatchCloseSeconds <= 0 ? 1 : Math.Min(1, (elapsed - DeathmatchHoldSeconds) / DeathmatchCloseSeconds);
        float radius = (float)(closeFrom * (1 - progress));

        if (Stopwatch.GetElapsedTime(lastCloseLog).TotalSeconds >= 5)
        {
            lastCloseLog = Stopwatch.GetTimestamp();
            Log.Info($"[BR] deathmatch closing: radius {radius:F2} (live {clock.Radius:F2})");
        }
        NightTideRepository.SetFinalRadius(exeBase, radius);
    }

    static void UpdateFreeDayOne(nint exeBase, PlayAreaClock clock)
    {
        if (EventFlagRepository.IsOn(exeBase, DayTwoFlag))
        {
            UpdateDayTwoSpeed(exeBase, clock);
            return;
        }

        if (Day1Seconds <= 0)
            return;

        if (EventFlagRepository.IsOn(exeBase, NightOneDoneFlag) || EventFlagRepository.IsOn(exeBase, NightOneIntervalFlag))
            return;

        float target = (Day1End.TotalSeconds - new ClockTime(7, 0, 0).TotalSeconds) / (float)Day1Seconds;
        if (vanillaSpeed is null && clock.Speed > target * 1.5f)
            vanillaSpeed = clock.Speed;

        if (Math.Abs(clock.Speed - target) > 0.05f)
        {
            NightTideRepository.SetSpeed(exeBase, target);
            if (!slowed)
                Log.Info($"[BR] free Day 1: clock speed {clock.Speed:F1} -> {target:F1} ({Day1Seconds} s until {Day1End})");
        }
        slowed = true;

        bool host = SessionRepository.GetRole(exeBase) != SessionRole.Client;
        if (host && !dayOneEndSent && !clock.Time.IsBefore(Day1End))
        {
            dayOneEndSent = true;
            EventFlagRepository.Set(exeBase, NightOneDoneFlag, true);
            Log.Info($"[BR] Day 1 is over at {clock.Time}: flag {NightOneDoneFlag} set, Day 2 follows");
        }
    }

    /// <summary>
    /// Day 2: once the morning is back (Day 1's slow speed stays until then), the clock runs at the speed that makes the day
    /// last Day2Seconds. Written again whenever it differs, so a console change takes effect at once.
    /// </summary>
    static void UpdateDayTwoSpeed(nint exeBase, PlayAreaClock clock)
    {
        bool morningBack = clock.Time.IsBefore(MorningBackBefore) || !clock.Time.IsBefore(SlowUntil);
        if (!morningBack)
            return;

        float? target = Day2Seconds > 0 ? DayClockSeconds / Day2Seconds : slowed ? vanillaSpeed ?? VanillaSpeed : null;
        slowed = false;
        if (target is not { } speed || Math.Abs(clock.Speed - speed) <= 0.05f)
            return;

        NightTideRepository.SetSpeed(exeBase, speed);
        if (!dayTwoSpeedLogged)
        {
            dayTwoSpeedLogged = true;
            string length = Day2Seconds > 0 ? $"{Day2Seconds} s until the night" : "vanilla";
            Log.Info($"[BR] Day 2 has begun at {clock.Time}: clock speed {clock.Speed:F1} -> {speed:F1} ({length})");
        }
    }

    static void Reset(string why)
    {
        Log.Info($"[BR] {why}: rules reset");
        active = false;
        slowed = false;
        dayTwoSpeedLogged = false;
        dayOneEndSent = false;
        vanillaSpeed = null;
        dayTwoMorningSeen = false;
        deathmatchSince = null;
        closing = false;
    }

    /// <summary>
    /// Console `br`: the rules' state in one line.
    /// </summary>
    public static string Describe(nint exeBase)
    {
        PlayAreaClock? clock = NightTideRepository.GetClock(exeBase);
        string clockText = clock is null ? "no clock" : $"clock {clock.Time} speed {clock.Speed:F1} radius {clock.Radius:F1}";
        return $"mode {MatchModeModule.Current}, {(active ? "in a match" : "not in a match")}, {clockText}, " +
               $"free Day 1 {(slowed ? "slowed" : "off")} ({Day1Seconds} s), Day 1 end {(dayOneEndSent ? "sent" : "not sent")}, " +
               $"Day 2 {(Day2Seconds > 0 ? $"{Day2Seconds} s" : "vanilla")}, " +
               $"deathmatch {DescribeDeathmatch()}, " +
               $"flags 7502={On(exeBase, NightOneDoneFlag)} 7503={On(exeBase, NightOneIntervalFlag)} 7505={On(exeBase, DayTwoFlag)}";
    }

    static string DescribeDeathmatch()
    {
        if (deathmatchSince is not { } since)
            return "off";
        int seconds = (int)Stopwatch.GetElapsedTime(since).TotalSeconds;
        return closing ? $"closing ({seconds} s)" : $"holding ({seconds}/{DeathmatchHoldSeconds} s)";
    }

    static int On(nint exeBase, uint flag) => EventFlagRepository.IsOn(exeBase, flag) ? 1 : 0;
}
