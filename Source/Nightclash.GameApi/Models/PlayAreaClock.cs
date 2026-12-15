namespace Nightclash.GameApi.Models;

/// <summary>
/// A time of the expedition's day clock (07:00 to 23:59:59).
/// </summary>
public readonly record struct ClockTime(int Hour, int Minute, int Second)
{
    public int TotalSeconds => Hour * 3600 + Minute * 60 + Second;

    public bool IsBefore(ClockTime other) => TotalSeconds < other.TotalSeconds;

    public override string ToString() => $"{Hour:D2}:{Minute:D2}:{Second:D2}";

    /// <summary>
    /// "hh:mm" or "hh:mm:ss".
    /// </summary>
    public static bool TryParse(string text, out ClockTime time)
    {
        time = default;
        string[] parts = text.Split(':');
        if (parts.Length is not (2 or 3))
            return false;

        int[] values = new int[3];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], out values[i]))
                return false;
        }

        if (values[0] is < 0 or > 23 || values[1] is < 0 or > 59 || values[2] is < 0 or > 59)
            return false;

        time = new ClockTime(values[0], values[1], values[2]);
        return true;
    }
}

/// <summary>
/// The expedition's play area as this game sees it: the day clock and the circle (MEMORY_MAP §16).
/// </summary>
public record PlayAreaClock
{
    public ClockTime Time { get; init; }

    /// <summary>
    /// Game seconds per real second.
    /// </summary>
    public float Speed { get; init; }

    /// <summary>
    /// The circle's radius now, in metres.
    /// </summary>
    public float Radius { get; init; }

    /// <summary>
    /// The set-time mailbox is empty: the game took the last time we asked for.
    /// </summary>
    public bool MailboxFree { get; init; }
}
