using System.Numerics;

namespace Nightclash.Mod.Modules;

internal static class BotLanding
{
    public static Vector3 Find(Vector3 host, int id, int count, IEnumerable<Vector3> ground, Vector3[] occupied)
    {
        float angle = MathF.Tau * (id - 1) / count;
        Vector3 direction = new(MathF.Cos(angle), 0, MathF.Sin(angle));
        Vector3 ideal = host + direction * 55;
        // Stay in the loaded area on the host's level. The map can have several
        // floors directly above each other, so horizontal distance alone is insufficient.
        Vector3? best = null;
        float score = float.MaxValue;
        foreach (Vector3 point in ground)
        {
            Vector3 delta = point - host;
            float d = delta.X * delta.X + delta.Z * delta.Z;
            if (d is < 225 or > 10000 || Math.Abs(delta.Y) > 10 ||
                occupied.Any(other => Vector3.DistanceSquared(other, point) < 22 * 22))
                continue;
            float cost = Vector3.DistanceSquared(ideal, point) + 4 * delta.Y * delta.Y;
            if (cost < score)
            {
                score = cost;
                best = point;
            }
        }
        // Without a suitable camp use the player's known ground, never the
        // native pair's staging coordinates deep below the landing site.
        if (best is { } p)
            return p + direction + Vector3.UnitY * 1.5f;
        // A host moving between batches can otherwise put a later pair on an
        // earlier landing. Try other bearings before accepting a close spot.
        Vector3 fallback = host + direction * 4;
        float clearance = -1;
        for (int turn = 0; turn < 12; turn++)
        {
            float bearing = angle + turn * MathF.Tau / 12;
            Vector3 point = host + new Vector3(MathF.Cos(bearing), 0, MathF.Sin(bearing)) * 4;
            float distance = occupied.Length == 0 ? float.MaxValue : occupied.Min(other => Vector3.DistanceSquared(other, point));
            if (distance > clearance)
            {
                fallback = point;
                clearance = distance;
            }
            if (distance >= 4 * 4)
                break;
        }
        return fallback + Vector3.UnitY * 1.5f;
    }
}
