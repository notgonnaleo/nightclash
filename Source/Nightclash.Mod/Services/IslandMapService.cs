using System.Diagnostics;
using System.Numerics;
using System.Reflection;

namespace Nightclash.Mod.Services;

/// <summary>
/// Where the island's walkable ground is (MEMORY_MAP §32). The grid comes from the game's navmeshes (Nightclash.Tools navgrid,
/// embedded as island.navgrid): square cells in the absolute island frame, each with the lowest and highest walkable height.
///
/// The mod's Position is NOT that frame: it is shifted by a multiple of 256 m that changes from one expedition to the next
/// (TRAPS). Update reads the local player's map id and tile-local position (the frame every expedition shares), keeps
/// FrameShift = Position - absolute, and every query here takes and returns Position-frame values.
/// </summary>
public static class IslandMapService
{
    const float TileSize = 256f;
    const int TileXOrigin = 42;
    const int TileZOrigin = 37;
    const byte IslandArea = 60; // m60
    const short NotWalkable = short.MinValue;

    static readonly Grid? grid = Grid.Load();
    static readonly string loadError = grid is null ? "the embedded island.navgrid is missing or broken" : "";

    /// <summary>A new frame shift is taken only after this many reads in a row agree (a load can mix old and new values).</summary>
    const int ShiftReadsToAgree = 5;

    /// <summary>
    /// A read counts only when it fits the player: the same height, and a whole number of tiles apart. The game does not update
    /// the map location while the player flies or right after a teleport, and an old location gave wrong shifts in the middle of
    /// a match (2026-12-12: five in one match, 169-179 m off a whole tile, or 150 m off in height).
    /// </summary>
    const float ShiftMaxOffTile = 5f;
    const float ShiftMaxOffHeight = 5f;

    /// <summary>The frame shift still unknown after this long in an expedition: say why in the log, once.</summary>
    const double UnknownSeconds = 60;

    static Vector3? frameShift;
    static Vector3? candidateShift;
    static int candidateReads;
    static long? unknownSince;
    static bool unknownLogged;
    static string? lastProblem;

    /// <summary>
    /// Every tick: learns the frame shift from the local player's map location. Forgotten when there is no local player.
    /// </summary>
    public static void Update(Player? local)
    {
        if (grid is null)
        {
            Problem(loadError);
            return;
        }
        if (local is null || local.IsPlayerAtRoundtable)
        {
            if (frameShift is not null)
                Log.Info("[ISLAND] frame shift forgotten (no expedition)");
            frameShift = null;
            unknownSince = null;
            return;
        }
        if (local.MapLocation is not { } location)
        {
            Problem("no map location for the local player");
            return;
        }

        LogStillUnknown(local, location);
        if (!IsIslandSmallTile(location.TileMapId, out int tileX, out int tileZ))
            return;

        var absolute = new Vector3((tileX - TileXOrigin) * TileSize + location.PositionInTile.X, location.PositionInTile.Y,
            (tileZ - TileZOrigin) * TileSize + location.PositionInTile.Z);
        Vector3 raw = local.Position - absolute;
        // Always a whole number of tiles (MEMORY_MAP §32); rounding keeps one value while the reads move a little.
        var shift = new Vector3(MathF.Round(raw.X / TileSize) * TileSize, 0, MathF.Round(raw.Z / TileSize) * TileSize);
        float off = Vector2.Distance(new Vector2(raw.X, raw.Z), new Vector2(shift.X, shift.Z));
        if (frameShift == shift || off > ShiftMaxOffTile || MathF.Abs(raw.Y) > ShiftMaxOffHeight)
        {
            candidateShift = null;
            lastProblem = null;
            return;
        }
        if (candidateShift != shift)
        {
            candidateShift = shift;
            candidateReads = 0;
        }
        if (++candidateReads >= ShiftReadsToAgree)
        {
            Log.Info($"[ISLAND] frame shift ({shift.X:F0}, {shift.Z:F0}) from tile m60_{tileX}_{tileZ} local ({location.PositionInTile.X:F1}, {location.PositionInTile.Z:F1}), position ({local.Position.X:F1}, {local.Position.Z:F1}); off a whole tile by {off:F2} m");
            frameShift = shift;
            candidateShift = null;
        }
        lastProblem = null;
    }

