using Nightclash.GameApi.Models;
using Nightclash.Mod.Modules;
using Nightclash.Shared.Models;

namespace Nightclash.Mod.Tests;

/// <summary>
/// What a match sends to our API.
/// </summary>
public class MatchReportTests
{
    [Fact]
    public void EachWinnerIsReportedOnce()
    {
        Assert.Equal([5L, 7L], MatchReportModule.GetWinnerSteamIds([5, 0, 7, 5])); // 0: a player whose Steam id is not known
    }

    [Fact]
    public void ScoreIsNotReadAfterTheConnectionIsLost()
    {
        const ulong OwnId = 5;

        Assert.True(MatchReportModule.IsReportedPlayer(new Player { Slot = 0, SteamId = OwnId }, OwnId));
        Assert.False(MatchReportModule.IsReportedPlayer(new Player { Slot = 0, SteamId = 0 }, OwnId));
    }

    [Fact]
    public void DownedPlayerWhoGetsUpWasRevived()
    {
        Assert.True(MatchReportModule.IsRevived(stateBefore: 1, state: 2, MatchMode.BattleRoyale));
        Assert.False(MatchReportModule.IsRevived(stateBefore: 0, state: 2, MatchMode.BattleRoyale));
        Assert.False(MatchReportModule.IsRevived(stateBefore: 1, state: 0, MatchMode.BattleRoyale));
    }

    [Theory]
    [InlineData(MatchMode.Arena)]
    [InlineData(MatchMode.FreeForAll)]
    public void GettingUpInTheArenaIsNotARevive(MatchMode mode)
    {
        Assert.False(MatchReportModule.IsRevived(stateBefore: 1, state: 2, mode));
    }

    [Fact]
    public void ReviverIsWhoEmptiedTheReviveBar()
    {
        Player teammate = new Player { Slot = 1, Handle = 11 };
        Player other = new Player { Slot = 2, Handle = 12 };
        List<Player> players = [GetLocal(revivedBy: null), other, teammate];

        Assert.Equal(teammate, MatchReportModule.GetReviver(GetLocal(revivedBy: 11), players));
    }

    [Fact]
    public void ReviverThatIsNotKnownIsNobody()
    {
        List<Player> players = [GetLocal(revivedBy: 10), new Player { Slot = 1, Handle = 11 }];

        Assert.Null(MatchReportModule.GetReviver(GetLocal(revivedBy: null), players));
        Assert.Null(MatchReportModule.GetReviver(GetLocal(revivedBy: 10), players)); // never the player themself
        Assert.Null(MatchReportModule.GetReviver(new Player { Slot = 0, Handle = 10 }, players));
    }

    [Fact]
    public void PlayerOfAPartyIsReportedWithItsLeader()
    {
        Assert.Equal((7UL, 3), MatchmakingModule.GetMatchParty(isFromRoom: false, leader: 7, size: 3));
    }

    [Fact]
    public void PlayerAloneIsTheirOwnParty()
    {
        const ulong OwnId = 5;

        Assert.Equal((OwnId, 1), MatchmakingModule.GetMatchParty(isFromRoom: false, leader: OwnId, size: 1));
    }

    [Fact]
    public void RoomsMatchHasNoParties()
    {
        // The party of an earlier search does not count.
        Assert.Null(MatchmakingModule.GetMatchParty(isFromRoom: true, leader: 7, size: 3));
    }

    [Fact]
    public void PartyWithNoLeaderIsNotReported()
    {
        Assert.Null(MatchmakingModule.GetMatchParty(isFromRoom: false, leader: 0, size: 1));
    }

    private static Player GetLocal(ulong? revivedBy)
    {
        return new Player { Slot = 0, Handle = 10, Downed = new DownedState { RevivedBy = revivedBy } };
    }
}
