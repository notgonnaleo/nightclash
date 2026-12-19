namespace Nightclash.GameApi.Models;

/// <summary>
/// What the revive blocking (DownedRepository.BlockRevivesFrom) did since the game started. The counts only grow: compare
/// two of these to see what happened in between (for example during one down).
/// </summary>
public class ReviveBlockCounts
{
    /// <summary>
    /// Hits on the local player's revive bar the game made, blocked or not.
    /// </summary>
    public int HitsSeen { get; init; }

    /// <summary>
    /// Hits by a blocked player that never touched the local player's revive bar (and did not pause the bleed-out clock).
    /// </summary>
    public int HitsBlocked { get; init; }

    /// <summary>
    /// Frames where a blocked player had revived the local player and the game was sent on as if nobody had.
    /// </summary>
    public int RevivesBlocked { get; init; }

    /// <summary>
    /// Frames the game checked whether the downed local player was revived (shows the blocking sees every frame).
    /// </summary>
    public int DownedFramesChecked { get; init; }

    /// <summary>
    /// The local player's hits on a downed blocked player that were kept off that player's revive bar on this screen.
    /// </summary>
    public int HitsOnBlockedPlayers { get; init; }
}
