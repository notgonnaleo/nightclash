namespace Nightclash.Mod.Models;

/// <summary>
/// The bots of a custom match, "Bot 1" to "Bot 5", as the room and the match know them. Each has a number where a player has their
/// Steam id, and it stays the same for the whole match: the bot's character is a new one after every death and in every Arena round.
/// </summary>
public static class BotIds
{
    public const int MostBots = RoomMode.MaxPlayers - 1;

    /// <summary>
    /// The number of "Bot 1". Real Steam ids are far bigger.
    /// </summary>
    private const ulong FirstId = BotSteamId.First;

    /// <summary>
    /// Where a player's session id has the number the kill feed knows them by, a bot has this plus its own number. The game gives
    /// its players numbers from 0x6000 up.
    /// </summary>
    private const ulong FirstFeedId = 0xB001;

    public static bool IsBot(ulong player)
    {
        return player >= FirstId && player < FirstId + MostBots;
    }

    /// <summary>
    /// "Bot 1" up to this many.
    /// </summary>
    public static List<ulong> GetFirst(int count)
    {
        var bots = new List<ulong>();
        for (int index = 0; index < Math.Min(count, MostBots); index++)
        {
            bots.Add(FirstId + (ulong)index);
        }
        return bots;
    }

    /// <summary>
    /// 0 for "Bot 1", 1 for "Bot 2"...
    /// </summary>
    public static int GetIndex(ulong bot)
    {
        return (int)(bot - FirstId);
    }

    /// <summary>
    /// The bot with this number, 0 = "Bot 1".
    /// </summary>
    public static ulong GetId(int index)
    {
        return FirstId + (ulong)index;
    }

    public static string GetName(ulong bot)
    {
        return $"Bot {GetIndex(bot) + 1}";
    }

    /// <summary>
    /// Who the bot is, for the character that plays it now.
    /// </summary>
    public static BotIdentity GetIdentity(ulong bot)
    {
        return new BotIdentity
        {
            SteamId = bot,
            SessionId = (FirstFeedId + (ulong)GetIndex(bot)) << 32,
            Name = GetName(bot),
        };
    }
}
