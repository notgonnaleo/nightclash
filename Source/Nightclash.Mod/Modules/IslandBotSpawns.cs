using System.Numerics;
using System.Globalization;

namespace Nightclash.Mod.Modules;

internal static class IslandBotSpawns
{
    // Search around equally spaced bearings, avoiding multi-level cells.
    // Only the host selects terrain. Transmit absolute island coordinates.
    internal static Vector3[]? Select(Vector3 anchor, int count, IReadOnlyList<Vector3> humans,
        Func<Vector3, (short Low, short High)?> terrain)
    {
        if (count is < 1 or > 5 || !float.IsFinite(anchor.LengthSquared()))
            return null;
        List<Vector3> taken = [.. humans];
        List<Vector3> result = [];
        for (int i = 0; i < count; i++)
        {
            Vector3? selected = null;
            for (int j = 0; j < 48 && selected == null; j++)
            {
                float angle = MathF.Tau * i / count + (j % 2 == 0 ? 1 : -1) * (j / 2) * .18f;
                for (float radius = 28; radius >= 12; radius -= 4)
                {
                    Vector3 point = anchor + radius * new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
                    if (terrain(point) is not { } cell || cell.High < cell.Low || cell.High - cell.Low > 2 ||
                        Math.Abs(cell.High - anchor.Y) > 5)
                        continue;
                    point.Y = cell.High + .8f;
                    if (taken.Any(p => Vector3.DistanceSquared(point, p) < 100))
                        continue;
                    selected = point;
                    break;
                }
            }
            if (selected is not { } spawn)
                return null;
            taken.Add(spawn);
            result.Add(spawn);
        }
        return [.. result];
    }

    internal static string Encode(IEnumerable<Vector3> points) =>
        string.Join(';', points.Select(p => FormattableString.Invariant($"{p.X:R},{p.Y:R},{p.Z:R}")));

    internal static Vector3[]? Decode(string payload, int count)
    {
        if (payload.Length > 512 || count is < 1 or > 5)
            return null;
        var rows = payload.Split(';');
        if (rows.Length != count)
            return null;
        Vector3[] points = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            var values = rows[i].Split(',');
            if (values.Length != 3)
                return null;
            for (int axis = 0; axis < 3; axis++)
            {
                if (!float.TryParse(values[axis], NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ||
                    !float.IsFinite(value) || Math.Abs(value) > 10000)
                    return null;
                points[i][axis] = value;
            }
            for (int j = 0; j < i; j++)
                if (Vector3.DistanceSquared(points[i], points[j]) < 99)
                    return null;
        }
        return points;
    }
}