    /// <summary>
    /// The cell under a position: walkable or not, and the lowest / highest walkable height in it. Null outside the grid or
    /// before the frame shift is known.
    /// </summary>
    public static (short Low, short High)? Cell(Vector3 position)
    {
        if (!TryCell(position, out int cx, out int cz))
            return null;
        var cell = grid!.At(cx, cz);
        return cell.Low == NotWalkable ? null : cell;
    }

    /// <summary>A walkable cell lies within `metres` (horizontally) of the position. False when unknown.</summary>
    public static bool IsNearWalkable(Vector3 position, float metres)
    {
        if (grid is null || frameShift is null)
            return false;
        Vector2 at = ToGrid(position);
        int r = (int)MathF.Ceiling(metres / grid.CellSize);
        int cx = grid.CellX(at.X), cz = grid.CellZ(at.Y);
        for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
                if (grid.IsWalkable(cx + dx, cz + dz))
                    return true;
        return false;
    }

    /// <summary>
    /// The position stands on walkable ground: its cell is walkable and its height within `slack` metres of that cell's range.
    /// </summary>
    public static bool IsOnWalkableGround(Vector3 position, float slack) =>
        Cell(position) is { } cell && position.Y >= cell.Low - slack && position.Y <= cell.High + slack;

    /// <summary>
    /// A position in the frame of the island, the same in every game, and back. Null before the frame shift is known.
    /// </summary>
    public static Vector3? GetOnIsland(Vector3 position)
    {
        return frameShift == null ? null : position - frameShift.Value;
    }

    public static Vector3? GetPosition(Vector3 onIsland)
    {
        return frameShift == null ? null : onIsland + frameShift.Value;
    }

    /// <summary>The middle of the island's walkable ground, in Position frame. Null when unknown.</summary>
    public static Vector2? Centre =>
        grid is null || frameShift is not { } shift ? null : new Vector2(grid.Centroid.X + shift.X, grid.Centroid.Y + shift.Z);

    /// <summary>Console `pos` / `br`: the map location, the frame shift and the cell under the player.</summary>
    public static string Describe(Player? local)
    {
        if (grid is null)
            return $"island map: {loadError}";
        string location = local?.MapLocation is { } l
            ? $"map location 0x{l.TileMapId:X8} local ({l.PositionInTile.X:F1}, {l.PositionInTile.Y:F1}, {l.PositionInTile.Z:F1})"
            : "no map location";
        if (frameShift is not { } shift || local is null)
            return $"island map: frame shift unknown, {location}";
        Vector3 absolute = local.Position - shift;
        string cell = Cell(local.Position) is { } c ? $"walkable cell, ground {c.Low}..{c.High} m" : IsNearWalkable(local.Position, 16) ? "next to the walkable edge" : "OFF the walkable island";
        return $"island map: {location}, frame shift ({shift.X:F0}, {shift.Z:F0}), absolute ({absolute.X:F0}, {absolute.Y:F0}, {absolute.Z:F0}), {cell}";
    }

    static bool TryCell(Vector3 position, out int cx, out int cz)
    {
        cx = cz = 0;
        if (grid is null || frameShift is null)
            return false;
        Vector2 at = ToGrid(position);
        cx = grid.CellX(at.X);
        cz = grid.CellZ(at.Y);
        return grid.Contains(cx, cz);
    }

    static Vector2 ToGrid(Vector3 position) => new(position.X - frameShift!.Value.X, position.Z - frameShift.Value.Z);

