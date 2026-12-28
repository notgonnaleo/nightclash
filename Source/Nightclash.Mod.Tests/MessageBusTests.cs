using Nightclash.GameApi.Models;
using Nightclash.Mod.Network;

namespace Nightclash.Mod.Tests;

/// <summary>
/// The messages between the players' games, with a carrier that only writes down what is sent. This game has Steam id 1. The bus
/// is static, so each test uses a topic of its own.
/// </summary>
public class MessageBusTests
{
    private readonly TestTransport transport = new TestTransport();

    public MessageBusTests()
    {
        MessageBus.transport = transport;
        MessageBus.SetPlayers([]);
        MessageBus.UpdateMatchPlayers([]);
        MessageBus.Pump(); // whatever another test left waiting goes to nobody
    }

    [Fact]
    public void MessageGoesToEveryOtherPlayerOnce()
    {
        const ushort Topic = 100;
        Player local = new Player { Slot = 0, SteamId = 1 };
        Player loading = new Player { Slot = 3, SteamId = 0 };

        MessageBus.SetPlayers([local, GetPlayer(2), GetPlayer(3), GetPlayer(3), loading]);
        MessageBus.Publish(Topic, key: 7, value: 9);
        MessageBus.Pump();

        MatchMessage message = new MatchMessage(Topic, Key: 7, Value: 9);
        Assert.Equal([(2UL, message), (3UL, message)], transport.Sent.Where(sent => sent.Message.Topic == Topic));
    }

    [Fact]
    public void MessageWithNoOtherPlayerIsDropped()
    {
        const ushort Topic = 101;

        MessageBus.Publish(Topic, key: 7, value: 9);
        MessageBus.Pump();
        MessageBus.SetPlayers([GetPlayer(2)]);
        MessageBus.Pump();

        Assert.DoesNotContain(transport.Sent, sent => sent.Message.Topic == Topic);
    }

    [Fact]
    public void MessageIsTakenOnceByItsTopic()
    {
        const ushort Topic = 102, OtherTopic = 103;
        MatchMessage first = new MatchMessage(Topic, Key: 1, Value: 1);
        MatchMessage second = new MatchMessage(Topic, Key: 2, Value: 2);

        transport.Arrive(from: 2, first);
        transport.Arrive(from: 3, second);
        MessageBus.Pump();

        Assert.Empty(MessageBus.Take(OtherTopic));
        Assert.Equal([new ReceivedMessage(2, first), new ReceivedMessage(3, second)], MessageBus.Take(Topic));
        Assert.Empty(MessageBus.Take(Topic));
    }

    [Fact]
    public void HelloIsNotGivenToAFeature()
    {
        transport.Arrive(from: 2, new MatchMessage(MessageBus.Topics.Hello, Key: 0, Value: 0));
        MessageBus.Pump();

        Assert.Empty(MessageBus.Take(MessageBus.Topics.Hello));
    }

    [Fact]
    public void PlayerOfTheMatchWhoIsNotSeenOnlyGetsTheHello()
    {
        const ushort Topic = 105;

        MessageBus.lastHello = 0; // the next hello is due
        MessageBus.SetPlayers([GetPlayer(2)]);
        MessageBus.UpdateMatchPlayers([2, 3]);
        MessageBus.Publish(Topic, key: 7, value: 9);
        MessageBus.Pump();

        Assert.Equal([2UL, 3UL], transport.Sent.Where(sent => sent.Message.Topic == MessageBus.Topics.Hello).Select(sent => sent.To));
        Assert.Equal([2UL], transport.Sent.Where(sent => sent.Message.Topic == Topic).Select(sent => sent.To));
    }

    [Fact]
    public void HelloDuringAMapLoadTellsWhenThePlayerWasHeard()
    {
        const ulong Player = 50;
        long before = Environment.TickCount64;

        MessageBus.UpdateMatchPlayers([Player]); // the player list is empty: this game is loading
        Assert.Null(MessageBus.GetLastHeardMs(Player));
        transport.Arrive(from: Player, new MatchMessage(MessageBus.Topics.Hello, Key: 0, Value: 0));
        MessageBus.Pump();

        Assert.InRange(MessageBus.GetLastHeardMs(Player) ?? 0, before, Environment.TickCount64);
    }

    [Fact]
    public void OldestMessagesGoWhenNobodyTakesThem()
    {
        const ushort Topic = 104;

        for (uint number = 1; number <= 257; number++)
        {
            transport.Arrive(from: 2, new MatchMessage(Topic, Key: number, Value: 0));
        }
        MessageBus.Pump();

        List<ReceivedMessage> taken = MessageBus.Take(Topic);
        Assert.Equal(256, taken.Count);
        Assert.Equal(2u, taken[0].Message.Key);
    }

    private static Player GetPlayer(ulong steamId)
    {
        return new Player { Slot = 1, SteamId = steamId };
    }

    private sealed class TestTransport : IMatchTransport
    {
        private readonly List<(ulong From, byte[] Data)> waiting = [];

        public List<(ulong To, MatchMessage Message)> Sent { get; } = [];

        public ulong LocalSteamId => 1;

        public void Arrive(ulong from, MatchMessage message)
        {
            byte[] bytes = new byte[MessageBus.WireSize];
            MessageBus.Encode(message, bytes);
            waiting.Add((from, bytes));
        }

        public bool Send(ulong recipientSteamId, ReadOnlySpan<byte> data, out string error)
        {
            error = "";
            Assert.True(MessageBus.TryDecode(data, out MatchMessage message));
            Sent.Add((recipientSteamId, message));
            return true;
        }

        public void Receive(List<(ulong From, byte[] Data)> received)
        {
            received.AddRange(waiting);
            waiting.Clear();
        }
    }
}
