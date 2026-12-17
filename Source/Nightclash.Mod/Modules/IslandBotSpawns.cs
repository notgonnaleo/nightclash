using System.Numerics;
using System.Globalization;

namespace Nightclash.Mod.Modules;

internal static class IslandBotSpawns
{
    // The patched crossing moves towards decreasing X and increasing Z.
    // Arrange the riders across it, keeping the middle lane for humans.
    internal static Vector3[] Formation(Vector3 lead, int count)
    {
        Vector3 across = Vector3.Normalize(new Vector3(1, 0, 1));
        return Enumerable.Range(0, count).Select(i =>
            lead + across * (12 * (1 + i / 2) * (i % 2 == 0 ? 1 : -1))).ToArray();
    }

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

    // During the drop, the host can be airborne or over a non-walkable
    // cell. Search cell centres near the flight path using terrain heights.
    internal static Vector3[]? Landings(Vector3 anchor, int count, IReadOnlyList<Vector3> humans,
        Func<Vector3, (short Low, short High)?> terrain, float cellSize)
    {
        if (count is < 1 or > 5 || !float.IsFinite(anchor.LengthSquared()) ||
            !float.IsFinite(cellSize) || cellSize < 1)
            return null;
        if (terrain(anchor) is { } ground && anchor.Y >= ground.Low - 2 && anchor.Y <= ground.High + 2 &&
            Select(anchor, count, humans, terrain) is { } close)
            return close;

        // Island grid and frame origins are aligned to whole cells.
        float x = (MathF.Floor(anchor.X / cellSize) + .5f) * cellSize;
        float z = (MathF.Floor(anchor.Z / cellSize) + .5f) * cellSize;
        int reach = (int)MathF.Ceiling(96 / cellSize);
        List<Vector3> candidates = [];
        for (int dx = -reach; dx <= reach; dx++)
        for (int dz = -reach; dz <= reach; dz++)
        {
            Vector3 point = new(x + dx * cellSize, 0, z + dz * cellSize);
            if (HorizontalSquared(anchor, point) > 96 * 96 ||
                terrain(point) is not { } cell || cell.High - cell.Low is < 0 or > 2 ||
                humans.Any(h => HorizontalSquared(h, point) < 100))
                continue;
            point.Y = cell.High + .8f;
            candidates.Add(point);
        }
        candidates.Sort((a, b) => HorizontalSquared(a, anchor).CompareTo(HorizontalSquared(b, anchor)));
        List<Vector3> selected = [];
        foreach (var point in candidates)
        {
            if (selected.Any(other => HorizontalSquared(other, point) < 100))
                continue;
            selected.Add(point);
            if (selected.Count == count)
                return [.. selected];
        }
        return null;
    }

    static float HorizontalSquared(Vector3 a, Vector3 b) =>
        (a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z);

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
