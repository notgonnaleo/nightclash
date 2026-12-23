using Nightclash.Mod.Services;

namespace Nightclash.Mod.Tests;

/// <summary>
/// Number of Players in the expedition menu follows the size of the party.
/// </summary>
public class NumberOfPlayersTests
{
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, false)] // no team is that large
    public void PartyOfTwoOrThreeChangesTheChoice(int partySize, bool changes)
    {
        Assert.Equal(changes, NumberOfPlayersService.NeedsPartySize(CommenceService.Phase.Idle, isPartyMember: false, partySize));
    }

    [Fact]
    public void ChoiceIsLeftToAPartyMemberAndToASearch()
    {
        Assert.False(NumberOfPlayersService.NeedsPartySize(CommenceService.Phase.Idle, isPartyMember: true, partySize: 2));
        Assert.False(NumberOfPlayersService.NeedsPartySize(CommenceService.Phase.Searching, isPartyMember: false, partySize: 2));
    }
}
