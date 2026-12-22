namespace Nightclash.GameApi.Models;

/// <summary>
/// A time of the expedition's day clock (07:00 to 23:59:59).
/// </summary>
public readonly record struct ClockTime
{
    /// <summary>
    /// The hour, 7 to 23.
    /// </summary>
    public required int Hour { get; init; }

    /// <summary>
    /// The minute, 0 to 59.
    /// </summary>
    public required int Minute { get; init; }

    /// <summary>
    /// The second, 0 to 59.
    /// </summary>
    public required int Second { get; init; }

    /// <summary>
    /// Seconds since midnight: compare two times with it.
    /// </summary>
    public int TotalSeconds => Hour * 3600 + Minute * 60 + Second;

    /// <summary>
    /// "hh:mm:ss", as the logs show it.
    /// </summary>
    public string Text => $"{Hour:D2}:{Minute:D2}:{Second:D2}";
}
