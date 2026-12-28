namespace Nightclash.GameApi.Models;

/// <summary>
/// What one player's row of the pause menu's Status page shows in the fields our game data adds to it (UI/GameChanges/status-scoreboard.json),
/// all as ready texts. A record: the repository compares the rows it is given with the last ones.
/// </summary>
public readonly record struct StatusPageRow
{
    /// <summary>
    /// The character handle the Status page keeps for that row.
    /// </summary>
    public required ulong Handle { get; init; }

    /// <summary>
    /// The number in the kills field.
    /// </summary>
    public required string KillsText { get; init; }

    /// <summary>
    /// The word under it ("kill" / "kills").
    /// </summary>
    public required string KillsLabel { get; init; }

    /// <summary>
    /// The number in the deaths field.
    /// </summary>
    public required string DeathsText { get; init; }

    /// <summary>
    /// The word under it ("death" / "deaths").
    /// </summary>
    public required string DeathsLabel { get; init; }

    /// <summary>
    /// The line under the player's name ("You", "Teammate", ...), empty for none.
    /// </summary>
    public required string Note { get; init; }

    /// <summary>
    /// The right panel and the equipment list show the local player instead of this one.
    /// </summary>
    public required bool HideDetails { get; init; }
}
