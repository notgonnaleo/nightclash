using Nightclash.Mod.Services;

namespace Nightclash.Mod.Tests;

/// <summary>
/// The time every player shares, whatever the clock of their PC says.
/// </summary>
public class SteamClockTests
{
    // 2026-12-23 13:12:39 UTC, as Steam tells it: whole seconds.
    private const uint SteamSeconds = 1_798_031_559;

    [Fact]
    public void TimeIsSteamsNotThePcs()
    {
        // Two PCs, one started long before the other: both get the same time.
        long first = SteamClockService.GetOffset(offset: 0, SteamSeconds, tickMs: 5_000);
        long second = SteamClockService.GetOffset(offset: 0, SteamSeconds, tickMs: 900_000);

        Assert.Equal(SteamSeconds * 1000L, first + 5_000);
        Assert.Equal(SteamSeconds * 1000L, second + 900_000);
    }

    [Fact]
    public void TimeBecomesExactWhenASecondBegins()
    {
        // The first look is 700 ms late in Steam's second; 300 ms later the next second begins.
        long offset = SteamClockService.GetOffset(offset: 0, SteamSeconds, tickMs: 10_700);
        offset = SteamClockService.GetOffset(offset, SteamSeconds + 1, tickMs: 11_000);

        Assert.Equal((SteamSeconds + 1) * 1000L, offset + 11_000);
    }

    [Fact]
    public void TimeDoesNotGoBackInsideASecond()
    {
        long offset = SteamClockService.GetOffset(offset: 0, SteamSeconds, tickMs: 10_000);

        Assert.Equal(offset, SteamClockService.GetOffset(offset, SteamSeconds, tickMs: 10_100));
        Assert.Equal(offset, SteamClockService.GetOffset(offset, SteamSeconds, tickMs: 10_999));
    }

    [Fact]
    public void TimeFollowsSteamWhenItCorrectsItsClock()
    {
        long offset = SteamClockService.GetOffset(offset: 0, SteamSeconds, tickMs: 10_000);

        long back = SteamClockService.GetOffset(offset, SteamSeconds - 30, tickMs: 10_000);
        Assert.Equal((SteamSeconds - 30) * 1000L, back + 10_000);

        long ahead = SteamClockService.GetOffset(offset, SteamSeconds + 30, tickMs: 10_000);
        Assert.Equal((SteamSeconds + 30) * 1000L, ahead + 10_000);
    }

    [Fact]
    public void WithoutSteamTheLastTimeKnownStays()
    {
        Assert.Equal(0, SteamClockService.GetOffset(offset: 0, steamSeconds: 0, tickMs: 10_000));
        Assert.Equal(123, SteamClockService.GetOffset(offset: 123, steamSeconds: 0, tickMs: 10_000));
    }

    [Theory]
    [InlineData(-46, "this PC's clock is 46 s behind Steam's")]
    [InlineData(5, "this PC's clock is 5 s ahead of Steam's")]
    [InlineData(-2, "this PC's clock is 2 s behind Steam's")]
    [InlineData(1, "this PC's clock is right")] // Steam only tells whole seconds
    [InlineData(0, "this PC's clock is right")]
    public void LogSaysHowWrongThePcsClockIs(long secondsAhead, string text)
    {
        Assert.Equal(text, SteamClockService.GetClockText(secondsAhead));
    }
}
