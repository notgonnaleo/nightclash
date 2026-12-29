using Nightclash.Mod.Models;
using Nightclash.Mod.Modules;

namespace Nightclash.Mod.Tests;

/// <summary>
/// What the players of a custom match room can change, and what each one reads about it. The owner has Steam id 1.
/// </summary>
public class RoomChoicesTests
{
    [Theory]
    [InlineData(false, false, false, false, "You are not in a room")]
    [InlineData(true, true, true, false, "The match is starting")]
    [InlineData(true, false, false, true, "Only the owner of the room can do that")]
    [InlineData(true, false, false, false, null)]
    [InlineData(true, false, true, true, null)]
    public void RoomChangesOnlyWhenThePlayerCanChangeIt(bool isInRoom, bool isPlaying, bool isOwner, bool ownerOnly, string? refusal)
    {
        Assert.Equal(refusal, CustomRoomModule.GetRefusal(isInRoom, isPlaying, isOwner, ownerOnly));
    }

    [Theory]
    [InlineData(2, 1, 3)]
    [InlineData(5, 1, 6)]
    [InlineData(6, 1, 2)] // after the largest comes the smallest
    [InlineData(6, 4, 4)] // that still has everyone
    [InlineData(6, 6, null)]
    public void SizeGoesUpToSixAndStartsAgain(int size, int players, int? next)
    {
        Assert.Equal(next, CustomRoomModule.GetNextSize(size, players));
    }

    [Theory]
    [InlineData("4", 4)]
    [InlineData("1", 2)]
    [InlineData("9", 6)]
    [InlineData("", 6)] // not readable: the mode's own
    public void RoomHasTwoToSixPlaces(string size, int places)
    {
        Assert.Equal(places, CustomRoomModule.GetRoomSize(size, RoomMode.Duo));
    }

    [Fact]
    public void ChangeTeamGoesToTheNextFreeTeam()
    {
        // The player is in Team B: C comes next, then A.
        int[] others = CustomRoomModule.GetOtherTeams(own: 1, teamCount: 3);

        Assert.Equal([2, 0], others);
        Assert.Equal(2, CustomRoomModule.GetFreeTeam(RoomTeams.Parse("1;2;"), others, places: 1));
        Assert.Equal(0, CustomRoomModule.GetFreeTeam(RoomTeams.Parse(";2;3"), others, places: 1));
        Assert.Null(CustomRoomModule.GetFreeTeam(RoomTeams.Parse("1;2;3"), others, places: 1));
    }

    [Theory]
    [InlineData("123456:1", 1)]
    [InlineData("123456:", null)]
    [InlineData("", null)]
    public void TeamRequestIsRead(string request, int? team)
    {
        Assert.Equal(team, CustomRoomModule.ReadTeamRequest(request));
    }

    [Fact]
    public void EveryoneIsToldWhoCameAndWhoLeft()
    {
        CustomRoom before = GetRoom(RoomMode.Solo, GetPlayer(1, "Leo", 0), GetPlayer(2, "Sam", 1), GetPlayer(3, "Ana", 2));
        CustomRoom now = GetRoom(RoomMode.Solo, GetPlayer(1, "Leo", 0), GetPlayer(2, "Sam", 1), GetPlayer(4, "Rui", 2));

        Assert.Equal(["Rui entered the room", "Ana left the room"], CustomRoomModule.GetRoomNews(before, now, player: 1));
        Assert.Equal(["Ana left the room"], CustomRoomModule.GetRoomNews(before, now, player: 4)); // not about themself
    }

    [Fact]
    public void OnlyTheOwnerIsToldThatTheMatchCanStart()
    {
        CustomRoom before = GetRoom(RoomMode.Arena, GetPlayer(1, "Leo", 0), GetPlayer(2, "Sam", 0));
        CustomRoom now = GetRoom(RoomMode.Arena, GetPlayer(1, "Leo", 0), GetPlayer(2, "Sam", 1));

        Assert.Equal(["You can start the match"], CustomRoomModule.GetRoomNews(before, now, player: 1));
        Assert.Empty(CustomRoomModule.GetRoomNews(before, now, player: 2));
        Assert.Empty(CustomRoomModule.GetRoomNews(now, now, player: 1)); // told once
    }

    [Fact]
    public void OnlyGuestsAreToldTheNewMode()
    {
        CustomRoom before = GetRoom(RoomMode.Arena, GetPlayer(1, "Leo", 0), GetPlayer(2, "Sam", 1));
        CustomRoom now = GetRoom(RoomMode.Solo, GetPlayer(1, "Leo", 0), GetPlayer(2, "Sam", 1));

        Assert.Equal(["The owner chose Battle Royale Solo"], CustomRoomModule.GetRoomNews(before, now, player: 2));
        Assert.Empty(CustomRoomModule.GetRoomNews(before, now, player: 1));
    }

    [Theory]
    [InlineData("Leo", "Leo")]
    [InlineData("<b>Leo</b>", "b Leo /b")] // the game's text markup
    [InlineData("Leo\n", "Leo")]
    [InlineData("<>", "Player")]
    [InlineData("", "Player")]
    public void NameNeverAddsMarkup(string name, string shown)
    {
        Assert.Equal(shown, CustomRoomModule.CleanName(name));
    }

    [Fact]
    public void LongNameIsCutInTheRoomsTexts()
    {
        Assert.Equal("123456789012345678", CustomRoomMenu.Short("123456789012345678"));
        Assert.Equal("12345678901234567…", CustomRoomMenu.Short("1234567890123456789"));
    }

    [Fact]
    public void RowOfTheListSaysWhoseRoomItIsAndHowFull()
    {
        RoomListing listing = new RoomListing(Lobby: 500, OwnerName: "Leo", RoomMode.Duo, Players: 2, Size: 6);

        Assert.Equal("Leo's room   BR Duo   2/6", CustomRoomMenu.RowOf(listing));
    }

    [Fact]
    public void BoxShowsTheOwnerAndTheOpenPlaces()
    {
        Assert.Equal("* Leo\nSam\nOpen", CustomRoomMenu.GetPlayersText([GetPlayer(1, "Leo", 0), GetPlayer(2, "Sam", 0)], openPlaces: 1));
        Assert.Equal("", CustomRoomMenu.GetPlayersText([], openPlaces: 0));
    }

    private static RoomPlayer GetPlayer(ulong steamId, string name, int team)
    {
        return new RoomPlayer(steamId, name, team, IsOwner: steamId == 1);
    }

    private static CustomRoom GetRoom(RoomMode mode, params RoomPlayer[] players)
    {
        return new CustomRoom(
            Lobby: 100,
            Owner: 1,
            OwnerName: "Leo",
            IsPrivate: false,
            Mode: mode,
            Size: 6,
            Teams: new RoomTeams(),
            Players: players,
            Away: []);
    }
}
