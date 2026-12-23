using Nightclash.Mod.Models;

namespace Nightclash.Mod.Tests;

/// <summary>
/// The players are Steam ids; 1, 2, 3... are enough here. Team 0 is Team A.
/// </summary>
public class RoomTeamsTests
{
    [Fact]
    public void TwoPlayersEnterDifferentTeams()
    {
        RoomTeams teams = new RoomTeams();

        teams.Update([1, 2], teamCount: 2, places: 3);

        Assert.Equal(0, teams.TeamOf(1));
        Assert.Equal(1, teams.TeamOf(2));
    }

    [Fact]
    public void OthersKeepTheirTeamWhenAPlayerLeaves()
    {
        RoomTeams teams = new RoomTeams();
        teams.Update([1, 2, 3, 4], teamCount: 2, places: 3);
        int? teamOfPlayer3 = teams.TeamOf(3);
        int? teamOfPlayer4 = teams.TeamOf(4);

        teams.Update([1, 3, 4], teamCount: 2, places: 3);

        Assert.False(teams.Has(2));
        Assert.Equal(0, teams.TeamOf(1));
        Assert.Equal(teamOfPlayer3, teams.TeamOf(3));
        Assert.Equal(teamOfPlayer4, teams.TeamOf(4));
    }

    [Fact]
    public void PlayerWithoutAPlaceHasNoTeam()
    {
        RoomTeams teams = new RoomTeams();

        teams.Update([1, 2, 3], teamCount: 2, places: 1);

        Assert.Null(teams.TeamOf(3));
    }

    [Fact]
    public void PlayerMovesToATeamWithAFreePlace()
    {
        RoomTeams teams = new RoomTeams();
        teams.Update([1, 2], teamCount: 2, places: 2);

        bool moved = teams.Move(1, team: 1, places: 2, swap: false);

        Assert.True(moved);
        Assert.Equal(1, teams.TeamOf(1));
    }

    [Fact]
    public void MoveToAFullTeamIsRefused()
    {
        RoomTeams teams = new RoomTeams();
        teams.Update([1, 2], teamCount: 2, places: 1);

        bool moved = teams.Move(1, team: 1, places: 1, swap: false);

        Assert.False(moved);
        Assert.Equal(0, teams.TeamOf(1));
        Assert.Equal(1, teams.TeamOf(2));
    }

    [Fact]
    public void MoveToAFullTeamWithSwapChangesPlaces()
    {
        RoomTeams teams = new RoomTeams();
        teams.Update([1, 2], teamCount: 2, places: 1);

        bool moved = teams.Move(1, team: 1, places: 1, swap: true);

        Assert.True(moved);
        Assert.Equal(1, teams.TeamOf(1));
        Assert.Equal(0, teams.TeamOf(2));
    }

    [Fact]
    public void TeamsReadFromTheLobbyAreTheSame()
    {
        RoomTeams teams = new RoomTeams();
        teams.Update([1, 2, 3], teamCount: 2, places: 2);

        RoomTeams read = RoomTeams.Parse(teams.ToString());

        Assert.Equal(teams.Team(0), read.Team(0));
        Assert.Equal(teams.Team(1), read.Team(1));
    }
}
