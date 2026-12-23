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
