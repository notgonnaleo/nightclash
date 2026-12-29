using Nightclash.GameApi.Models;
using Nightclash.Mod.Modules;
using Nightclash.Shared;

namespace Nightclash.Mod.Tests;

/// <summary>
/// From a found match to the expedition: the players meet at the Roundtable, get ready and leave together.
/// </summary>
public class MatchDepartureTests
{
    private const string Go = MatchmakingModule.Go;
    private const string Here = MatchmakingModule.Here;

    [Fact]
    public void StartOfTheQueueCarriesTheMatchId()
    {
        Guid matchGuid = Guid.NewGuid();

        Assert.True(MatchmakingModule.IsStartState(MatchmakingModule.GetStartState(matchGuid), out Guid? read));
        Assert.Equal(matchGuid, read);
    }

    [Fact]
    public void StartOfTheQueueWithoutAMatchIdStillPlays()
    {
        Assert.True(MatchmakingModule.IsStartState("go:not an id", out Guid? read));
        Assert.Null(read);
    }

    [Theory]
    [InlineData("")]
    [InlineData("go")]
    [InlineData("waiting")]
    public void QueueThatDidNotStartKeepsWaiting(string state)
    {
        Assert.False(MatchmakingModule.IsStartState(state, out _));
    }

    [Fact]
    public void OnlyTheHostsPartyStaysTogether()
    {
        Assert.True(MatchmakingModule.IsHostsParty(partySize: 2, partyLeader: 5, matchHost: 5));
        Assert.False(MatchmakingModule.IsHostsParty(partySize: 2, partyLeader: 6, matchHost: 5));
        Assert.False(MatchmakingModule.IsHostsParty(partySize: 1, partyLeader: 5, matchHost: 5));
    }

    [Fact]
    public void PlayerIsReadyOnlyAfterSeeingEverybody()
    {
        Assert.Equal("", MatchmakingModule.GetReadyState(seesEverybody: false, isReady: true));
        Assert.Equal(Here, MatchmakingModule.GetReadyState(seesEverybody: true, isReady: false));
        Assert.Equal(Go, MatchmakingModule.GetReadyState(seesEverybody: true, isReady: true));
    }

    [Fact]
    public void MatchStartsWhenEverybodyIsReady()
    {
        Assert.True(MatchmakingModule.CanStart(isEverybodyHere: true, isForced: false, isReady: true, others: [Go, Go]));
        Assert.False(MatchmakingModule.CanStart(isEverybodyHere: true, isForced: false, isReady: true, others: [Go, Here]));
        Assert.False(MatchmakingModule.CanStart(isEverybodyHere: true, isForced: false, isReady: false, others: [Go, Go]));
    }

    [Fact]
    public void ForcedStartWaitsOnlyForPlayersOnTheWay()
    {
        Assert.True(MatchmakingModule.CanStart(isEverybodyHere: true, isForced: true, isReady: false, others: [Here]));
        Assert.False(MatchmakingModule.CanStart(isEverybodyHere: false, isForced: true, isReady: true, others: [Go]));
    }

    [Fact]
    public void AnswerToAnOlderStartIsIgnored()
    {
        Assert.Equal(Go, MatchmakingModule.GetValueOfStart("2:go", tag: "2:"));
        Assert.Equal("", MatchmakingModule.GetValueOfStart("1:go", tag: "2:"));
        Assert.Equal(Go, MatchmakingModule.GetValueOfStart("go", tag: "")); // the queue has no tag
    }

    [Fact]
    public void MatchBeginsWhenTheExpeditionIsLoaded()
    {
        const uint Expedition = 0x3C2B2600;
        Player inTheExpedition = new Player { MapId = Expedition, Team = TeamType.Coop };

        Assert.True(MatchmakingModule.IsExpeditionLoaded(inTheExpedition, SessionRole.Client));
        Assert.False(MatchmakingModule.IsExpeditionLoaded(inTheExpedition, SessionRole.None));
        Assert.False(MatchmakingModule.IsExpeditionLoaded(new Player { MapId = MapIds.Roundtable, Team = TeamType.Coop }, SessionRole.Client));
        Assert.False(MatchmakingModule.IsExpeditionLoaded(new Player { MapId = Expedition, Team = TeamType.RoundtablePlayer }, SessionRole.Client));
        Assert.False(MatchmakingModule.IsExpeditionLoaded(local: null, SessionRole.Client));
    }

    [Fact]
    public void MatchStaysEndedOnTheWayBackToTheRoundtable()
    {
        bool isEnded = MatchmakingModule.IsMatchEnded(wasEnded: false, isOver: false);
        Assert.False(isEnded);

        isEnded = MatchmakingModule.IsMatchEnded(isEnded, isOver: true);
        Assert.True(isEnded);

        // The expedition closed: the mode forgot its result.
        isEnded = MatchmakingModule.IsMatchEnded(isEnded, isOver: false);
        Assert.True(isEnded);
    }

    [Theory]
    [InlineData(SessionRole.None, 1, 1, true)]
    [InlineData(SessionRole.Host, 1, 0, true)]
    [InlineData(SessionRole.Host, 2, 1, false)]
    [InlineData(SessionRole.Host, 0, 0, false)] // nobody else was in the match
    [InlineData(SessionRole.Client, 1, 0, false)] // the others may still be loading
    public void SessionLooksLostWithoutTheHostOrWithoutEveryPlayer(SessionRole role, int expected, int here, bool looksLost)
    {
        Assert.Equal(looksLost, MatchmakingModule.LooksLost(role, expected, here));
    }

    [Theory]
    [InlineData(6500, 2900, false)] // still loading, heard 2.9 s ago (2026-12-27: this match was ended after 5 s)
    [InlineData(59999, 0, false)] // a slow PC
    [InlineData(60000, 0, true)] // heard, but outside this session
    [InlineData(9999, 9999, false)]
    [InlineData(10000, 10000, true)] // gone
    public void HostWaitsForThePlayersItStillHears(long lostMs, long silentMs, bool isLost)
    {
        Assert.Equal(isLost, MatchmakingModule.GetLostSession(SessionRole.Host, lostMs, silentMs) != null);
    }

    [Theory]
    [InlineData(4999, false)]
    [InlineData(5000, true)] // hearing the others does not bring the session back
    public void GameWithoutASessionLeavesAfterFiveSeconds(long lostMs, bool isLost)
    {
        Assert.Equal(isLost, MatchmakingModule.GetLostSession(SessionRole.None, lostMs, silentMs: 0) != null);
    }

    [Fact]
    public void PlayerIsHeardUntilTenSecondsOfSilence()
    {
        Assert.True(MatchmakingModule.IsHeard(lastHeardMs: 1000, now: 10999));
        Assert.False(MatchmakingModule.IsHeard(lastHeardMs: 1000, now: 11000));
        Assert.False(MatchmakingModule.IsHeard(lastHeardMs: null, now: 1000));
    }
}
