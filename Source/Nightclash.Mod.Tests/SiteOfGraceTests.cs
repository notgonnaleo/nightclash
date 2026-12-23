using System.Diagnostics;
using System.Numerics;
using Nightclash.GameApi.Models;
using Nightclash.Mod.Modules;

namespace Nightclash.Mod.Tests;

/// <summary>
/// The Sites of Grace are off during a fight between players. Times are the clock's ticks, as Stopwatch gives them.
/// </summary>
public class SiteOfGraceTests
{
    [Fact]
    public void GracesAreOffForFifteenSecondsAfterARivalsHit()
    {
        long hitAt = GetTime(seconds: 100);

        Assert.True(BattleRoyaleCombatModule.IsInFight(hitAt, GetTime(seconds: 100)));
        Assert.True(BattleRoyaleCombatModule.IsInFight(hitAt, GetTime(seconds: 114)));
        Assert.False(BattleRoyaleCombatModule.IsInFight(hitAt, GetTime(seconds: 115)));
        Assert.False(BattleRoyaleCombatModule.IsInFight(lastFightSign: null, GetTime(seconds: 100)));
    }

    [Fact]
    public void FightIsOverWhenNoLivingRivalIsNear()
    {
        long noRivalSince = GetTime(seconds: 100);

        Assert.False(BattleRoyaleCombatModule.IsFightOver(noRivalSince, GetTime(seconds: 101)));
        Assert.True(BattleRoyaleCombatModule.IsFightOver(noRivalSince, GetTime(seconds: 102)));
        Assert.False(BattleRoyaleCombatModule.IsFightOver(noRivalNearSince: null, GetTime(seconds: 102)));
    }

    [Theory]
    [InlineData(100, 500, true)]
    [InlineData(101, 500, false)]
    [InlineData(10, 0, false)]
    public void OnlyALivingRivalWithinAHundredMetersIsNear(float meters, uint healthPoints, bool isNear)
    {
        Player local = new Player { HealthPoints = 500 };
        Player rival = new Player { HealthPoints = healthPoints, Position = new Vector3(meters, 0, 0) };

        Assert.Equal(isNear, BattleRoyaleCombatModule.IsLivingRivalNear(local, [rival]));
    }

    private static long GetTime(int seconds)
    {
        return seconds * Stopwatch.Frequency;
    }
}