    /// <summary>A small island tile id 0x3C XX YY V0 inside the grid's tiles.</summary>
    static bool IsIslandSmallTile(uint mapId, out int tileX, out int tileZ)
    {
        tileX = (byte)(mapId >> 16);
        tileZ = (byte)(mapId >> 8);
        byte last = (byte)mapId;
        return (byte)(mapId >> 24) == IslandArea && last % 10 == 0 && grid!.HasTile(tileX, tileZ);
    }

    private static void LogStillUnknown(Player local, MapLocation location)
    {
        if (frameShift is not null)
        {
            unknownSince = null;
            return;
        }
        if (unknownSince is null)
        {
            unknownSince = Stopwatch.GetTimestamp();
            unknownLogged = false;
        }
        if (unknownLogged || Stopwatch.GetElapsedTime(unknownSince.Value).TotalSeconds < UnknownSeconds)
            return;
        unknownLogged = true;
        Log.Info($"[ISLAND] frame shift still unknown after {UnknownSeconds:F0} s: map location 0x{location.TileMapId:X8} local ({location.PositionInTile.X:F1}, {location.PositionInTile.Y:F1}, {location.PositionInTile.Z:F1}), position ({local.Position.X:F1}, {local.Position.Y:F1}, {local.Position.Z:F1})");
    }

    static void Problem(string why)
    {
        if (why != lastProblem)
            Log.Info($"[ISLAND] {why}");
        lastProblem = why;
    }

    sealed class Grid
    {
        public float CellSize { get; private init; }
        public Vector2 Centroid { get; private init; }
        float originX, originZ;
        int width, height;
        short[] cells = [];

        public static Grid? Load()
        {
            try
            {
                using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("island.navgrid");
                if (stream is null)
                    return null;
                using var reader = new BinaryReader(stream);
                if (reader.ReadUInt32() != 0x474E434E || reader.ReadInt32() != 1) // "NCNG", version 1
                    return null;
                float cellSize = reader.ReadSingle();
                float originX = reader.ReadSingle(), originZ = reader.ReadSingle();
                int width = reader.ReadInt32(), height = reader.ReadInt32();
                var cells = new short[width * height * 2];
                for (int i = 0; i < cells.Length; i++)
                    cells[i] = reader.ReadInt16();

                double sumX = 0, sumZ = 0;
                int count = 0;
                for (int cz = 0; cz < height; cz++)
                {
                    for (int cx = 0; cx < width; cx++)
                    {
                        short low = cells[(cz * width + cx) * 2];
                        if (low == NotWalkable)
                            continue;
                        sumX += originX + (cx + 0.5) * cellSize;
                        sumZ += originZ + (cz + 0.5) * cellSize;
                        count++;
                    }
                }
                if (count == 0)
                    return null;
                return new Grid
                {
                    CellSize = cellSize, originX = originX, originZ = originZ, width = width, height = height, cells = cells,
                    Centroid = new Vector2((float)(sumX / count), (float)(sumZ / count)),
                };
            }
            catch (Exception)
            {
                return null;
            }
        }

        public int CellX(float x) => (int)MathF.Floor((x - originX) / CellSize);
        public int CellZ(float z) => (int)MathF.Floor((z - originZ) / CellSize);
        public bool Contains(int cx, int cz) => cx >= 0 && cz >= 0 && cx < width && cz < height;
        public (short Low, short High) At(int cx, int cz) => (cells[(cz * width + cx) * 2], cells[(cz * width + cx) * 2 + 1]);
        public bool IsWalkable(int cx, int cz) => Contains(cx, cz) && cells[(cz * width + cx) * 2] != NotWalkable;

        public bool HasTile(int tileX, int tileZ)
        {
            float x = (tileX - TileXOrigin) * TileSize, z = (tileZ - TileZOrigin) * TileSize;
            return Contains(CellX(x), CellZ(z));
        }
    }
}
