using Nightclash.GameApi.Models;
using Nightclash.Mod.Models;
using Nightclash.Mod.Modules;
using Nightclash.Mod.Services;
using Nightclash.Shared;
using Nightclash.Shared.Models;

namespace Nightclash.Mod.Tests;

/// <summary>
/// The scoreboard at the end of a match: who goes where.
/// </summary>
public class MatchResultTests
{
    private const long DecidedAt = 1_000_000;

    [Fact]
    public void BattleRoyaleGoesByWhoDiedLaterNotByKills()
    {
        var players = GetPlayers(MatchMode.BattleRoyale, winners: [1], reached: new() { [2] = 500, [3] = 900 },
            Someone(2, side: 2, kills: 9), Someone(3, side: 3, kills: 0), Someone(1, side: 1, kills: 1));

        Assert.Equal(["1", "3", "2"], players.Select(player => player.Name));
        Assert.Equal([1, 2, 3], players.Select(player => player.Place));
    }

    [Fact]
    public void WinnerComesFirstWhenNobodyIsLeftStanding()
    {
        var players = GetPlayers(MatchMode.BattleRoyale, winners: [2], reached: new() { [1] = 900, [2] = 900 }, Someone(1, side: 1), Someone(2, side: 2));

        Assert.Equal(["2", "1"], players.Select(player => player.Name));
    }

    [Fact]
    public void TeamGetsThePlaceOfItsLastPlayerAndShowsItOnce()
    {
        var players = GetPlayers(MatchMode.BattleRoyale, winners: [1], reached: new() { [2] = 100, [3] = 800, [4] = 100, [5] = 700, [6] = 600 },
            Someone(1, side: 1, kills: 2), Someone(2, side: 1, kills: 5), Someone(3, side: 2), Someone(4, side: 2), Someone(5, side: 3), Someone(6, side: 3));

        Assert.Equal(["2", "1", "3", "4", "5", "6"], players.Select(player => player.Name));
        Assert.Equal([1, null, 2, null, 3, null], players.Select(player => player.Place));
        Assert.Equal([0, 0, 1, 1, 2, 2], players.Select(player => player.Team));
    }

    [Fact]
    public void PlayerWhoLeftBeforeTheDeathmatchIsMarkedAndGoesByWhenTheyWereSeen()
    {
        var players = GetPlayers(MatchMode.BattleRoyale, winners: [1], reached: new() { [2] = DecidedAt - 5_000 },
            Someone(1, side: 1), Someone(3, side: 3, seenAt: DecidedAt - 300_000), Someone(2, side: 2));

        Assert.Equal(["1", "2", "3"], players.Select(player => player.Name));
        Assert.Equal([false, false, true], players.Select(player => player.HasLeft));
    }

    [Fact]
    public void ArenaHasNoPlacesAndTheWinningTeamComesFirst()
    {
        var players = GetPlayers(MatchMode.Arena, winners: [3, 4], reached: [], Someone(1, side: 1, kills: 5), Someone(2, side: 1), Someone(3, side: 2), Someone(4, side: 2, kills: 1));

        Assert.Equal(["4", "3", "1", "2"], players.Select(player => player.Name));
        Assert.All(players, player => Assert.Null(player.Place));
    }

    [Fact]
    public void FreeForAllGoesByRoundsWon()
    {
        var players = GetPlayers(MatchMode.FreeForAll, winners: [3], reached: new() { [3] = 2, [2] = 1 }, Someone(1, side: 1, kills: 4), Someone(2, side: 2), Someone(3, side: 3));

        Assert.Equal(["3", "2", "1"], players.Select(player => player.Name));
    }

    [Theory]
    [InlineData(MatchMode.BattleRoyale, 1, 1, 5, "Battle Royale")]
    [InlineData(MatchMode.BattleRoyale, 2, 2, 4, "Battle Royale Duo")]
    [InlineData(MatchMode.Arena, 1, 1, 1, "Arena")]
    [InlineData(MatchMode.Arena, 2, 2, 2, "Arena Duo")]
    [InlineData(MatchMode.Arena, 3, 1, 3, "Arena 1v3")]
    [InlineData(MatchMode.FreeForAll, 1, 1, 3, "Free-for-All")]
    public void ModeSaysHowTheTeamsAre(MatchMode mode, int teamSize, int own, int rivals, string expected)
    {
        Assert.Equal(expected, MatchResultModule.GetModeText(mode, teamSize, own, rivals));
    }

    [Theory]
    [InlineData("solo", new[] { 0, 0, 0, 0, 0, 0 })]
    [InlineData("duo", new[] { 0, 0, 1, 1, 2, 2 })]
    [InlineData("trio", new[] { 0, 0, 0, 1, 1, 1 })]
    [InlineData("arena", new[] { 0, 0, 1, 1 })]
    public void TeamsStandApartOnlyWhenThereAreTeams(string match, int[] expected)
    {
        MatchResult result = ScoreboardTest.GetResult(match);

        Assert.Equal(expected, Enumerable.Range(0, result.Players.Count).Select(row => ScoreboardMenu.GetGaps(result.Players, row)));
    }

    [Fact]
    public void RoundsStandNextToTheResult()
    {
        Assert.Equal("Victory   2 – 1", ScoreboardMenu.GetResultText(ScoreboardTest.GetResult("arena")));
        Assert.Equal("Defeat", ScoreboardMenu.GetResultText(ScoreboardTest.GetResult("duo")));
    }

    [Fact]
    public void WhoLeftIsSaidUnderTheName()
    {
        IReadOnlyList<MatchResultPlayer> players = ScoreboardTest.GetResult("solo").Players;

        Assert.Equal("Wylder", ScoreboardMenu.GetHeroText(players[0]));
        Assert.Equal("Revenant  ·  left", ScoreboardMenu.GetHeroText(players[5]));
    }

    [Fact]
    public void EveryPartOfTheScoreboardIsInsideItsPanel()
    {
        ScreenLayout layout = ScreenLayouts.Scoreboard;
        BarShape panel = layout.Bars[0];
        var parts = layout.Bars.Select(bar => (bar.X, bar.Y, bar.Width, bar.Height))
            .Concat(layout.Pictures.Select(picture => (picture.X, picture.Y, picture.Width, picture.Height)))
            .Concat(layout.Texts.Select(text => (text.X, text.Y, text.Width, text.Height)))
            .Append((layout.Rows!.X, layout.Rows.Y, RowsPlace.RowWidth, RowsPlace.RowHeight));

        Assert.All(parts, part =>
        {
            Assert.InRange(part.Item1, panel.X, panel.X + panel.Width - part.Item3);
            Assert.InRange(part.Item2, panel.Y, panel.Y + panel.Height - part.Item4);
        });
    }

    private static List<MatchResultPlayer> GetPlayers(MatchMode mode, List<ulong> winners, Dictionary<ulong, long> reached, params MatchResultModule.Participant[] everyone)
    {
        return MatchResultModule.GetPlayers([.. everyone], winners, reached, mode, DecidedAt);
    }

    private static MatchResultModule.Participant Someone(ulong steamId, ulong side, int kills = 0, long seenAt = DecidedAt)
    {
        return new MatchResultModule.Participant { SteamId = steamId, Side = side, Name = steamId.ToString(), Kills = kills, LastSeenAt = seenAt };
    }
}
