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
}
