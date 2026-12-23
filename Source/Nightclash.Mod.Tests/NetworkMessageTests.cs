using Nightclash.Mod.Network;

namespace Nightclash.Mod.Tests;

public class NetworkMessageTests
{
    private static readonly MatchMessage Message = new MatchMessage(Topic: 3, Key: 0x60020001, Value: 0x6003);

    [Fact]
    public void MessageReadInAnotherGameIsTheSame()
    {
        Assert.True(MessageBus.TryDecode(GetBytes(), out MatchMessage read));
        Assert.Equal(Message, read);
    }

    [Fact]
    public void MessageWithTheWrongSizeIsIgnored()
    {
        byte[] bytes = GetBytes();
        byte[] tooLong = [.. bytes, 0];

        Assert.False(MessageBus.TryDecode(bytes.AsSpan(0, bytes.Length - 1), out _));
        Assert.False(MessageBus.TryDecode(tooLong, out _));
        Assert.False(MessageBus.TryDecode([], out _));
    }

    [Theory]
    [InlineData(0)] // the byte that says the message is ours
    [InlineData(1)] // the version
    public void MessageOfAnotherVersionIsIgnored(int changedByte)
    {
        byte[] bytes = GetBytes();
        bytes[changedByte]++;

        Assert.False(MessageBus.TryDecode(bytes, out _));
    }

    private static byte[] GetBytes()
    {
        byte[] bytes = new byte[MessageBus.WireSize];
        MessageBus.Encode(Message, bytes);
        return bytes;
    }
}
