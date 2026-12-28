namespace Nightclash.Shared.Models;

/// <summary>
/// The bots of a custom match, "Bot 1" to "Bot 5". A bot has no Steam account: a match has these numbers where a player has their Steam ID.
/// </summary>
public static class BotSteamId
{
    /// <summary>
    /// The number of "Bot 1", the next bots follow it. Real Steam IDs are far bigger. Never change it: the database keeps the numbers.
    /// </summary>
    public const long First = 900_000_001;

    /// <summary>
    /// The number of "Bot 5": a match has 6 places and at least one player.
    /// </summary>
    public const long Last = First + 4;

    public static bool IsBot(long steamId)
    {
        return steamId >= First && steamId <= Last;
    }

    /// <summary>
    /// 1 for "Bot 1", 2 for "Bot 2"...
    /// </summary>
    public static int GetNumber(long steamId)
    {
        return (int)(steamId - First) + 1;
    }

    public static string GetName(long steamId)
    {
        return $"Bot {GetNumber(steamId)}";
    }
}
