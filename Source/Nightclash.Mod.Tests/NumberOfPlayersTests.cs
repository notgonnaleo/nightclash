using Nightclash.Mod.Services;

namespace Nightclash.Mod.Tests;

/// <summary>
/// Number of Players in the expedition menu follows the size of the party.
/// </summary>
public class NumberOfPlayersTests
{
    [Theory]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, false)] // no team is that large
    public void ChoiceFollowsAPartyOfUpToThree(int partySize, bool changes)
    {
        Assert.Equal(changes, NumberOfPlayersService.NeedsPartySize(CommenceService.Phase.Idle, isPartyMember: false, partySize));
    }

    [Fact]
    public void ChoiceIsLeftToAPartyMemberAndToASearch()
    {
        Assert.False(NumberOfPlayersService.NeedsPartySize(CommenceService.Phase.Idle, isPartyMember: true, partySize: 2));
        Assert.False(NumberOfPlayersService.NeedsPartySize(CommenceService.Phase.Searching, isPartyMember: false, partySize: 2));
    }

    [Theory]
    [InlineData(3, 1, true)] // alone with Trio left over from the last match
    [InlineData(3, 2, true)]
    [InlineData(1, 2, true)]
    [InlineData(1, 1, false)]
    [InlineData(3, 3, false)]
    public void FirstTimeTheChoiceBecomesThePartySize(int numberOfPlayers, int partySize, bool changes)
    {
        Assert.Equal(changes, NumberOfPlayersService.NeedsChange(numberOfPlayers, partySize, isFirstTime: true));
    }

    [Theory]
    [InlineData(3, 1, false)] // alone, and wants two random teammates
    [InlineData(3, 2, false)]
    [InlineData(1, 2, true)]
    [InlineData(2, 3, true)]
    public void LaterOnlyLessThanThePartyIsPutBack(int numberOfPlayers, int partySize, bool changes)
    {
        Assert.Equal(changes, NumberOfPlayersService.NeedsChange(numberOfPlayers, partySize, isFirstTime: false));
    }
}
