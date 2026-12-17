using System.Numerics;
using Nightclash.GameApi.Models;
using Nightclash.Mod.Models;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Nightclash.Mod.Network;

// One stream per custom match. Only the host produces commands. A new character
// life must be bound locally before a packet for it can reach the controller.
internal sealed class BotInputs(ulong room, int round, ulong host, ulong local, RoomTeams roster)
{
    const int Size = 53;
    const int Limit = 16;
    const int TimeoutMs = 250;
    const PlayerButtons Known = PlayerButtons.Attack | PlayerButtons.Guard | PlayerButtons.Dodge |
        PlayerButtons.Sprint | PlayerButtons.Heal | PlayerButtons.Interact | PlayerButtons.Skill | PlayerButtons.WeaponArt | PlayerButtons.Dismount;

    sealed class Stream(uint life)
    {
        internal readonly uint Life = life;
        internal bool Active = true;
        internal long LastTick = -1, LastArrival;
        internal PlayerButtons Delivered;
        internal readonly List<(PlayerCommand Command, long Arrival)> Pending = [];
    }

    readonly Dictionary<ulong, Stream> streams = [];
    readonly object gate = new();
    internal bool IsHuman(ulong id) => roster.Humans.Contains(id);
    internal bool IsPeer(ulong id) => id != local && IsHuman(id);
    internal bool IsHost => local == host && host != 0;

    internal bool Bind(ulong bot, uint life)
    {
        lock (gate)
        {
            if (life == 0 || !roster.Bots.Contains(bot) ||
                (streams.TryGetValue(bot, out var old) && life <= old.Life))
                return false;
            streams[bot] = new(life);
            return true;
        }
    }

    internal void Unbind(ulong bot)
    {
        lock (gate)
        {
            if (!streams.TryGetValue(bot, out var stream))
                return;
            stream.Active = false;
            stream.Pending.Clear();
        }
    }

    bool Enqueue(ulong bot, uint life, PlayerCommand command, long now)
    {
        lock (gate)
        {
            if (!streams.TryGetValue(bot, out var stream) || !stream.Active || stream.Life != life ||
                command.Tick <= stream.LastTick || (command.Held & ~Known) != 0 ||
                !(command.Move.LengthSquared() <= 1.001f && command.Aim.LengthSquared() <= 1.001f) ||
                (command.Target != 0 && (command.Target == bot || !roster.Has(command.Target))))
                return false;

            var queue = stream.Pending;
            if (queue.Count > 0 && queue[^1].Command.Held == command.Held)
                queue[^1] = (command, now);
            else
            {
                if (queue.Count == Limit)
                    queue.Clear();
                queue.Add((command, now));
            }
            stream.LastTick = command.Tick;
            stream.LastArrival = now;
            return true;
        }
    }

    internal bool Publish(ulong bot, uint life, PlayerCommand command, long now) =>
        IsHost && Enqueue(bot, life, command, now);

    internal IEnumerable<byte[]> Drain(long now)
    {
        List<byte[]> packets = [];
        if (!IsHost)
            return packets;
        lock (gate)
        {
            foreach (var (bot, stream) in streams)
            {
                foreach (var (c, arrival) in stream.Pending)
                {
                    if (now - arrival > TimeoutMs)
                        continue;
                    byte[] packet = new byte[Size];
                    Span<byte> data = packet;
                    data[0] = (byte)'B';
                    data[1] = 2;
                    WriteUInt64LittleEndian(data[2..], room);
                    WriteInt32LittleEndian(data[10..], round);
                    WriteUInt32LittleEndian(data[14..], stream.Life);
                    data[18] = (byte)bot;
                    data[19] = (byte)c.Held;
                    data[52] = (byte)((ushort)c.Held >> 8);
                    WriteInt64LittleEndian(data[20..], c.Tick);
                    WriteUInt64LittleEndian(data[28..], c.Target);
                    WriteSingleLittleEndian(data[36..], c.Move.X);
                    WriteSingleLittleEndian(data[40..], c.Move.Y);
                    WriteSingleLittleEndian(data[44..], c.Aim.X);
                    WriteSingleLittleEndian(data[48..], c.Aim.Y);
                    packets.Add(packet);
                }
                stream.Pending.Clear();
            }
        }
        return packets;
    }

    internal bool Receive(ulong sender, ReadOnlySpan<byte> data, long now)
    {
        if (IsHost || sender != host || !IsPeer(sender) || data.Length != Size ||
            data[0] != 'B' || data[1] != 2 || ReadUInt64LittleEndian(data[2..]) != room ||
            ReadInt32LittleEndian(data[10..]) != round)
            return false;

        Vector2 move = new(ReadSingleLittleEndian(data[36..]), ReadSingleLittleEndian(data[40..]));
        Vector2 aim = new(ReadSingleLittleEndian(data[44..]), ReadSingleLittleEndian(data[48..]));
        return Enqueue(data[18], ReadUInt32LittleEndian(data[14..]),
            new(ReadInt64LittleEndian(data[20..]), move, aim, ReadUInt64LittleEndian(data[28..]),
                0, (PlayerButtons)(data[19] | data[52] << 8), 0), now);
    }

    // Host and guest clocks are unrelated. Use receipt time for expiry and
    // reconstruct edges against the last input actually consumed on this client.
    internal bool TryRead(ulong bot, uint life, long now, out PlayerCommand command)
    {
        command = default;
        lock (gate)
        {
            if (IsHost || !streams.TryGetValue(bot, out var stream) || !stream.Active || stream.Life != life)
                return false;
            var queue = stream.Pending;
            while (queue.Count > 0 && now - queue[0].Arrival > TimeoutMs)
                queue.RemoveAt(0);
            if (queue.Count > 0)
            {
                command = queue[0].Command;
                queue.RemoveAt(0);
            }
            else if (stream.LastTick >= 0 && now - stream.LastArrival > TimeoutMs && stream.LastArrival >= 0)
            {
                command = new(stream.LastTick, default, default, 0, 0, 0, 0);
                stream.LastArrival = -1;
            }
            else
                return false;
            command = command with
            {
                Pressed = command.Held & ~stream.Delivered,
                Released = stream.Delivered & ~command.Held
            };
            stream.Delivered = command.Held;
            return true;
        }
    }
}
