namespace Nightclash.Mod.Models;

// Reserved participant ids outside Steam's account range.
internal static class RoomBot
{
    public static bool IsBot(ulong id) => id is >= 1 and < RoomMode.MaxPlayers;
    public static string Name(ulong id) => $"Bot {id}";
}
