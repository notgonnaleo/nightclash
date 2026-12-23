using Nightclash.GameApi.Models;
using Nightclash.Mod.Modules;

namespace Nightclash.Mod.Tests;

/// <summary>
/// The scoreboard is static, so the score of one test is still there in the next: each test uses players of its own.
/// </summary>
public class ScoreboardTests
{
    [Fact]
    public void KillGivesADeathToTheVictimAndAKillToTheRival()
    {
        const ushort Victim = 1;
        const ushort Rival = 2;

        ScoreboardModule.CountDeath(Victim, Rival);

        Assert.Equal((0, 1), GetScore(Victim));
        Assert.Equal((1, 0), GetScore(Rival));
    }

    [Fact]
    public void DeathToAMobGivesNobodyAKill()
    {
        const ushort Victim = 3;
        const ushort OtherPlayer = 4;

        ScoreboardModule.CountDeath(Victim, null);

        Assert.Equal((0, 1), GetScore(Victim));
        Assert.Equal((0, 0), GetScore(OtherPlayer));
    }

    [Fact]
    public void PlayerNeverGetsAKillForTheirOwnDeath()
    {
        const ushort Victim = 5;

        ScoreboardModule.CountDeath(Victim, Victim);

        Assert.Equal((0, 1), GetScore(Victim));
    }

    [Fact]
    public void StatusPageSaysWhoEachPlayerIs()
    {
        Player local = new Player { Slot = 0 };
        Player other = new Player { Slot = 1 };

        Assert.Equal("You", ScoreboardModule.GetStatusRow(local, (0, 0), isTeammate: false, isOut: true).Note);
        Assert.Equal("Teammate", ScoreboardModule.GetStatusRow(other, (0, 0), isTeammate: true, isOut: true).Note);
        Assert.Equal("Eliminated", ScoreboardModule.GetStatusRow(other, (0, 0), isTeammate: false, isOut: true).Note);
        Assert.Equal("", ScoreboardModule.GetStatusRow(other, (0, 0), isTeammate: false, isOut: false).Note);
    }

    [Fact]
    public void StatusPageHidesOnlyTheEquipmentOfARival()
    {
        Player local = new Player { Slot = 0 };
        Player other = new Player { Slot = 1 };

        Assert.False(ScoreboardModule.GetStatusRow(local, (0, 0), isTeammate: false, isOut: false).HideDetails);
        Assert.False(ScoreboardModule.GetStatusRow(other, (0, 0), isTeammate: true, isOut: false).HideDetails);
        Assert.True(ScoreboardModule.GetStatusRow(other, (0, 0), isTeammate: false, isOut: false).HideDetails);
    }

    [Fact]
    public void StatusPageCountsOneKillAndManyKills()
    {
        StatusPageRow one = ScoreboardModule.GetStatusRow(new Player(), (1, 1), isTeammate: false, isOut: false);
        StatusPageRow many = ScoreboardModule.GetStatusRow(new Player(), (2, 0), isTeammate: false, isOut: false);

        Assert.Equal(("1", "kill", "1", "death"), (one.KillsText, one.KillsLabel, one.DeathsText, one.DeathsLabel));
        Assert.Equal(("2", "kills", "0", "deaths"), (many.KillsText, many.KillsLabel, many.DeathsText, many.DeathsLabel));
    }

    /// <summary>
    /// The scoreboard knows a player by the upper half of the session id.
    /// </summary>
    private static (int Kills, int Deaths) GetScore(ushort player)
    {
        return ScoreboardModule.GetScore((ulong)player << 32);
    }
}
