using System.Numerics;

namespace Nightclash.Mod.Models;

/// <summary>
/// Where a bot of a Battle Royale is (MessageBus.Topics.BotPositions) or was created (BotBirthplaces), to the meter: a game makes its copy of the bot only near its own player,
/// where it has the ground loaded. In the frame of the island, which is the same in every game (IslandMapService).
/// </summary>
internal sealed record BotPosition
{
    internal const int BirthBits = 0xFFF;

    /// <summary>
    /// 0 for "Bot 1" (BotIds.GetIndex).
    /// </summary>
    public required int BotIndex { get; init; }

    /// <summary>
    /// The character it is about: the lower 12 bits of BotAnnouncement.Birth.
    /// </summary>
    public required int Birth { get; init; }

    public required Vector3 OnIsland { get; init; }

    /// <summary>
    /// The message: key = bot (4 bits) | birth (12 bits) | height (16 bits), value = x (16 bits) | z (16 bits).
    /// </summary>
    public (uint Key, uint Value) Encode()
    {
        uint key = ((uint)BotIndex << 28) | ((uint)(Birth & BirthBits) << 16) | GetMeters(OnIsland.Y);
        uint value = ((uint)GetMeters(OnIsland.X) << 16) | GetMeters(OnIsland.Z);
        return (key, value);
    }

    public static BotPosition Decode(uint key, uint value)
    {
        return new BotPosition
        {
            BotIndex = (int)(key >> 28),
            Birth = (int)(key >> 16) & BirthBits,
            OnIsland = new Vector3((short)(value >> 16), (short)key, (short)value),
        };
    }

    private static ushort GetMeters(float distance)
    {
        return (ushort)(short)Math.Clamp(MathF.Round(distance), short.MinValue, short.MaxValue);
    }
}
