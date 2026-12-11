using System.Buffers.Binary;
using System.Diagnostics;
using Nightclash.Mod.Models;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Network;

/// <summary>
/// A message between the mods: what it is about (Topic) and two numbers whose meaning the topic defines.
/// </summary>
public readonly record struct MatchMessage(ushort Topic, uint Key, uint Value);

/// <summary>
/// A message that arrived, with who sent it.
/// </summary>
public readonly record struct ReceivedMessage(ulong From, MatchMessage Message);

/// <summary>
/// The only part of the networking a feature touches (NETWORKING.md §4). A feature publishes a message to every other player
/// of the match, and on its own update takes what arrived for its topic:
///
///   MessageBus.Publish(MessageBus.Topics.KillFeed, key, value);          // the sender's game
///   foreach (ReceivedMessage m in MessageBus.Take(MessageBus.Topics.KillFeed)) { ... }   // every other game
///
/// The publisher does not receive its own message: it applies it itself. Who the other players are comes from the player list
/// (their Steam ids), so there is nothing to set up. Runs on the mod thread (Update, Publish, Take and the console), no locks.
///
/// On the wire a message is 12 bytes: 'N', version 1, topic (u16), key (u32), value (u32), little-endian.
/// </summary>
public static class MessageBus
{
    /// <summary>
    /// Topic numbers. One owner per number; write down what key and value mean.
    /// </summary>
    public static class Topics
    {
        /// <summary>"I am here": sent to every player every HelloSeconds. Steam only accepts messages from a player we sent to.</summary>
        public const ushort Hello = 0;

        /// <summary>A line of the killfeed, from the victim's game (key and value: the killfeed's encoding).</summary>
        public const ushort KillFeed = 6;

        /// <summary>Console `net_test`: key 1, value = the number typed.</summary>
        public const ushort Test = 0xF000;
    }

    const byte Magic = (byte)'N';
    const byte Version = 1;
    const int WireSize = 12;
    const double HelloSeconds = 3;
    /// <summary>Messages kept per topic until a feature takes them (the oldest go first).</summary>
    const int QueueLimit = 256;

    static IMatchTransport? transport;
    static bool openFailed;
    static readonly List<ulong> peers = [];
    static readonly HashSet<ulong> heard = [];
    static readonly Dictionary<ushort, Queue<ReceivedMessage>> inbox = [];
    static readonly List<(ulong From, byte[] Data)> incoming = [];
    static long lastHello;
    static int sent, received, failed, undecodable;
    static string lastError = "";

    /// <summary>
    /// Every tick: opens the carrier once Steam knows who we are, keeps the list of other players, says hello, and sorts what
    /// arrived by topic.
    /// </summary>
    public static void Update(List<Player> players)
    {
        if (transport is null)
        {
            if (openFailed)
                return;
            ulong localSteamId = SteamService.GetLocalInstanceSteamId();
            if (localSteamId == 0)
                return;
            transport = SteamTransport.Open(localSteamId);
            if (transport is null)
            {
                openFailed = true;
                return;
            }
            Log.Info($"[NET] open: Steam peer-to-peer messages, local Steam id {localSteamId}, channel 0x{SteamTransport.Channel:X}");
        }

        UpdatePeers(players);
        SayHello();
        ReceiveAll();
    }

    /// <summary>
    /// Sends a message to every other player of the match. False when it reached none of them (no player, or every send failed).
    /// </summary>
    public static bool Publish(ushort topic, uint key, uint value)
    {
        if (transport is null || peers.Count == 0)
            return false;
        Span<byte> wire = stackalloc byte[WireSize];
        Encode(new MatchMessage(topic, key, value), wire);
        int reached = 0;
        foreach (ulong peer in peers)
            if (SendTo(peer, wire))
                reached++;
        return reached > 0;
    }

    /// <summary>
    /// Takes (and forgets) everything that arrived for a topic, oldest first.
    /// </summary>
    public static List<ReceivedMessage> Take(ushort topic)
    {
        if (!inbox.TryGetValue(topic, out Queue<ReceivedMessage>? queue) || queue.Count == 0)
            return [];
        List<ReceivedMessage> taken = [.. queue];
        queue.Clear();
        return taken;
    }

    /// <summary>
    /// Console `net`: the state in a few lines.
    /// </summary>
    public static string Describe() =>
        transport is null
            ? (openFailed ? "net: Steam networking unavailable (see the log)" : "net: not open yet (Steam id unknown)")
            : $"net: local {transport.LocalSteamId}, players [{string.Join(", ", peers.Select(p => heard.Contains(p) ? $"{p} (heard)" : $"{p} (silent)"))}]\n" +
              $"sent {sent}, received {received}, failed sends {failed}, undecodable {undecodable}{(lastError.Length > 0 ? $", last error {lastError}" : "")}";

    static void UpdatePeers(List<Player> players)
    {
        ulong local = transport!.LocalSteamId;
        peers.Clear();
        foreach (Player player in players)
            if (!player.IsLocalPlayer && player.SteamId != 0 && player.SteamId != local && !peers.Contains(player.SteamId))
                peers.Add(player.SteamId);
    }

    static void SayHello()
    {
        if (peers.Count == 0 || Stopwatch.GetElapsedTime(lastHello).TotalSeconds < HelloSeconds)
            return;
        lastHello = Stopwatch.GetTimestamp();
        Span<byte> wire = stackalloc byte[WireSize];
        Encode(new MatchMessage(Topics.Hello, 0, 0), wire);
        foreach (ulong peer in peers)
            SendTo(peer, wire);
    }

    static bool SendTo(ulong peer, ReadOnlySpan<byte> wire)
    {
        if (transport!.Send(peer, wire, out string error))
        {
            sent++;
            return true;
        }
        failed++;
        if (error != lastError)
            Log.Error($"[NET] send to {peer} failed: {error}");
        lastError = error;
        return false;
    }

    static void ReceiveAll()
    {
        incoming.Clear();
        transport!.Receive(incoming);
        foreach ((ulong from, byte[] data) in incoming)
        {
            if (!TryDecode(data, out MatchMessage message))
            {
                undecodable++;
                continue;
            }
            received++;
            if (heard.Add(from))
                Log.Info($"[NET] hearing {from}");
            if (message.Topic == Topics.Hello)
                continue;
            if (message.Topic == Topics.Test)
                Log.Info($"[NET] test message from {from}: key {message.Key}, value {message.Value}");

            if (!inbox.TryGetValue(message.Topic, out Queue<ReceivedMessage>? queue))
                inbox[message.Topic] = queue = new Queue<ReceivedMessage>();
            if (queue.Count >= QueueLimit)
                queue.Dequeue();
            queue.Enqueue(new ReceivedMessage(from, message));
        }
    }

    static void Encode(MatchMessage message, Span<byte> wire)
    {
        wire[0] = Magic;
        wire[1] = Version;
        BinaryPrimitives.WriteUInt16LittleEndian(wire[2..], message.Topic);
        BinaryPrimitives.WriteUInt32LittleEndian(wire[4..], message.Key);
        BinaryPrimitives.WriteUInt32LittleEndian(wire[8..], message.Value);
    }

    static bool TryDecode(ReadOnlySpan<byte> wire, out MatchMessage message)
    {
        message = default;
        if (wire.Length != WireSize || wire[0] != Magic || wire[1] != Version)
            return false;
        message = new MatchMessage(
            BinaryPrimitives.ReadUInt16LittleEndian(wire[2..]),
            BinaryPrimitives.ReadUInt32LittleEndian(wire[4..]),
            BinaryPrimitives.ReadUInt32LittleEndian(wire[8..]));
        return true;
    }
}
