using Nightclash.GameApi.Models;
using Nightclash.Mod.Modules;

namespace Nightclash.Mod.Tests;

/// <summary>
/// How long Day 1 takes and how the last circle closes, with the times a match uses.
/// </summary>
public class BattleRoyaleClockTests
{
    [Fact]
    public void DayOneReachesItsEndInSevenMinutes()
    {
        const int SecondsOfTheClock = 4 * 3600 + 50 * 60; // 07:00 to 11:50

        Assert.Equal(7 * 60, BattleRoyaleModule.Day1Seconds);
        float speed = BattleRoyaleModule.GetDayOneClockSpeed(BattleRoyaleModule.Day1Seconds);

        Assert.Equal(SecondsOfTheClock, speed * 7 * 60, tolerance: 1f);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(119)]
    public void DeathmatchCircleKeepsItsSizeForTwoMinutes(double seconds)
    {
        Assert.Equal(80f, GetRadius(startRadius: 80f, seconds));
    }

    [Theory]
    [InlineData(150, 40f)]
    [InlineData(180, 0f)]
    [InlineData(500, 0f)]
    public void DeathmatchCircleClosesInOneMinute(double seconds, float radius)
    {
        Assert.Equal(radius, GetRadius(startRadius: 80f, seconds));
    }

    [Fact]
    public void DeathmatchCircleWithNoClosingTimeClosesAtOnce()
    {
        Assert.Equal(0f, BattleRoyaleModule.GetDeathmatchRadius(80f, elapsedSeconds: 120, holdSeconds: 120, closeSeconds: 0));
    }

    [Fact]
    public void DeathmatchStartsAtTheEndOfNightTwo()
    {
        ClockTime endOfTheNight = GetTime(23, 59, 59);

        Assert.True(BattleRoyaleModule.IsDeathmatchStart(dayTwoMorningSeen: true, endOfTheNight, circleRadius: 80));
        Assert.False(BattleRoyaleModule.IsDeathmatchStart(dayTwoMorningSeen: false, endOfTheNight, circleRadius: 80)); // still night 1
        Assert.False(BattleRoyaleModule.IsDeathmatchStart(dayTwoMorningSeen: true, GetTime(23, 59, 58), circleRadius: 80));
        Assert.False(BattleRoyaleModule.IsDeathmatchStart(dayTwoMorningSeen: true, endOfTheNight, circleRadius: 0)); // no circle yet
    }

    [Fact]
    public void HostEndsDayOneAtTenToTwelve()
    {
        Assert.True(BattleRoyaleModule.EndsDayOne(SessionRole.Host, GetTime(11, 50)));
        Assert.True(BattleRoyaleModule.EndsDayOne(SessionRole.None, GetTime(11, 50))); // a player alone
        Assert.False(BattleRoyaleModule.EndsDayOne(SessionRole.Client, GetTime(11, 50)));
        Assert.False(BattleRoyaleModule.EndsDayOne(SessionRole.Host, GetTime(11, 49, 59)));
    }

    [Theory]
    [InlineData(7, 0, true)]
    [InlineData(10, 0, false)] // still the clock of Day 1
    [InlineData(12, 19, false)]
    [InlineData(12, 20, true)]
    public void DayTwoClockWaitsForTheMorning(int hour, int minute, bool isDayTwo)
    {
        Assert.Equal(isDayTwo, BattleRoyaleModule.IsDayTwoClock(GetTime(hour, minute)));
    }

    [Fact]
    public void DayTwoTakesTheChosenTime()
    {
        const int SecondsOfTheClock = 16 * 3600 + 59 * 60 + 59; // 07:00 to 23:59:59

        float? speed = BattleRoyaleModule.GetDayTwoClockSpeed(daySeconds: 600, wasSlowed: true, vanillaSpeed: 72.9f);

        Assert.NotNull(speed);
        Assert.Equal(SecondsOfTheClock, speed.Value * 600, tolerance: 1f);
    }

    [Fact]
    public void DayTwoWithoutAChosenTimeHasTheGamesSpeed()
    {
        Assert.Equal(70f, BattleRoyaleModule.GetDayTwoClockSpeed(daySeconds: 0, wasSlowed: true, vanillaSpeed: 70f));
        Assert.Equal(72.9f, BattleRoyaleModule.GetDayTwoClockSpeed(daySeconds: 0, wasSlowed: true, vanillaSpeed: null));
        Assert.Null(BattleRoyaleModule.GetDayTwoClockSpeed(daySeconds: 0, wasSlowed: false, vanillaSpeed: 70f)); // nobody changed it
    }

    private static ClockTime GetTime(int hour, int minute, int second = 0)
    {
        return new ClockTime { Hour = hour, Minute = minute, Second = second };
    }

    private static float GetRadius(float startRadius, double seconds)
    {
        return BattleRoyaleModule.GetDeathmatchRadius(
            startRadius, seconds, BattleRoyaleModule.DeathmatchHoldSeconds, BattleRoyaleModule.DeathmatchCloseSeconds);
    }
}
