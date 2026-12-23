using Nightclash.Mod.Models;

namespace Nightclash.Mod.Tests;

/// <summary>
/// CustomRoom.Missing says what the room still needs before the owner can start; null = it can start.
/// </summary>
public class CustomRoomTests
{
    [Fact]
    public void RoomWithOnlyTheOwnerCannotStart()
    {
        CustomRoom room = GetRoom([GetPlayer(1, team: 0)], away: []);

        Assert.Equal("Waiting for a rival", room.Missing());
    }

    [Fact]
    public void RoomWithEveryoneInOneTeamCannotStart()
    {
        CustomRoom room = GetRoom([GetPlayer(1, team: 0), GetPlayer(2, team: 0)], away: []);

        Assert.Equal("Everyone is in the same team", room.Missing());
    }

    [Fact]
    public void RoomWaitsForAPlayerStillInTheLastMatch()
    {
        CustomRoom room = GetRoom([GetPlayer(1, team: 0), GetPlayer(2, team: 1)], away: ["Sam"]);

        Assert.Contains("Sam", room.Missing());
    }

    [Fact]
    public void RoomWithTwoTeamsCanStart()
    {
        CustomRoom room = GetRoom([GetPlayer(1, team: 0), GetPlayer(2, team: 1)], away: []);

        Assert.Null(room.Missing());
    }

    [Fact]
    public void BattleRoyaleSplitsSixPlayers()
    {
        foreach (RoomMode mode in new[] { RoomMode.Solo, RoomMode.Duo, RoomMode.Trio, RoomMode.FreeForAll })
        {
            Assert.Equal(RoomMode.MaxPlayers, mode.TeamCount * mode.PlacesIn(RoomMode.MaxPlayers));
        }
    }

    [Fact]
    public void ArenaRoomAllowsAnySplitThatLeavesARival()
    {
        Assert.Equal(1, RoomMode.Arena.PlacesIn(roomSize: 2));
        Assert.Equal(3, RoomMode.Arena.PlacesIn(roomSize: 4));
    }

    [Fact]
    public void MatchButtonGoesThroughEveryModeAndComesBack()
    {
        Assert.Equal(RoomMode.Solo, RoomMode.Arena.NextMatch);
        Assert.Equal(RoomMode.FreeForAll, RoomMode.Trio.NextMatch);
        Assert.Equal(RoomMode.Arena, RoomMode.FreeForAll.NextMatch);
    }

    [Fact]
    public void SplitButtonStaysInTheSameMatch()
    {
        Assert.Equal(RoomMode.Duo, RoomMode.Solo.NextSplit);
        Assert.Equal(RoomMode.Trio, RoomMode.Duo.NextSplit);
        Assert.Equal(RoomMode.Solo, RoomMode.Trio.NextSplit);
        Assert.Equal(RoomMode.Arena, RoomMode.Arena.NextSplit);
    }

    [Fact]
    public void EachModeHasItsNameAndItsGoal()
    {
        Assert.Equal("Arena", RoomMode.Arena.Name);
        Assert.Equal("Battle Royale Duo", RoomMode.Duo.Name);
        Assert.Equal("BR Duo", RoomMode.Duo.ShortName);
        Assert.Equal("Free-for-All", RoomMode.FreeForAll.ShortName);

        Assert.Contains("first team", RoomMode.Arena.Goal);
        Assert.Contains("last team", RoomMode.Trio.Goal, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("last one", RoomMode.Solo.Goal);
        Assert.Contains("first to win", RoomMode.FreeForAll.Goal);
    }

    [Fact]
    public void PlayersPickATeamOnlyInAModeWithTeammates()
    {
        Assert.True(RoomMode.Arena.HasTeams);
        Assert.True(RoomMode.Duo.HasTeams);
        Assert.False(RoomMode.Solo.HasTeams);
        Assert.False(RoomMode.FreeForAll.HasTeams);
    }

    [Fact]
    public void ModeIsFoundByTheTextOfTheLobby()
    {
        Assert.Equal(RoomMode.Duo, RoomMode.Find(RoomMode.Duo.Id));
        Assert.Null(RoomMode.Find("a mode of another version"));
    }

    private static RoomPlayer GetPlayer(ulong steamId, int team)
    {
        return new RoomPlayer(steamId, $"Player {steamId}", team, IsOwner: steamId == 1);
    }

    private static CustomRoom GetRoom(List<RoomPlayer> players, List<string> away)
    {
        return new CustomRoom(
            Lobby: 100,
            Owner: 1,
            OwnerName: "Player 1",
            IsPrivate: false,
            Mode: RoomMode.Arena,
            Size: 4,
            Teams: new RoomTeams(),
            Players: players,
            Away: away);
    }
}
