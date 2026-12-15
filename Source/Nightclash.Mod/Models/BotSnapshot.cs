using System.Buffers.Binary;
using System.Numerics;

namespace Nightclash.Mod.Models;

// A single atomic lobby value per deployment or knockout. Positions are
// absolute island metres, independent of each peer's local grid origin.
internal readonly record struct BotSnapshot(int Generation, int Phase, Vector3 Position)
{
    const int Size = 17;

    public static string Encode(IEnumerable<BotSnapshot> snapshots)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        foreach (var bot in snapshots)
        {
            writer.Write(bot.Generation);
            writer.Write((byte)bot.Phase);
            writer.Write(bot.Position.X);
            writer.Write(bot.Position.Y);
            writer.Write(bot.Position.Z);
        }
        return Convert.ToBase64String(stream.ToArray());
    }

    public static bool TryDecode(string value, int count, out BotSnapshot[] result)
    {
        result = [];
        if (count is < 1 or > 5)
            return false;
        Span<byte> buffer = stackalloc byte[count * Size];
        if (!Convert.TryFromBase64String(value, buffer, out int length) || length != buffer.Length)
            return false;
        var decoded = new BotSnapshot[count];
        for (int i = 0; i < count; i++)
        {
            int generation = BinaryPrimitives.ReadInt32LittleEndian(buffer);
            int phase = buffer[4];
            Vector3 point = new(BinaryPrimitives.ReadSingleLittleEndian(buffer[5..]),
                BinaryPrimitives.ReadSingleLittleEndian(buffer[9..]), BinaryPrimitives.ReadSingleLittleEndian(buffer[13..]));
            if (generation < 0 || phase > 3 || (phase == 1 && generation == 0) ||
                !float.IsFinite(point.LengthSquared()) || point.LengthSquared() > 4096 * 4096)
                return false;
            decoded[i] = new(generation, phase, point);
            buffer = buffer[Size..];
        }
        result = decoded;
        return true;
    }
}
