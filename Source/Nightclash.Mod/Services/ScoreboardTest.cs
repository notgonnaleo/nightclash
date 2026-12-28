using Nightclash.Mod.Models;

namespace Nightclash.Mod.Services;

/// <summary>
/// Developer test of the scoreboard at the end of a match (console: scoreboard_test): made-up results of the matches one PC cannot play.
/// </summary>
internal static class ScoreboardTest
{
    /// <summary>
    /// `match`: "duo", "trio", "arena", anything else = a Battle Royale of six players alone.
    /// </summary>
    public static MatchResult GetResult(string match)
    {
        return match switch
        {
            "duo" => GetResult("Battle Royale Duo", isWon: false, null, hasPlaces: true, teams: [2, 2, 2], ownTeam: 1),
            "trio" => GetResult("Battle Royale Trio", isWon: true, null, hasPlaces: true, teams: [3, 3], ownTeam: 0),
            "arena" => GetResult("Arena Duo", isWon: true, "2 – 1", hasPlaces: false, teams: [2, 2], ownTeam: 0),
            _ => GetResult("Battle Royale", isWon: true, null, hasPlaces: true, teams: [1, 1, 1, 1, 1, 1], ownTeam: 0),
        };
    }

    private static MatchResult GetResult(string modeText, bool isWon, string? roundsText, bool hasPlaces, int[] teams, int ownTeam)
    {
        const int MatchSeconds = 962;
        string[] names = ["Leonardo", "Samuel", "Ana", "João & Zoë", "WWWWWWWWWWWWWWWW", "Diego"]; // the longest name: 16 wide letters

        var players = new List<MatchResultPlayer>();
        for (int team = 0; team < teams.Length; team++)
        {
            for (int member = 0; member < teams[team]; member++)
            {
                int index = players.Count;
                players.Add(new MatchResultPlayer
                {
                    Team = team,
                    Place = hasPlaces && member == 0 ? team + 1 : null,
                    Name = names[index],
                    Hero = (Hero)(index + 1),
                    IsLocalPlayer = team == ownTeam && member == 0,
                    IsOwnTeam = team == ownTeam,
                    HasLeft = index == 5,
                    Kills = 12 - index * 2,
                    Deaths = index,
                });
            }
        }
        return new MatchResult { ModeText = modeText, IsWon = isWon, RoundsText = roundsText, Seconds = MatchSeconds, Players = players };
    }
}
