using Nightclash.GameApi.Models;
using Nightclash.Mod.Models;
using Nightclash.Mod.Modules;

namespace Nightclash.Mod.Tests;

/// <summary>
/// Who is with the local player (Steam id 1) and who is against them. In these teams 1 and 2 play against 3 and 4.
/// </summary>
public class MatchTeamsTests
{
    private const ulong OwnId = 1;
    private static readonly RoomTeams Teams = RoomTeams.Parse("1,2;3,4");

    [Fact]
    public void PlayerOfTheSameTeamIsATeammate()
    {
        Player teammate = GetPlayer(steamId: 2);

        Assert.True(MatchTeams.IsTeammate(teammate, Teams, OwnId));
        Assert.False(MatchTeams.IsRival(teammate, Teams, OwnId));
    }

    [Fact]
    public void PlayerOfAnotherTeamIsARival()
    {
        Player rival = GetPlayer(steamId: 3);

        Assert.False(MatchTeams.IsTeammate(rival, Teams, OwnId));
        Assert.True(MatchTeams.IsRival(rival, Teams, OwnId));
    }

    [Fact]
    public void WithoutTeamsEveryoneElseIsARival()
    {
        Player other = GetPlayer(steamId: 2);

        Assert.False(MatchTeams.IsTeammate(other, teams: null, OwnId));
        Assert.True(MatchTeams.IsRival(other, teams: null, OwnId));
    }

    [Fact]
    public void PlayerStillLoadingIsNeitherTeammateNorRival()
    {
        // The Steam id is 0 until the player's data arrives.
        Player loading = GetPlayer(steamId: 0);

        Assert.False(MatchTeams.IsTeammate(loading, Teams, OwnId));
        Assert.False(MatchTeams.IsRival(loading, Teams, OwnId));
    }

    [Fact]
    public void LocalPlayerIsNeverTheirOwnTeammateOrRival()
    {
        Player local = new Player { Slot = 0, SteamId = OwnId };

        Assert.False(MatchTeams.IsTeammate(local, Teams, OwnId));
        Assert.False(MatchTeams.IsRival(local, Teams, OwnId));
        Assert.False(MatchTeams.IsRival(local, teams: null, OwnId));
    }

    [Fact]
    public void PlayersOfATeamAreOnTheSameSide()
    {
        // At the Roundtable the game leaves the local player's Steam id at 0.
        Player local = new Player { Slot = 0, SteamId = 0, SessionId = 100000 };

        ulong own = MatchTeams.SideOf(local, Teams, OwnId);

        Assert.Equal(own, MatchTeams.SideOf(GetPlayer(steamId: 2), Teams, OwnId));
        Assert.NotEqual(own, MatchTeams.SideOf(GetPlayer(steamId: 3), Teams, OwnId));
        Assert.Equal(MatchTeams.SideOf(GetPlayer(steamId: 3), Teams, OwnId), MatchTeams.SideOf(GetPlayer(steamId: 4), Teams, OwnId));
    }

    [Fact]
    public void WithoutTeamsEachPlayerIsASide()
    {
        Assert.NotEqual(
            MatchTeams.SideOf(GetPlayer(steamId: 2), teams: null, OwnId),
            MatchTeams.SideOf(GetPlayer(steamId: 3), teams: null, OwnId));
    }

    [Fact]
    public void PlayerHasAPlaceInTheirTeamAndInTheMatch()
    {
        Assert.Equal((1, 1), MatchTeams.GetTeam(Teams, ownId: 4));
        Assert.Equal((3, 4), MatchTeams.GetPlace(Teams, ownId: 4));
    }

    [Fact]
    public void PlayerWithoutATeamHasNoPlace()
    {
        Assert.Null(MatchTeams.GetTeam(teams: null, OwnId));
        Assert.Null(MatchTeams.GetPlace(teams: null, OwnId));
        Assert.Null(MatchTeams.GetTeam(Teams, ownId: 9));
        Assert.Null(MatchTeams.GetPlace(Teams, ownId: 9));
    }

    [Fact]
    public void RivalBecomesATeammateAndBack()
    {
        ulong[] playerIds = [1, 2, 3, 4];
        Player rival = GetPlayer(steamId: 3);

        RoomTeams together = MatchTeams.GetChangedTeams(Teams, playerIds, OwnId, playerId: 3, becomesTeammate: true);
        Assert.True(MatchTeams.IsTeammate(rival, together, OwnId));
        Assert.True(MatchTeams.IsTeammate(GetPlayer(steamId: 2), together, OwnId));
        Assert.True(MatchTeams.IsRival(GetPlayer(steamId: 4), together, OwnId));

        RoomTeams apart = MatchTeams.GetChangedTeams(together, playerIds, OwnId, playerId: 3, becomesTeammate: false);
        Assert.True(MatchTeams.IsRival(rival, apart, OwnId));
        Assert.True(MatchTeams.IsTeammate(GetPlayer(steamId: 2), apart, OwnId));

        // The match's own list does not change.
        Assert.True(MatchTeams.IsRival(rival, Teams, OwnId));
    }

    [Fact]
    public void RivalBecomesATeammateInAMatchWithoutTeams()
    {
        ulong[] playerIds = [1, 2, 3];

        RoomTeams changed = MatchTeams.GetChangedTeams(teams: null, playerIds, OwnId, playerId: 2, becomesTeammate: true);

        Assert.True(MatchTeams.IsTeammate(GetPlayer(steamId: 2), changed, OwnId));
        Assert.True(MatchTeams.IsRival(GetPlayer(steamId: 3), changed, OwnId));
    }

    /// <summary>
    /// Another player (slot 1).
    /// </summary>
    private static Player GetPlayer(ulong steamId)
    {
        return new Player { Slot = 1, SteamId = steamId, SessionId = 100000 + steamId };
    }
}
