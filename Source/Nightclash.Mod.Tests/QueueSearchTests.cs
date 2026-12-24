using Nightclash.Mod.Models;
using Nightclash.Mod.Modules;
using Nightclash.Shared.ModFlags;
using Nightclash.Shared.Models;
using Queue = Nightclash.Mod.Modules.MatchmakingModule.Queue;

namespace Nightclash.Mod.Tests;

/// <summary>
/// The search for a match: who can search, which lobby they enter, what a party's host tells its members.
/// </summary>
public class QueueSearchTests
{
    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 4)]
    [InlineData(3, 6)]
    public void ArenaHasTwoFullTeams(int teamSize, int players)
    {
        Assert.Equal(players, MatchmakingModule.GetNeed(Queue.Arena, teamSize, needOverride: 0));
    }

    [Theory]
    [InlineData(1, 6)]
    [InlineData(2, 3)]
    [InlineData(3, 2)]
    public void BattleRoyaleAlwaysHasSixPlayers(int teamSize, int teams)
    {
        int players = MatchmakingModule.GetNeed(Queue.BattleRoyale, teamSize, needOverride: 0);

        Assert.Equal(6, players);
        Assert.Equal(teams, QueuePacking.TeamsFor(players, teamSize));
    }

    [Fact]
    public void TestMatchAlwaysHasPlaceForARival()
    {
        // mm_need 2 with a team of 3: the fourth player is the rival.
        Assert.Equal(4, MatchmakingModule.GetNeed(Queue.Arena, size: 3, needOverride: 2));
        Assert.Equal(3, MatchmakingModule.GetNeed(Queue.BattleRoyale, size: 1, needOverride: 3));
    }

    [Theory]
    [InlineData(1, 0, 6)]
    [InlineData(2, 0, 6)]
    [InlineData(3, 0, 3)] // enough players already: the party plays alone
    [InlineData(5, 0, 5)]
    [InlineData(1, 2, 3)] // mm_need, never fewer than 3
    [InlineData(1, 4, 4)]
    public void FreeForAllTakesSixPlayersOrAWholeParty(int partySize, int needOverride, int players)
    {
        Assert.Equal(players, MatchmakingModule.GetFreeForAllNeed(partySize, needOverride));
    }

    [Fact]
    public void EachQueueMeetsOnlyItself()
    {
        List<string> queues = [MatchmakingModule.GetQueueMode(Queue.FreeForAll, teamSize: 1)];
        for (int teamSize = 1; teamSize <= 3; teamSize++)
        {
            queues.Add(MatchmakingModule.GetQueueMode(Queue.Arena, teamSize));
            queues.Add(MatchmakingModule.GetQueueMode(Queue.BattleRoyale, teamSize));
        }

        Assert.Equal(queues.Count, queues.Distinct().Count());
    }

    [Fact]
    public void QueueHasItsName()
    {
        Assert.Equal("Arena", MatchmakingModule.GetQueueName(Queue.Arena, teamSize: 1));
        Assert.Equal("Arena Duo", MatchmakingModule.GetQueueName(Queue.Arena, teamSize: 2));
        Assert.Equal("Battle Royale Trio", MatchmakingModule.GetQueueName(Queue.BattleRoyale, teamSize: 3));
        Assert.Equal("Free-for-All", MatchmakingModule.GetQueueName(Queue.FreeForAll, teamSize: 1));
    }

    [Theory]
    [InlineData(MatchMode.Arena)]
    [InlineData(MatchMode.BattleRoyale)]
    [InlineData(MatchMode.FreeForAll)]
    public void QueueOfAModePlaysThatMode(MatchMode mode)
    {
        Assert.Equal(mode, MatchmakingModule.GetMatchMode(MatchmakingModule.GetQueue(mode)));
    }

    [Fact]
    public void OnlyThePartysHostSearches()
    {
        Assert.Contains("host", MatchmakingModule.GetPartyRefusal(isPartyHost: false, players: 2, teamSize: 2, freeForAll: false));
        Assert.Null(MatchmakingModule.GetPartyRefusal(isPartyHost: true, players: 2, teamSize: 2, freeForAll: false));
    }

    [Theory]
    [InlineData(2, 1, "Duo")]
    [InlineData(3, 2, "Trio")]
    public void PartyLargerThanTheTeamIsToldWhatToChoose(int players, int teamSize, string choice)
    {
        Assert.Contains($"choose {choice}", MatchmakingModule.GetPartyRefusal(isPartyHost: true, players, teamSize, freeForAll: false));
        Assert.Null(MatchmakingModule.GetPartyRefusal(isPartyHost: true, players, teamSize, freeForAll: true));
    }

    [Fact]
    public void PartyMemberReadsTheHostsSearch()
    {
        string text = MatchmakingModule.GetPartyQueueText(lobby: 500, Queue.BattleRoyale, teamSize: 2, need: 4);

        Assert.Equal((500UL, Queue.BattleRoyale, 2, 4), MatchmakingModule.ReadPartyQueueText(text));
    }

    [Theory]
    [InlineData("")] // the host does not search
    [InlineData("500;1;2")]
    [InlineData("500;1;2;many")]
    [InlineData("500;1;0;4")] // a team has 1 to 3 players
    [InlineData("500;1;4;8")]
    public void TextThatIsNotASearchIsIgnored(string text)
    {
        Assert.Null(MatchmakingModule.ReadPartyQueueText(text));
    }

    [Fact]
    public void SearchIsTheSameInAnotherLobby()
    {
        string first = MatchmakingModule.GetPartyQueueText(lobby: 500, Queue.Arena, teamSize: 2, need: 4);
        string moved = MatchmakingModule.GetPartyQueueText(lobby: 400, Queue.Arena, teamSize: 2, need: 4);
        string other = MatchmakingModule.GetPartyQueueText(lobby: 400, Queue.Arena, teamSize: 3, need: 6);

        Assert.Equal(MatchmakingModule.SearchOf(first), MatchmakingModule.SearchOf(moved));
        Assert.NotEqual(MatchmakingModule.SearchOf(first), MatchmakingModule.SearchOf(other));
        Assert.Equal("", MatchmakingModule.SearchOf(""));
    }

    [Theory]
    [InlineData("2", 2, true)]
    [InlineData("1", 2, false)]
    [InlineData("0", 1, false)]
    [InlineData("", 3, true)] // a new lobby: a whole team fits
    public void PartyEntersOnlyALobbyWithPlaceForAll(string fit, int partySize, bool canEnter)
    {
        Assert.Equal(canEnter, MatchmakingModule.HasPlaceForParty(fit, teamSize: 3, partySize));
    }

    [Theory]
    [InlineData(1, 2, 0)]
    [InlineData(2, 2, 1)]
    [InlineData(1, 6, 14)]
    [InlineData(6, 6, 19)]
    public void SearchMessageSaysHowManyPlayersAreThere(int players, int need, int slot)
    {
        // The slots go 1 of 2, 2 of 2, 1 of 3, ... up to 6 of 6.
        Assert.Equal(slot, GameFlags.Matchmaking.SearchCountSlot(players, need));
    }

    [Fact]
    public void SearchMessageOutsideTheCountsDoesNotExist()
    {
        Assert.Equal(-1, GameFlags.Matchmaking.SearchCountSlot(n: 0, m: 2));
        Assert.Equal(-1, GameFlags.Matchmaking.SearchCountSlot(n: 3, m: 2));
        Assert.Equal(-1, GameFlags.Matchmaking.SearchCountSlot(n: 1, m: 7));
    }
}
