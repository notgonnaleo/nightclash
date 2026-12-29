using System.Diagnostics;
using Nightclash.Mod.Models;
using Nightclash.Shared.ModFlags;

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
/// deathmatch starts (a toast and the sound of the night's arrival; from then on a death is a defeat, IsDeathmatch). After DeathmatchHoldSeconds the final circle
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
    static readonly ClockTime Day1End = new ClockTime { Hour = 11, Minute = 50, Second = 0 };

    /// <summary>
    /// The game resets the clock to 07:00 about 20 s after Day 2's flag: the slow speed stays until the clock is back before
    /// this time, or at the latest until it reaches SlowUntil (the reset never came).
    /// </summary>
    static readonly ClockTime MorningBackBefore = new ClockTime { Hour = 10, Minute = 0, Second = 0 };
    static readonly ClockTime SlowUntil = new ClockTime { Hour = 12, Minute = 20, Second = 0 };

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
    static readonly float DayClockSeconds = new ClockTime { Hour = 23, Minute = 59, Second = 59 }.TotalSeconds - new ClockTime { Hour = 7, Minute = 0, Second = 0 }.TotalSeconds;

    /// <summary>
    /// The night clock holds here once Night 2's circle is at its final size (MEMORY_MAP §16).
    /// </summary>
    static readonly ClockTime NightHold = new ClockTime { Hour = 23, Minute = 59, Second = 59 };

    const string DeathmatchToast = "Deathmatch started, you are on your own now.";
    const string TeamDeathmatchToast = "Deathmatch started, your team is on its own now.";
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

    static float? vanillaSpeed;
    static bool slowed;
    static bool dayTwoSpeedLogged;
    static bool dayOneEndSent;
    static bool active;
    static long matchSince; // Stopwatch timestamp
    static bool dayTwoMorningSeen;
    static long? deathmatchSince; // Stopwatch timestamp
    static float closeFrom;
    static bool closing;
    static long lastCloseLog;

    public static void Update(GameSnapshot snapshot)
    {
        Player? local = snapshot.Local;
        bool inMatch = MatchModeModule.Current == MatchMode.BattleRoyale && local is { IsPlayerAtRoundtable: false };
        if (!inMatch)
        {
            if (active)
                Reset("left the match");
            return;
        }

        NightTide? clock = NightTideRepository.GetNightTide();
        if (clock is null)
            return;

        if (!active)
        {
            active = true;
            matchSince = Stopwatch.GetTimestamp();
            Log.Info($"[BR] match: clock {clock.Time.Text} speed {clock.ClockSpeed:F1} radius {clock.CircleRadius:F1}");
        }

        UpdateFreeDayOne(snapshot, clock);
        UpdateDeathmatch(snapshot, clock);
    }

    /// <summary>
    /// The clock on the combat screen: the day and the time since the match started; in the deathmatch, red, the time until the circle
    /// closes, then the time until it is gone. Null outside a match.
    /// </summary>
    internal static HudTimer? GetHudTimer()
    {
        if (!active)
        {
            return null;
        }
        if (deathmatchSince != null)
        {
            double elapsed = Stopwatch.GetElapsedTime(deathmatchSince.Value).TotalSeconds;
            return new HudTimer
            {
                IsCentered = false,
                IsRed = true,
                Title = elapsed < DeathmatchHoldSeconds ? "Circle closes in" : "Circle closing",
                Time = HudTimerModule.GetTimeText(GetDeathmatchSecondsLeft(elapsed, DeathmatchHoldSeconds, DeathmatchCloseSeconds)),
            };
        }

        int day = EventFlagRepository.IsFlagOn(DayTwoFlag) == true ? 2 : 1;
        return new HudTimer
        {
            IsCentered = false,
            IsRed = false,
            Title = $"Day {day}",
            Time = HudTimerModule.GetTimeText((long)Stopwatch.GetElapsedTime(matchSince).TotalSeconds),
        };
    }

    /// <summary>
    /// The deathmatch clock this many seconds after it started, rounded up: until the circle starts to close, then until it is gone.
    /// </summary>
    internal static long GetDeathmatchSecondsLeft(double elapsedSeconds, int holdSeconds, int closeSeconds)
    {
        double end = elapsedSeconds < holdSeconds ? holdSeconds : holdSeconds + closeSeconds;
        return (long)Math.Ceiling(Math.Max(0, end - elapsedSeconds));
    }

    static void UpdateDeathmatch(GameSnapshot snapshot, NightTide clock)
    {
        if (deathmatchSince is null)
        {
            if (EventFlagRepository.IsFlagOn(DayTwoFlag) != true)
                return;

            // Day 2's flag comes about 20 s before the game resets the clock to the morning: a night clock in that window
            // (only a console jump makes one) is still Day 1's.
            if (clock.Time.TotalSeconds < MorningBackBefore.TotalSeconds)
                dayTwoMorningSeen = true;
            if (!IsDeathmatchStart(dayTwoMorningSeen, clock.Time, clock.CircleRadius))
                return;

            StartDeathmatch(snapshot, clock);
            return;
        }

        double elapsed = Stopwatch.GetElapsedTime(deathmatchSince.Value).TotalSeconds;
        if (elapsed < DeathmatchHoldSeconds)
            return;

        if (!closing)
        {
            closing = true;
            ToastRepository.ShowToast(NoMercyToast);
            Log.Info($"[BR] deathmatch: the circle closes from {closeFrom:F2} to 0 in {DeathmatchCloseSeconds} s");
        }

        float radius = GetDeathmatchRadius(closeFrom, elapsed, DeathmatchHoldSeconds, DeathmatchCloseSeconds);

        if (Stopwatch.GetElapsedTime(lastCloseLog).TotalSeconds >= 5)
        {
            lastCloseLog = Stopwatch.GetTimestamp();
            Log.Info($"[BR] deathmatch closing: radius {radius:F2} (live {clock.CircleRadius:F2})");
        }
        NightTideRepository.UpdateFinalCircleRadius(radius);
    }

    private static void StartDeathmatch(GameSnapshot snapshot, NightTide clock)
    {
        deathmatchSince = Stopwatch.GetTimestamp();
        closeFrom = clock.CircleRadius;
        ToastRepository.ShowToast(snapshot.Players.Any(MatchTeams.IsTeammate) ? TeamDeathmatchToast : DeathmatchToast);
        bool soundAsked = EventFlagRepository.UpdateFlag(GameFlags.BattleRoyale.DeathmatchSoundFlag, true);
        Log.Info($"[BR] deathmatch started at {clock.Time.Text}, radius {clock.CircleRadius:F2}: closes in {DeathmatchHoldSeconds} s, sound {(soundAsked ? "asked for" : "NOT asked for")}");
    }

    /// <summary>
    /// Console `deathmatch`: starts it now, on any day, for a quick test of the match's end. The answer to print.
    /// </summary>
    public static string StartDeathmatchNow(GameSnapshot snapshot)
    {
        NightTide? clock = NightTideRepository.GetNightTide();
        if (!active || clock == null)
        {
            return "Not in a Battle Royale match.";
        }
        if (IsDeathmatch)
        {
            return "The deathmatch is already on.";
        }
        StartDeathmatch(snapshot, clock);
        return "Deathmatch started in this game. Type it in the others too, then kill.";
    }

    /// <summary>
    /// Night 2's clock holds at its last second and the final circle is there. `dayTwoMorningSeen` false: it is still Day 1's night.
    /// </summary>
    internal static bool IsDeathmatchStart(bool dayTwoMorningSeen, ClockTime time, float circleRadius)
    {
        return dayTwoMorningSeen && time.TotalSeconds >= NightHold.TotalSeconds && circleRadius > 0;
    }

    /// <summary>
    /// The deathmatch circle this many seconds after the deathmatch started: it holds its size for `holdSeconds`, then closes to 0
    /// in `closeSeconds`.
    /// </summary>
    internal static float GetDeathmatchRadius(float startRadius, double elapsedSeconds, int holdSeconds, int closeSeconds)
    {
        if (elapsedSeconds < holdSeconds)
        {
            return startRadius;
        }

        double progress = closeSeconds <= 0 ? 1 : Math.Min(1, (elapsedSeconds - holdSeconds) / closeSeconds);
        return (float)(startRadius * (1 - progress));
    }

    /// <summary>
    /// How fast the clock runs (game seconds per real second) for 07:00 to Day1End to take `daySeconds` of real time.
    /// </summary>
    internal static float GetDayOneClockSpeed(int daySeconds)
    {
        ClockTime morning = new ClockTime { Hour = 7, Minute = 0, Second = 0 };
        return (Day1End.TotalSeconds - morning.TotalSeconds) / (float)daySeconds;
    }

    /// <summary>
    /// Day 1 is over and this game says so: the host's (or a player alone's), never a guest's.
    /// </summary>
    internal static bool EndsDayOne(SessionRole role, ClockTime time)
    {
        return role != SessionRole.Client && time.TotalSeconds >= Day1End.TotalSeconds;
    }

    /// <summary>
    /// Day 2 is on its flag about 20 s before the clock is back in the morning; past SlowUntil the morning never came.
    /// </summary>
    internal static bool IsDayTwoClock(ClockTime time)
    {
        return time.TotalSeconds < MorningBackBefore.TotalSeconds || time.TotalSeconds >= SlowUntil.TotalSeconds;
    }

    /// <summary>
    /// How fast Day 2's clock runs (game seconds per real second) for the day to take `daySeconds` of real time. 0 = the game's
    /// own speed, given back when Day 1 slowed it (`vanillaSpeed`: as read before that, null = never read); null = leave the clock.
    /// </summary>
    internal static float? GetDayTwoClockSpeed(int daySeconds, bool wasSlowed, float? vanillaSpeed)
    {
        if (daySeconds > 0)
        {
            return DayClockSeconds / daySeconds;
        }
        if (!wasSlowed)
        {
            return null;
        }
        return vanillaSpeed ?? VanillaSpeed;
    }

    static void UpdateFreeDayOne(GameSnapshot snapshot, NightTide clock)
    {
        if (EventFlagRepository.IsFlagOn(DayTwoFlag) == true)
        {
            UpdateDayTwoSpeed(clock);
            return;
        }

        if (Day1Seconds <= 0)
            return;

        // Unreadable flags (loading) count as night one started: the clock is left alone.
        if (EventFlagRepository.IsFlagOn(NightOneDoneFlag) != false || EventFlagRepository.IsFlagOn(NightOneIntervalFlag) != false)
            return;

        float target = GetDayOneClockSpeed(Day1Seconds);
        if (vanillaSpeed is null && clock.ClockSpeed > target * 1.5f)
            vanillaSpeed = clock.ClockSpeed;

        if (Math.Abs(clock.ClockSpeed - target) > 0.05f)
        {
            NightTideRepository.UpdateClockSpeed(target);
            if (!slowed)
                Log.Info($"[BR] free Day 1: clock speed {clock.ClockSpeed:F1} -> {target:F1} ({Day1Seconds} s until {Day1End.Text})");
        }
        slowed = true;

        if (!dayOneEndSent && EndsDayOne(snapshot.Role, clock.Time))
        {
            dayOneEndSent = true;
            EventFlagRepository.UpdateFlag(NightOneDoneFlag, true);
            Log.Info($"[BR] Day 1 is over at {clock.Time.Text}: flag {NightOneDoneFlag} set, Day 2 follows");
        }
    }

    /// <summary>
    /// Day 2: once the morning is back (Day 1's slow speed stays until then), the clock runs at the speed that makes the day
    /// last Day2Seconds. Written again whenever it differs, so a console change takes effect at once.
    /// </summary>
    static void UpdateDayTwoSpeed(NightTide clock)
    {
        if (!IsDayTwoClock(clock.Time))
            return;

        float? target = GetDayTwoClockSpeed(Day2Seconds, slowed, vanillaSpeed);
        slowed = false;
        if (target is not { } speed || Math.Abs(clock.ClockSpeed - speed) <= 0.05f)
            return;

        NightTideRepository.UpdateClockSpeed(speed);
        if (!dayTwoSpeedLogged)
        {
            dayTwoSpeedLogged = true;
            string length = Day2Seconds > 0 ? $"{Day2Seconds} s until the night" : "vanilla";
            Log.Info($"[BR] Day 2 has begun at {clock.Time.Text}: clock speed {clock.ClockSpeed:F1} -> {speed:F1} ({length})");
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
    public static string Describe()
    {
        NightTide? clock = NightTideRepository.GetNightTide();
        string clockText = clock is null ? "no clock" : $"clock {clock.Time.Text} speed {clock.ClockSpeed:F1} radius {clock.CircleRadius:F1}";
        return $"mode {MatchModeModule.Current}, {(active ? "in a match" : "not in a match")}, {clockText}, " +
               $"free Day 1 {(slowed ? "slowed" : "off")} ({Day1Seconds} s), Day 1 end {(dayOneEndSent ? "sent" : "not sent")}, " +
               $"Day 2 {(Day2Seconds > 0 ? $"{Day2Seconds} s" : "vanilla")}, " +
               $"deathmatch {DescribeDeathmatch()}, " +
               $"flags 7502={On(NightOneDoneFlag)} 7503={On(NightOneIntervalFlag)} 7505={On(DayTwoFlag)}";
    }

    static string DescribeDeathmatch()
    {
        if (deathmatchSince is not { } since)
            return "off";
        int seconds = (int)Stopwatch.GetElapsedTime(since).TotalSeconds;
        return closing ? $"closing ({seconds} s)" : $"holding ({seconds}/{DeathmatchHoldSeconds} s)";
    }

    static int On(uint flag) => EventFlagRepository.IsFlagOn(flag) == true ? 1 : 0;
}
