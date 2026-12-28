using Nightclash.Mod.Models;

namespace Nightclash.Mod.Services;

/// <summary>
/// Which player's game plays each bot of a Battle Royale. A game moves a bot well only near its own player, and the players are far apart on the
/// island, so each game plays some of the bots around its own player. Every game works it out alone and gets the same answer.
/// </summary>
internal static class BotDealer
{
    /// <summary>
    /// The player for each bot. A bot with players in its team belongs to the first of them. The teams of bots alone go to the players in turn, a
    /// whole team to one player. `players`: who can play bots now (Steam ids). Empty when there is nobody.
    /// </summary>
    public static Dictionary<ulong, ulong> GetPlayers(RoomTeams teams, List<ulong> players)
    {
        var dealt = new Dictionary<ulong, ulong>();
        List<ulong> inOrder = [.. teams.Players.Where(players.Contains)];
        if (inOrder.Count == 0)
        {
            return dealt;
        }

        int next = 0;
        foreach (int team in teams.Players.Select(player => teams.TeamOf(player)!.Value).Distinct())
        {
            List<ulong> bots = [.. teams.Team(team).Where(BotIds.IsBot)];
            if (bots.Count == 0)
            {
                continue;
            }

            ulong player = teams.Team(team).FirstOrDefault(inOrder.Contains);
            if (player == 0)
            {
                player = inOrder[next % inOrder.Count];
                next++;
            }
            foreach (ulong bot in bots)
            {
                dealt[bot] = player;
            }
        }
        return dealt;
    }
}
