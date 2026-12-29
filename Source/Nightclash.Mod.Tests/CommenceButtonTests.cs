using Nightclash.Mod.Services;

namespace Nightclash.Mod.Tests;

/// <summary>
/// What a press of Commence does: the request it makes, and the line the game's dialog shows (no line = the game's own Commence).
/// </summary>
public class CommenceButtonTests
{
    private const int Arena = CommenceService.ArenaCardRow;
    private const int BattleRoyale = CommenceService.BattleRoyaleCardRow;
    private const int FreeForAll = CommenceService.FreeForAllCardRow;

    [Theory]
    [InlineData(CommenceService.Phase.Idle)]
    [InlineData(CommenceService.Phase.Searching)]
    public void PartyMemberStartsAndStopsNothing(CommenceService.Phase phase)
    {
        var answer = CommenceService.GetPressAnswer(phase, isPartyMember: true, partySize: 2, Arena, numberOfPlayers: 2, asksArenaLoadout: false);

        Assert.Equal(CommenceService.Request.None, answer.Request);
        Assert.Contains("host", answer.Text);
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(3, 1)]
    [InlineData(3, 2)]
    public void PartyLargerThanTheTeamIsRefused(int partySize, int numberOfPlayers)
    {
        var answer = PressWhileIdle(Arena, partySize, numberOfPlayers);

        Assert.Equal(CommenceService.Request.None, answer.Request);
        Assert.Contains($"Your party has {partySize} players", answer.Text);
    }

    [Theory]
    [InlineData(Arena, 1, 1, CommenceService.Request.StartSearch)]
    [InlineData(Arena, 2, 3, CommenceService.Request.StartSearch)]
    [InlineData(BattleRoyale, 3, 3, CommenceService.Request.StartBattleRoyaleSearch)]
    [InlineData(FreeForAll, 3, null, CommenceService.Request.StartFreeForAllSearch)]
    public void EachCardStartsItsOwnSearch(int card, int partySize, int? numberOfPlayers, CommenceService.Request request)
    {
        var answer = PressWhileIdle(card, partySize, numberOfPlayers);

        Assert.Equal(request, answer.Request);
        Assert.Contains("searching", answer.Text);
    }

    [Fact]
    public void UnreadableMenuIsLeftToTheGame()
    {
        var answer = PressWhileIdle(Arena, partySize: 1, numberOfPlayers: null);

        Assert.Equal((CommenceService.Request.None, null), answer);
    }

    [Fact]
    public void SavedLoadoutsAreAskedOnlyInTheArena()
    {
        const string ChooseLoadout = "choose your Arena loadout";

        var arena = CommenceService.GetPressAnswer(
            CommenceService.Phase.Idle, isPartyMember: false, partySize: 1, Arena, numberOfPlayers: 1, asksArenaLoadout: true);
        var battleRoyale = CommenceService.GetPressAnswer(
            CommenceService.Phase.Idle, isPartyMember: false, partySize: 1, BattleRoyale, numberOfPlayers: 1, asksArenaLoadout: true);

        Assert.Contains(ChooseLoadout, arena.Text);
        Assert.DoesNotContain(ChooseLoadout, battleRoyale.Text);
    }

    [Fact]
    public void PressWhileSearchingStopsTheSearch()
    {
        var answer = Press(CommenceService.Phase.Searching);

        Assert.Equal(CommenceService.Request.StopSearch, answer.Request);
    }

    [Theory]
    [InlineData(CommenceService.Phase.Matched, "Match found")]
    [InlineData(CommenceService.Phase.InRoom, "custom match room")]
    public void PressInAMatchOrARoomOnlySaysSo(CommenceService.Phase phase, string text)
    {
        var answer = Press(phase);

        Assert.Equal(CommenceService.Request.None, answer.Request);
        Assert.Contains(text, answer.Text);
    }

    private static (CommenceService.Request Request, string? Text) Press(CommenceService.Phase phase)
    {
        return CommenceService.GetPressAnswer(phase, isPartyMember: false, partySize: 1, Arena, numberOfPlayers: null, asksArenaLoadout: false);
    }

    private static (CommenceService.Request Request, string? Text) PressWhileIdle(int card, int partySize, int? numberOfPlayers)
    {
        return CommenceService.GetPressAnswer(
            CommenceService.Phase.Idle, isPartyMember: false, partySize, card, numberOfPlayers, asksArenaLoadout: false);
    }
}
