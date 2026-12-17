using Nightclash.GameApi.Models;

namespace Nightclash.Mod.Models;

// Reserved participant ids outside Steam's account range.
internal static class RoomBot
{
    internal const string Unavailable = "Native bot support unavailable for this game build or game thread.";
    public static bool IsBot(ulong id) => id is >= 1 and < RoomMode.MaxPlayers;
    // Native teams are relative to this client. Expedition rivals must
    // remain attackable by monsters and participate in night progression.
    internal static TeamType? CombatTeam(RoomTeams? roster, ulong local, ulong bot, bool arena)
    {
        if (!IsBot(bot) || roster?.TeamOf(local) is not { } own || roster.TeamOf(bot) is not { } side)
            return null;
        return own == side ? TeamType.Coop : arena ? TeamType.Enemy : TeamType.Indiscriminate;
    }

    public static string Name(ulong id) => $"Bot {id}";
}
