using Nightclash.Mod.Modules;

namespace Nightclash.Mod.Tests;

public class KillFeedTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    public void DeathSoonAfterARivalsHitIsAKill(double secondsSinceRivalHit)
    {
        Assert.Equal(KillFeedModule.KillEventType.Killed, KillFeedModule.GetDeathType(secondsSinceRivalHit));
        Assert.Equal("Sam killed Leo", KillFeedModule.GetLine(KillFeedModule.KillEventType.Killed, victim: "Leo", killer: "Sam"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(30.1)]
    public void DeathWithoutARecentRivalHitHasNoLine(double? secondsSinceRivalHit)
    {
        Assert.Equal(KillFeedModule.KillEventType.Died, KillFeedModule.GetDeathType(secondsSinceRivalHit));
        Assert.Null(KillFeedModule.GetLine(KillFeedModule.KillEventType.Died, victim: "Leo", killer: null));
    }

    [Theory]
    [InlineData(2.0, true)]
    [InlineData(2.1, false)]
    [InlineData(null, false)] // no rival hit in this match
    public void DownIsOnTheFeedOnlyRightAfterARivalsHit(double? secondsSinceRivalHit, bool isByRival)
    {
        Assert.Equal(isByRival, KillFeedModule.IsDownedByRival(secondsSinceRivalHit));
    }

    [Fact]
    public void CharacterNameNeverAddsMarkup()
    {
        Assert.Equal("Leo", KillFeedModule.GetPlainName("Leo"));
        Assert.Equal("b Leo", KillFeedModule.GetPlainName("<b>Leo\n"));
        Assert.Equal("", KillFeedModule.GetPlainName("<>"));
    }

    [Fact]
    public void EachEventHasItsLine()
    {
        Assert.Equal("Sam downed Leo", KillFeedModule.GetLine(KillFeedModule.KillEventType.Downed, victim: "Leo", killer: "Sam"));
        Assert.Equal("Leo is down", KillFeedModule.GetLine(KillFeedModule.KillEventType.Downed, victim: "Leo", killer: null));
        Assert.Equal("Leo was killed", KillFeedModule.GetLine(KillFeedModule.KillEventType.Killed, victim: "Leo", killer: null));
        Assert.Equal("Leo was consumed by the tide", KillFeedModule.GetLine(KillFeedModule.KillEventType.Tide, victim: "Leo", killer: null));
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(16384u)] // the number of the event starts again at 0 here
    public void KillReadInAnotherGameIsTheSame(uint sequence)
    {
        foreach (KillFeedModule.KillEventType type in Enum.GetValues<KillFeedModule.KillEventType>())
        {
            KillFeedModule.KillEvent kill = new KillFeedModule.KillEvent(type, Victim: 0x6002, Killer: 0x6003);
            KillFeedModule.KillEvent unknownKiller = new KillFeedModule.KillEvent(type, Victim: 0x6002, Killer: null);

            Assert.Equal(kill, SendAndRead(kill, sequence));
            Assert.Equal(unknownKiller, SendAndRead(unknownKiller, sequence));
        }
    }

    [Fact]
    public void TwoDownsOfTheSamePlayerAreTwoMessages()
    {
        KillFeedModule.KillEvent down = new KillFeedModule.KillEvent(KillFeedModule.KillEventType.Downed, Victim: 0x6002, Killer: 0x6003);

        Assert.NotEqual(KillFeedModule.Encode(down, 1).Key, KillFeedModule.Encode(down, 2).Key);
    }

    private static KillFeedModule.KillEvent SendAndRead(KillFeedModule.KillEvent kill, uint sequence)
    {
        (uint key, uint value) = KillFeedModule.Encode(kill, sequence);
        return KillFeedModule.Decode(key, value);
    }
}
