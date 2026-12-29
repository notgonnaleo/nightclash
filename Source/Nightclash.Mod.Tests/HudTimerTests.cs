using Nightclash.Mod.Modules;

namespace Nightclash.Mod.Tests;

/// <summary>
/// The match clock on the combat screen.
/// </summary>
public class HudTimerTests
{
    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(7, "0:07")]
    [InlineData(107, "1:47")]
    [InlineData(180, "3:00")]
    [InlineData(761, "12:41")]
    public void Time_is_minutes_and_seconds(long seconds, string expected)
    {
        Assert.Equal(expected, HudTimerModule.GetTimeText(seconds));
    }

    [Theory]
    [InlineData(0, 120)]
    [InlineData(28.5, 92)]
    [InlineData(119.5, 1)]
    [InlineData(120, 60)] // the circle starts to close
    [InlineData(150, 30)]
    [InlineData(180, 0)]
    [InlineData(300, 0)]
    public void Deathmatch_counts_to_the_circle_then_to_its_end(double elapsed, long expected)
    {
        Assert.Equal(expected, BattleRoyaleModule.GetDeathmatchSecondsLeft(elapsed, 120, 60));
    }
}
