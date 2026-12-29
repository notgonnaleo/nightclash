using System.Numerics;
using Nightclash.GameApi.Models;
using Nightclash.Mod.Modules;

namespace Nightclash.Mod.Tests;

/// <summary>
/// The hawk that brings a dead player back in a Battle Royale: where it goes and where it lets go. The circle closes at (100, 0).
/// </summary>
public class HawkRespawnTests
{
    [Theory]
    [InlineData(299f, true, true)]
    [InlineData(300f, true, false)]
    [InlineData(300f, false, true)] // the sea is past that point
    public void HawkStopsWhereTheCircleClosesWhenItIsSmallOrTheLandEnds(float endRadius, bool landAhead, bool isCutShort)
    {
        Assert.Equal(isCutShort, BattleRoyaleRespawnModule.IsRideCutShort(GetCircle(endRadius), landAhead));
    }

    [Fact]
    public void WithoutACircleTheHawkFliesTheWholeRide()
    {
        Assert.False(BattleRoyaleRespawnModule.IsRideCutShort(circle: null, landAhead: false));
        Assert.False(BattleRoyaleRespawnModule.IsInsideLastCircle(Vector3.Zero, circle: null));
    }

    [Fact]
    public void PlayerAlreadyInTheSmallCircleIsDroppedThere()
    {
        Assert.True(BattleRoyaleRespawnModule.IsInsideLastCircle(new Vector3(250, 80, 0), GetCircle(endRadius: 150)));
        Assert.False(BattleRoyaleRespawnModule.IsInsideLastCircle(new Vector3(251, 80, 0), GetCircle(endRadius: 150)));
        Assert.False(BattleRoyaleRespawnModule.IsInsideLastCircle(new Vector3(100, 80, 0), GetCircle(endRadius: 300)));
    }

    [Theory]
    [InlineData(0f, -10f, 0f)]
    [InlineData(-10f, 0f, 90f)]
    [InlineData(10f, 0f, -90f)]
    public void HawkFacesWhereItGoes(float toX, float toZ, float yaw)
    {
        Assert.Equal(yaw, BattleRoyaleRespawnModule.YawToward(Vector3.Zero, new Vector2(toX, toZ)), tolerance: 0.01f);
    }

    private static TideCircle GetCircle(float endRadius)
    {
        return new TideCircle { Centre = Vector2.Zero, Radius = 1000, EndCentre = new Vector2(100, 0), EndRadius = endRadius };
    }
}
