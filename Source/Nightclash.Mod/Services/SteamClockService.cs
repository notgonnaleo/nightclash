namespace Nightclash.Mod.Services;

/// <summary>
/// The time every player shares: Steam's clock. The clock of a player's PC can be wrong, so a time that another player or our API
/// sees always comes from here.
/// </summary>
public static class SteamClockService
{
    // Added to the milliseconds since Windows started, it gives the real time (Unix ms). 0 = Steam has not told the time yet. The main
    // loop writes it, the game thread reads it too.
    private static long offsetMs;

    /// <summary>
    /// Every tick: reads Steam's clock, and the first time writes in the log how wrong this PC's clock is (the log's own times are the PC's).
    /// </summary>
    public static void Update()
    {
        uint steamSeconds = SteamService.ServerTime;
        long before = Interlocked.Read(ref offsetMs);
        long now = GetOffset(before, steamSeconds, Environment.TickCount64);
        Interlocked.Exchange(ref offsetMs, now);

        if (before == 0 && now != 0)
        {
            Log.Info($"[CLOCK] {GetClockText(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - steamSeconds)}");
        }
    }

    /// <summary>
    /// The time now (UTC). The PC's clock while Steam has not told the time.
    /// </summary>
    public static DateTimeOffset GetTime()
    {
        long offset = Interlocked.Read(ref offsetMs);
        if (offset == 0)
        {
            return DateTimeOffset.UtcNow;
        }
        return DateTimeOffset.FromUnixTimeMilliseconds(offset + Environment.TickCount64);
    }

    /// <summary>
    /// The offset after one more look at Steam's clock. That clock only tells whole seconds, so it is right at the moment a second
    /// begins and up to a second late after it: the highest offset seen is the exact one.
    /// </summary>
    internal static long GetOffset(long offset, uint steamSeconds, long tickMs)
    {
        const long SteamWentBackMs = 2000; // more than the second it can be late: Steam corrected its clock

        if (steamSeconds == 0)
        {
            return offset; // Steam is not up yet
        }

        long seen = steamSeconds * 1000L - tickMs;
        if (offset == 0 || seen > offset || offset - seen >= SteamWentBackMs)
        {
            return seen;
        }
        return offset;
    }

    /// <summary>
    /// `secondsAhead`: how far this PC's clock is ahead of Steam's, negative when it is behind.
    /// </summary>
    internal static string GetClockText(long secondsAhead)
    {
        if (Math.Abs(secondsAhead) <= 1)
        {
            return "this PC's clock is right";
        }
        return $"this PC's clock is {Math.Abs(secondsAhead)} s {(secondsAhead > 0 ? "ahead of" : "behind")} Steam's";
    }
}
