using Nightclash.GameApi.Models;
using Nightclash.Mod.Console;

namespace Nightclash.Mod.Tests;

/// <summary>
/// The values typed in the developer console.
/// </summary>
public class ConsoleValueTests
{
    [Fact]
    public void ClockTimeIsReadWithAndWithoutSeconds()
    {
        Assert.True(GameCommands.TryParseClockTime("11:50", out ClockTime time));
        Assert.Equal(new ClockTime { Hour = 11, Minute = 50, Second = 0 }, time);

        Assert.True(GameCommands.TryParseClockTime("23:59:58", out time));
        Assert.Equal(new ClockTime { Hour = 23, Minute = 59, Second = 58 }, time);
    }

    [Theory]
    [InlineData("11")]
    [InlineData("24:00")]
    [InlineData("11:60")]
    [InlineData("11:50:60")]
    [InlineData("-1:30")]
    [InlineData("noon")]
    [InlineData("1:2:3:4")]
    public void ClockTimeThatDoesNotExistIsRefused(string text)
    {
        Assert.False(GameCommands.TryParseClockTime(text, out _));
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("420", 420)]
    [InlineData("-5", -1)]
    [InlineData("soon", -1)]
    public void SecondsAreANumberOfZeroOrMore(string text, int seconds)
    {
        Assert.Equal(seconds, MatchCommands.ReadSeconds(text));
    }
}
