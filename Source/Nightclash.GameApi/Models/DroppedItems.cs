using System.Numerics;

namespace Nightclash.GameApi.Models;

/// <summary>
/// Where items dropped on the ground landed (InventoryRepository.DropItems).
/// </summary>
public class DroppedItems
{
    /// <summary>
    /// The map the items are on.
    /// </summary>
    public uint MapId { get; init; }

    /// <summary>
    /// Where on that map, as the game's drop function takes it (the map's own coordinates, not the players' Position frame).
    /// </summary>
    public Vector3 Position { get; init; }

    /// <summary>
    /// What the game's drop function answered, for the log.
    /// </summary>
    public ulong GameAnswer { get; init; }
}
