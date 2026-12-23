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

    /// <summary>
    /// The scoreboard knows a player by the upper half of the session id.
    /// </summary>
    private static (int Kills, int Deaths) GetScore(ushort player)
    {
        return ScoreboardModule.GetScore((ulong)player << 32);
    }
}
