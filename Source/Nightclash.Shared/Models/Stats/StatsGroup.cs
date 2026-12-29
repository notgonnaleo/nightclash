namespace Nightclash.Shared.Models;

/// <summary>
/// The online players in one state, mode and team size. Null = none or not known (the menu, the Rust mod).
/// </summary>
public sealed record StatsGroup
{
    public PresenceState? State { get; init; }
    public MatchMode? Mode { get; init; }
    public int? TeamSize { get; init; }
    public required long Count { get; init; }
}
