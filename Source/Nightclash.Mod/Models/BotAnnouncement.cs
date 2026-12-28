namespace Nightclash.Mod.Models;

/// <summary>
/// The game that plays the bots tells the others which character it made for one of them, so that they make the same one
/// (MessageBus.Topics.Bots).
/// </summary>
internal sealed record BotAnnouncement
{
    /// <summary>
    /// 0 for "Bot 1" (BotIds.GetIndex).
    /// </summary>
    public required int BotIndex { get; init; }

    /// <summary>
    /// The number of this character among the bot's in the match, 1 = the first.
    /// </summary>
    public required int Birth { get; init; }

    /// <summary>
    /// The Arena round it was made for, 1 = the first. 0 in a Battle Royale.
    /// </summary>
    public required int Round { get; init; }

    /// <summary>
    /// Its level now, up to 15.
    /// </summary>
    public required int Level { get; init; }

    /// <summary>
    /// Its row of CharaInitParam.
    /// </summary>
    public required int Character { get; init; }

    /// <summary>
    /// SharedBotPlace.PlayerNumber.
    /// </summary>
    public required byte PlayerNumber { get; init; }

    /// <summary>
    /// The message: key = bot (4 bits) | level (4 bits) | round (8 bits) | birth (16 bits), value = player number (8 bits) | character (24 bits).
    /// </summary>
    public (uint Key, uint Value) Encode()
    {
        uint key = ((uint)BotIndex << 28) | (((uint)Level & 0xF) << 24) | ((uint)(byte)Round << 16) | (ushort)Birth;
        uint value = ((uint)PlayerNumber << 24) | ((uint)Character & 0xFFFFFF);
        return (key, value);
    }

    public static BotAnnouncement Decode(uint key, uint value)
    {
        return new BotAnnouncement
        {
            BotIndex = (int)(key >> 28),
            Level = (int)(key >> 24) & 0xF,
            Round = (int)(key >> 16) & 0xFF,
            Birth = (int)key & 0xFFFF,
            PlayerNumber = (byte)(value >> 24),
            Character = (int)value & 0xFFFFFF,
        };
    }
}
