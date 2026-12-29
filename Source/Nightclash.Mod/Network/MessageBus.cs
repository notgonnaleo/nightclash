using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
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
/// (their Steam ids, SetPlayers), so there is nothing to set up.
///
/// The hello also goes to the players of the match this game does not see (UpdateMatchPlayers): the player list is empty during a
/// map load, and the others must still hear that this game is there (GetLastHeardMs).
///
/// Threads: two mailboxes between the features and the network thread (NetworkThread), so a feature never waits for Steam.
/// Publish, Take, SetPlayers and Describe are safe from any thread; Pump runs on the network thread only, and only it talks
/// to Steam (open, send, receive).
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
        /// <summary>
        /// "I am here": sent every HelloSeconds to every player seen and to every player of the match, also during a map load.
        /// Steam only accepts messages from a player we sent to.
        /// </summary>
        public const ushort Hello = 0;

        /// <summary>A line of the killfeed, from the victim's game (key and value: the killfeed's encoding).</summary>
        public const ushort KillFeed = 6;

        /// <summary>
        /// Battle Royale: the sender is defeated, or a bot their game plays (BattleRoyaleEndModule.GetDefeatMessage: who, and when they died).
        /// </summary>
        public const ushort Defeat = 8;

        /// <summary>
        /// Arena: the sender's player is ready for a round (ArenaStartModule). Key: which round start of the match (1 = the first). Value: 0.
        /// </summary>
        public const ushort ArenaReady = 9;

        /// <summary>
        /// A character the sender's game made for a bot it plays, for the other games to make the same one (BotAnnouncement).
        /// </summary>
        public const ushort Bots = 10;

        /// <summary>
        /// Battle Royale: where a bot is that the sender's game plays (BotPosition).
        /// </summary>
        public const ushort BotPositions = 11;

        /// <summary>
        /// Where the game that plays a bot created its character (BotPosition).
        /// </summary>
        public const ushort BotBirthplaces = 12;

        /// <summary>Console `net_test`: key 1, value = the number typed.</summary>
        public const ushort Test = 0xF000;
    }

    const byte Magic = (byte)'N';
    const byte Version = 1;
    internal const int WireSize = 12;
    const double HelloSeconds = 3;
    /// <summary>Messages kept per topic until a feature takes them (the oldest go first).</summary>
    const int QueueLimit = 256;
    /// <summary>Messages published and not sent yet; more means the network thread is not running.</summary>
    const int OutboxLimit = 256;

    // Mailboxes (any thread).
    static readonly ConcurrentQueue<MatchMessage> outbox = new();
    static readonly object inboxLock = new();
    static readonly Dictionary<ushort, Queue<ReceivedMessage>> inbox = [];
    static volatile ulong[] playerSteamIds = [];
    private static volatile ulong[] matchSteamIds = [];
    /// <summary>When something last arrived from each player (Environment.TickCount64). Written by the network thread only.</summary>
    private static readonly ConcurrentDictionary<ulong, long> lastHeardMs = new();
    static volatile string status = "net: not started";

    // Network thread only.
    internal static IMatchTransport? transport;
    static bool openFailed;
    static readonly List<ulong> peers = [];
    private static readonly List<ulong> helloPeers = []; // the peers and the match's players
    static readonly List<(ulong From, byte[] Data)> incoming = [];
    internal static long lastHello;
    static int sent, received, failed, undecodable, unsent;
    static string lastError = "";

    /// <summary>
    /// Mod thread, every tick: the Steam ids of the other players, for the network thread.
    /// </summary>
    public static void SetPlayers(List<Player> players)
    {
        var ids = new List<ulong>();
        foreach (Player player in players)
            if (!player.IsLocalPlayer && player.SteamId != 0 && !ids.Contains(player.SteamId))
                ids.Add(player.SteamId);
        playerSteamIds = [.. ids];
    }

    /// <summary>
    /// Mod thread, every tick: the Steam ids of the match's other players, seen or not; empty outside a match.
    /// </summary>
    public static void UpdateMatchPlayers(ulong[] steamIds)
    {
        matchSteamIds = steamIds;
    }

    /// <summary>
    /// Any thread: when something last arrived from this player (Environment.TickCount64), null when nothing ever did.
    /// </summary>
    public static long? GetLastHeardMs(ulong steamId)
    {
        return lastHeardMs.TryGetValue(steamId, out long heardMs) ? heardMs : null;
    }

    /// <summary>
    /// Any thread: queues a message for every other player of the match; the network thread sends it within ~50 ms.
    /// False when it was not queued (the network thread is not keeping up). With no other player it is dropped there.
    /// </summary>
    public static bool Publish(ushort topic, uint key, uint value)
    {
        if (outbox.Count >= OutboxLimit)
            return false;
        outbox.Enqueue(new MatchMessage(topic, key, value));
        return true;
    }

    /// <summary>
    /// Any thread: takes (and forgets) everything that arrived for a topic, oldest first.
    /// </summary>
    public static List<ReceivedMessage> Take(ushort topic)
    {
        lock (inboxLock)
        {
            if (!inbox.TryGetValue(topic, out Queue<ReceivedMessage>? queue) || queue.Count == 0)
                return [];
            List<ReceivedMessage> taken = [.. queue];
            queue.Clear();
            return taken;
        }
    }

    /// <summary>
    /// Console `net`: the state in a few lines, as the network thread last wrote it.
    /// </summary>
    public static string Describe() => status;

    /// <summary>
    /// NETWORK THREAD, every pass: opens the carrier once Steam knows who we are, takes the player list, sends what was
    /// published, says hello, and sorts what arrived by topic.
    /// </summary>
    public static void Pump()
    {
        if (transport is null)
        {
            if (openFailed)
                return;
            ulong localSteamId = SteamService.GetLocalInstanceSteamId();
            if (localSteamId == 0)
            {
                status = "net: not open yet (Steam id unknown)";
                return;
            }
            transport = SteamTransport.Open(localSteamId);
            if (transport is null)
            {
                openFailed = true;
                status = "net: Steam networking unavailable (see the log)";
                return;
            }
            Log.Info($"[NET] open on the network thread: Steam peer-to-peer messages, local Steam id {localSteamId}, channel 0x{SteamTransport.Channel:X}");
        }

        UpdatePeers();
        SendPublished();
        SayHello();
        ReceiveAll();
        status = $"net: local {transport.LocalSteamId}, players [{string.Join(", ", helloPeers.Select(p => lastHeardMs.ContainsKey(p) ? $"{p} (heard)" : $"{p} (silent)"))}]\n" +
                 $"sent {sent}, received {received}, failed sends {failed}, unsent (no player) {unsent}, undecodable {undecodable}" +
                 (lastError.Length > 0 ? $", last error {lastError}" : "");
    }

    static void UpdatePeers()
    {
        ulong local = transport!.LocalSteamId;
        peers.Clear();
        foreach (ulong id in playerSteamIds)
            if (id != local)
                peers.Add(id);

        helloPeers.Clear();
        helloPeers.AddRange(peers);
        foreach (ulong id in matchSteamIds)
        {
            if (id != 0 && id != local && !helloPeers.Contains(id))
            {
                helloPeers.Add(id);
            }
        }
    }

    static void SendPublished()
    {
        Span<byte> wire = stackalloc byte[WireSize];
        while (outbox.TryDequeue(out MatchMessage message))
        {
            if (peers.Count == 0)
            {
                unsent++;
                Log.Info($"[NET] topic {message.Topic} key {message.Key} not sent: no other player");
                continue;
            }
            Encode(message, wire);
            foreach (ulong peer in peers)
                SendTo(peer, wire);
        }
    }

    static void SayHello()
    {
        if (helloPeers.Count == 0 || Stopwatch.GetElapsedTime(lastHello).TotalSeconds < HelloSeconds)
            return;
        lastHello = Stopwatch.GetTimestamp();
        Span<byte> wire = stackalloc byte[WireSize];
        Encode(new MatchMessage(Topics.Hello, 0, 0), wire);
        foreach (ulong peer in helloPeers)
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
            if (!lastHeardMs.ContainsKey(from))
            {
                Log.Info($"[NET] hearing {from}");
            }
            lastHeardMs[from] = Environment.TickCount64;
            if (message.Topic == Topics.Hello)
                continue;
            if (message.Topic == Topics.Test)
                Log.Info($"[NET] test message from {from}: key {message.Key}, value {message.Value}");

            lock (inboxLock)
            {
                if (!inbox.TryGetValue(message.Topic, out Queue<ReceivedMessage>? queue))
                    inbox[message.Topic] = queue = new Queue<ReceivedMessage>();
                if (queue.Count >= QueueLimit)
                    queue.Dequeue();
                queue.Enqueue(new ReceivedMessage(from, message));
            }
        }
    }

    internal static void Encode(MatchMessage message, Span<byte> wire)
    {
        wire[0] = Magic;
        wire[1] = Version;
        BinaryPrimitives.WriteUInt16LittleEndian(wire[2..], message.Topic);
        BinaryPrimitives.WriteUInt32LittleEndian(wire[4..], message.Key);
        BinaryPrimitives.WriteUInt32LittleEndian(wire[8..], message.Value);
    }

    internal static bool TryDecode(ReadOnlySpan<byte> wire, out MatchMessage message)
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
