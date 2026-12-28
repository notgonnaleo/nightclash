namespace Nightclash.GameApi.Models;

/// <summary>
/// Where a bot that exists on every game of the session is among the game's characters (MEMORY_MAP §39, §42): the place of a companion
/// of the player whose game plays it. The same place on every game makes it the same character.
/// </summary>
public class SharedBotPlace
{
    /// <summary>
    /// The highest PlayerNumber whose bots keep the same HP on every game.
    /// </summary>
    public const int LastPlayerNumber = 3;

    public const int LastSlot = 9;

    private const int ReservedGroups = 2; // the list starts with two groups that belong to no player
    private const int GroupSize = 10;

    /// <summary>
    /// The number of the player whose game plays the bot (Stats.MarkerOwnerId), 1 to 3: the game sends no HP for others.
    /// </summary>
    public required byte PlayerNumber { get; init; }

    /// <summary>
    /// 4 to 9. The ones below are the Revenant's family and the Executor's beast.
    /// </summary>
    public required int Slot { get; init; }

    /// <summary>
    /// This game plays the bot; the others only show it.
    /// </summary>
    public required bool IsPlayedHere { get; init; }

    public int ListIndex => (PlayerNumber + ReservedGroups) * GroupSize + Slot;
}
