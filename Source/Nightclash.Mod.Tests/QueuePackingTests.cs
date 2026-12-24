using Nightclash.Mod.Models;

namespace Nightclash.Mod.Tests;

/// <summary>
/// A ticket is a party in the queue: its id and how many players it has.
/// </summary>
public class QueuePackingTests
{
    [Fact]
    public void PartyStaysTogetherAndSoloPlayersFillTheOtherTeam()
    {
        QueueTicket solo = new QueueTicket(Party: 1, Size: 1);
        QueueTicket party = new QueueTicket(Party: 2, Size: 2);
        QueueTicket otherSolo = new QueueTicket(Party: 3, Size: 1);

        Dictionary<ulong, int>? teams = QueuePacking.Pack([solo, party, otherSolo], teamSize: 2, teams: 2);

        Assert.NotNull(teams);
        Assert.Equal(teams[solo.Party], teams[otherSolo.Party]);
        Assert.NotEqual(teams[solo.Party], teams[party.Party]);
    }

    [Fact]
    public void OrderOfThePartiesDoesNotChangeTheTeams()
    {
        // Every game sees the queue in its own order, and all of them must build the same teams.
        QueueTicket solo = new QueueTicket(Party: 1, Size: 1);
        QueueTicket party = new QueueTicket(Party: 2, Size: 2);
        QueueTicket otherSolo = new QueueTicket(Party: 3, Size: 1);

        Dictionary<ulong, int>? teams = QueuePacking.Pack([solo, party, otherSolo], teamSize: 2, teams: 2);
        Dictionary<ulong, int>? teamsInAnotherGame = QueuePacking.Pack([party, otherSolo, solo], teamSize: 2, teams: 2);

        Assert.NotNull(teams);
        Assert.NotNull(teamsInAnotherGame);
        Assert.Equal(teams[solo.Party], teamsInAnotherGame[solo.Party]);
        Assert.Equal(teams[party.Party], teamsInAnotherGame[party.Party]);
        Assert.Equal(teams[otherSolo.Party], teamsInAnotherGame[otherSolo.Party]);
    }

    [Fact]
    public void PartyIsNeverSplit()
    {
        // 6 players for two teams of 3, but one of the parties of 2 would have to be split.
        List<QueueTicket> tickets =
        [
            new QueueTicket(Party: 1, Size: 2),
            new QueueTicket(Party: 2, Size: 2),
            new QueueTicket(Party: 3, Size: 2),
        ];

        Assert.Null(QueuePacking.Pack(tickets, teamSize: 3, teams: 2));
    }

    [Fact]
    public void PartyLargerThanTheTeamDoesNotFit()
    {
        List<QueueTicket> tickets = [new QueueTicket(Party: 1, Size: 3)];

        Assert.Null(QueuePacking.Pack(tickets, teamSize: 2, teams: 2));
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(3, 2)]
    public void HighestPartyIsSentAwayButNeverTheOwners(ulong ownerParty, ulong partySentAway)
    {
        List<QueueTicket> tickets =
        [
            new QueueTicket(Party: 1, Size: 2),
            new QueueTicket(Party: 2, Size: 2),
            new QueueTicket(Party: 3, Size: 2),
        ];

        List<ulong> sentAway = QueuePacking.Bounce(tickets, teamSize: 3, need: 6, keep: ownerParty);

        Assert.Equal([partySentAway], sentAway);
    }

    [Fact]
    public void QueueTakesOnlyAPartyThatStillFits()
    {
        QueueTicket solo = new QueueTicket(Party: 1, Size: 1);
        QueueTicket duo = new QueueTicket(Party: 2, Size: 2);
        QueueTicket otherDuo = new QueueTicket(Party: 3, Size: 2);

        Assert.Equal(2, QueuePacking.Fit([duo], teamSize: 2, need: 4));
        Assert.Equal(1, QueuePacking.Fit([duo, solo], teamSize: 2, need: 4));
        Assert.Equal(0, QueuePacking.Fit([duo, otherDuo], teamSize: 2, need: 4));
    }

    [Fact]
    public void BattleRoyaleDuoFillsThreeTeams()
    {
        QueueTicket[] tickets = [new(Party: 1, Size: 1), new(Party: 2, Size: 2), new(Party: 3, Size: 1), new(Party: 4, Size: 2)];

        Dictionary<ulong, int>? packed = QueuePacking.Pack(tickets, teamSize: 2, teams: QueuePacking.TeamsFor(need: 6, teamSize: 2));

        Assert.NotNull(packed);
        Assert.Equal(packed[1], packed[3]);
        Assert.Equal(3, packed.Values.Distinct().Count());
    }

    [Fact]
    public void EveryPlayerGoesToTheTeamOfTheirParty()
    {
        Dictionary<ulong, int> packed = new Dictionary<ulong, int> { [1] = 0, [2] = 1, [3] = 0 };
        List<(ulong Player, ulong Party)> players = [(30, 3), (21, 2), (20, 2), (10, 1)];

        Assert.Equal("10,30;20,21", QueuePacking.ToTeams(packed, teams: 2, players).ToString());
    }

    [Fact]
    public void FreeForAllCountsOnlyPlayers()
    {
        List<QueueTicket> tickets =
        [
            new QueueTicket(Party: 1, Size: 2),
            new QueueTicket(Party: 2, Size: 2),
            new QueueTicket(Party: 3, Size: 3),
        ];

        // 7 players for 6 places.
        Assert.Equal([3UL], QueuePacking.FreeForAllBounce(tickets, need: 6, keep: 1));
        Assert.Equal([2UL], QueuePacking.FreeForAllBounce(tickets, need: 6, keep: 3));
        Assert.Equal(0, QueuePacking.FreeForAllFit(tickets, need: 6));
        Assert.Equal(1, QueuePacking.FreeForAllFit([new QueueTicket(Party: 1, Size: 2), new QueueTicket(Party: 3, Size: 3)], need: 6));
        Assert.Equal(3, QueuePacking.FreeForAllFit([], need: 6));
    }

    [Fact]
    public void FreeForAllPlayersAreEachATeam()
    {
        Assert.Equal("10;20;30", QueuePacking.FreeForAllTeams([30, 10, 20]).ToString());
    }

    [Fact]
    public void OwnersPartyStaysEvenWhenItDoesNotFit()
    {
        List<QueueTicket> tickets = [new QueueTicket(Party: 1, Size: 3)];

        Assert.Empty(QueuePacking.Bounce(tickets, teamSize: 2, need: 4, keep: 1));
        Assert.Empty(QueuePacking.FreeForAllBounce(tickets, need: 2, keep: 1));
    }
}
