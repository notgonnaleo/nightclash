using Nightclash.Mod.Models;
using Nightclash.Mod.Modules;

namespace Nightclash.Mod.Tests;

/// <summary>
/// The owner starts a custom match by writing one text in the lobby, and every other game reads it.
/// </summary>
public class RoomStartTests
{
    [Fact]
    public void StartReadFromTheLobbyIsTheSame()
    {
        Guid matchGuid = Guid.NewGuid();
        RoomTeams teams = RoomTeams.Parse("1,2;3");

        var start = CustomRoomModule.ReadStartText(CustomRoomModule.GetStartText(4, teams, matchGuid));

        Assert.NotNull(start);
        Assert.Equal(4, start.Value.Round);
        Assert.Equal(teams.ToString(), start.Value.Teams.ToString());
        Assert.Equal(matchGuid, start.Value.MatchGuid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("waiting")]
    [InlineData("start:4:1;2")]
    [InlineData("start:four:1;2:id")]
    public void TextThatIsNotAStartIsIgnored(string text)
    {
        Assert.Null(CustomRoomModule.ReadStartText(text));
    }

    [Fact]
    public void StartWithoutAMatchIdStillPlays()
    {
        var start = CustomRoomModule.ReadStartText("start:4:1;2:unreadable");

        Assert.NotNull(start);
        Assert.Null(start.Value.MatchGuid);
        Assert.True(start.Value.Teams.Has(2));
    }

    [Theory]
    [InlineData(true, false, true)] // a room's players, owner or guest
    [InlineData(false, true, true)] // the queue, in the party of the match's host
    [InlineData(false, false, false)] // the queue, with strangers
    public void PlayersOfARoomStayTogetherAfterAMatch(bool fromRoom, bool keepsParty, bool stays)
    {
        Assert.Equal(stays, MatchmakingModule.StaysInParty(fromRoom, keepsParty));
    }
}
