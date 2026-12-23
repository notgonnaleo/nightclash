using Nightclash.Mod.Models;
using Nightclash.Mod.Modules;

namespace Nightclash.Mod.Tests;

/// <summary>
/// What the owner of the queue decides: whether everybody is there, who hosts, and when a Free-for-All starts.
/// </summary>
public class QueueOwnerTests
{
    private const long Now = 1_000_000;
    private const long FortySeconds = 40_000;

    [Fact]
    public void MatchWaitsForAPlayersPartyData()
    {
        QueueTicket solo = new QueueTicket(Party: 1, Size: 1);
        QueueTicket notArrivedYet = new QueueTicket(Party: 0, Size: 0);

        Assert.False(QueuePacking.IsComplete([solo, notArrivedYet]));
        Assert.True(QueuePacking.IsComplete([solo, new QueueTicket(Party: 2, Size: 1)]));
    }

    [Fact]
    public void MatchWaitsForEveryPlayerOfAParty()
    {
        QueueTicket playerOfAParty = new QueueTicket(Party: 1, Size: 2);

        Assert.False(QueuePacking.IsComplete([playerOfAParty]));
        Assert.True(QueuePacking.IsComplete([playerOfAParty, playerOfAParty]));
    }

    [Fact]
    public void LeaderOfTheLargestPartyHosts()
    {
        const ulong Owner = 1;
        QueueTicket solo = new QueueTicket(Party: Owner, Size: 1);
        QueueTicket duo = new QueueTicket(Party: 2, Size: 2);
        QueueTicket trio = new QueueTicket(Party: 3, Size: 3);

        Assert.Equal(trio.Party, QueuePacking.GetHost([solo, duo, trio], Owner));
        Assert.Equal(Owner, QueuePacking.GetHost([solo, new QueueTicket(Party: 4, Size: 1)], Owner));
    }

    [Fact]
    public void FreeForAllStartsAfterFortySecondsOrWhenFull()
    {
        const long StartAt = Now + FortySeconds;

        Assert.Equal(StartAt, MatchmakingModule.GetFreeForAllStart(players: 3, startAt: null, Now));
        Assert.False(MatchmakingModule.IsFreeForAllReady(isComplete: true, players: 3, need: 6, StartAt, StartAt - 1));
        Assert.True(MatchmakingModule.IsFreeForAllReady(isComplete: true, players: 3, need: 6, StartAt, StartAt));
        Assert.True(MatchmakingModule.IsFreeForAllReady(isComplete: true, players: 6, need: 6, StartAt, Now));
        Assert.False(MatchmakingModule.IsFreeForAllReady(isComplete: false, players: 6, need: 6, StartAt, Now));
    }

    [Fact]
    public void FreeForAllStartTimeDoesNotChangeWhenAnotherPlayerComes()
    {
        long toldBefore = Now + 10_000;

        Assert.Equal(toldBefore, MatchmakingModule.GetFreeForAllStart(players: 4, toldBefore, Now));
    }

    [Fact]
    public void FreeForAllWithTwoPlayersHasNoStartTime()
    {
        Assert.Null(MatchmakingModule.GetFreeForAllStart(players: 2, startAt: Now + 10_000, Now));
    }
}
