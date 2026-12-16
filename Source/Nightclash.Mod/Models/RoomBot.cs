namespace Nightclash.Mod.Models;

// Reserved participant ids outside Steam's account range.
internal static class RoomBot
{
    internal const string Unavailable = "Native bot support unavailable for this game build or game thread.";
    public static bool IsBot(ulong id) => id is >= 1 and < RoomMode.MaxPlayers;
    public static string Name(ulong id) => $"Bot {id}";
}
