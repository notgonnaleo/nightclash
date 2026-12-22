using System.Numerics;
using HKLib.hk2018;
using HKLib.Serialization.hk2018.Binary;
using SkiaSharp;
using SoulsFormats;

namespace Nightclash.Tools.Navigation;

/// <summary>
/// Builds the island's walkable grid (Source/Nightclash.Mod/Data/island.navgrid, embedded in the mod) from the game's navmeshes (the area enemies and players can walk on).
/// Every small m60 tile (256 m) of every Shifting Earth variant (but the Forsaken Hollows) holds a navmesh bundle m60_XX_YY_V0.nvmhktbnd.dcx; the
/// faces are rasterised into square cells, each keeping the lowest and the highest walkable height found in it.
///
/// Frame: tile-local positions (the navmesh's, and the game's [[PlayerIns+0x5F0]+0x50] with the map id at +0x5C) have
/// their origin at the tile's centre, so absolute x = (tile x - 42) * 256 + local x, z = (tile z - 37) * 256 + local z.
/// The mod's own "world" positions (physics minus PlayerIns+0x80) are NOT this frame: they are shifted by a multiple of
/// 256 m that changes from one expedition to the next.
///
/// Output (version 1, little endian): "NCNG", i32 version, f32 cell size, f32 origin x, f32 origin z (absolute frame, the
/// grid's min corner), i32 width, i32 height, then width * height cells row by row (z rows, x columns), each i16 lowest
/// height and i16 highest height in whole metres; NotWalkable (i16.MinValue) in both = no navmesh in the cell.
/// </summary>
public static class NavGridCommand
{
    public const float CellSize = 8f;
    public const short NotWalkable = short.MinValue;
    const float TileSize = 256f;
    const int TileXOrigin = 42;
    const int TileZOrigin = 37;
    const int ForsakenHollows = 4;

    public static void Run(string repoRoot, string unpackedDir)
    {
        string tilesDir = Path.Combine(unpackedDir, "map", "m60");
        // Small tiles only (the last digit is the level of detail, 0 = 256 m); the digit before it is the variant. Variant 4 is
        // the Forsaken Hollows (the Great Hollow, ground from y -1090 to 10): not the Battle Royale's Limveld, and its deep ground
        // would hide every fall through the world.
        var bundles = Directory.GetDirectories(tilesDir, "m60_??_??_?0")
            .Where(dir => TileOf(dir).Variant != ForsakenHollows)
            .Select(dir => Path.Combine(dir, Path.GetFileName(dir) + ".nvmhktbnd.dcx"))
            .Where(File.Exists)
            .ToList();
        if (bundles.Count == 0)
            throw new FileNotFoundException($"no navmesh bundles under {tilesDir}");

        var tiles = bundles.Select(TileOf).ToList();
        int minTileX = tiles.Min(t => t.X), maxTileX = tiles.Max(t => t.X);
        int minTileZ = tiles.Min(t => t.Z), maxTileZ = tiles.Max(t => t.Z);
        float originX = (minTileX - TileXOrigin) * TileSize - TileSize / 2;
        float originZ = (minTileZ - TileZOrigin) * TileSize - TileSize / 2;
        int width = (int)((maxTileX - minTileX + 1) * TileSize / CellSize);
        int height = (int)((maxTileZ - minTileZ + 1) * TileSize / CellSize);
        var grid = new Grid(originX, originZ, width, height);

        // HKLib's type registry is not thread-safe: one bundle at a time.
        int faces = 0;
        var heights = new SortedDictionary<int, (float Low, float High)>();
        foreach (string bundle in bundles)
        {
            var tile = TileOf(bundle);
            var offset = new Vector2((tile.X - TileXOrigin) * TileSize, (tile.Z - TileZOrigin) * TileSize);
            foreach (var file in BND4.Read(bundle).Files)
            {
                // n = the navmesh, o = a second one (other size or layer); q = small helper meshes, also read.
                if (!file.Name.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase))
                    continue;
                using var stream = new MemoryStream(file.Bytes.ToArray());
                foreach (var navMesh in new HavokBinarySerializer().ReadAllObjects(stream).OfType<hkaiNavMesh>())
                {
                    faces += Rasterise(navMesh, offset, grid);
                    if (navMesh.m_vertices.Count == 0)
                        continue;
                    (float Low, float High) range = heights.GetValueOrDefault(tile.Variant, (float.MaxValue, float.MinValue));
                    heights[tile.Variant] = (Math.Min(range.Low, navMesh.m_vertices.Min(v => v.Y)), Math.Max(range.High, navMesh.m_vertices.Max(v => v.Y)));
                }
            }
        }

        // The grid is the mod's input (embedded by Nightclash.Mod.csproj); the picture is only for a human check.
        string gridPath = Path.Combine(repoRoot, "Source", "Nightclash.Mod", "Data", "island.navgrid");
        Directory.CreateDirectory(Path.GetDirectoryName(gridPath)!);
        grid.Write(gridPath);
        string outDir = Path.Combine(repoRoot, "Build", "navgrid");
        Directory.CreateDirectory(outDir);
        string picturePath = Path.Combine(outDir, "island.png");
        grid.WritePicture(picturePath);

        foreach (var (variant, range) in heights)
            Console.WriteLine($"navgrid: variant {variant}: heights {range.Low:F0}..{range.High:F0}");
        int walkable = grid.WalkableCells;
        Console.WriteLine($"navgrid: {bundles.Count} bundle(s) (tiles {minTileX}..{maxTileX} x {minTileZ}..{maxTileZ}), {faces} face(s)");
        Console.WriteLine($"navgrid: {width} x {height} cells of {CellSize} m from ({originX}, {originZ}); {walkable} walkable ({100.0 * walkable / (width * height):F1} %)");
        Console.WriteLine($"navgrid: {gridPath}");
        Console.WriteLine($"navgrid: {picturePath}");
    }

    static (int X, int Z, int Variant) TileOf(string bundlePath)
    {
        // m60_XX_YY_V0 (a tile folder) or m60_XX_YY_V0.nvmhktbnd.dcx
        string[] parts = Path.GetFileName(bundlePath).Split('_', '.');
        return (int.Parse(parts[1]), int.Parse(parts[2]), int.Parse(parts[3]) / 10);
    }

    /// <summary>
    /// Writes every face of one navmesh into the grid: the cells whose centre lies inside the face get the face's height
    /// there, and a face too small to hold a cell centre marks the cell of its centroid.
    /// </summary>
    static int Rasterise(hkaiNavMesh navMesh, Vector2 offset, Grid grid)
    {
        var points = new List<Vector3>(8);
        foreach (var face in navMesh.m_faces)
        {
            points.Clear();
            for (int e = 0; e < face.m_numEdges; e++)
            {
                var v = navMesh.m_vertices[navMesh.m_edges[face.m_startEdgeIndex + e].m_a];
                points.Add(new Vector3(v.X + offset.X, v.Y, v.Z + offset.Y));
            }
            if (points.Count < 3)
                continue;

            float minX = points.Min(p => p.X), maxX = points.Max(p => p.X);
            float minZ = points.Min(p => p.Z), maxZ = points.Max(p => p.Z);
            bool any = false;
            for (int cz = grid.CellZ(minZ); cz <= grid.CellZ(maxZ); cz++)
            {
                for (int cx = grid.CellX(minX); cx <= grid.CellX(maxX); cx++)
                {
                    var centre = grid.Centre(cx, cz);
                    if (HeightInside(points, centre) is { } y)
                    {
                        grid.Add(cx, cz, y, y);
                        any = true;
                    }
                }
            }
            if (!any)
            {
                var centroid = points.Aggregate(Vector3.Zero, (sum, p) => sum + p) / points.Count;
                grid.Add(grid.CellX(centroid.X), grid.CellZ(centroid.Z), points.Min(p => p.Y), points.Max(p => p.Y));
            }
        }
        return navMesh.m_faces.Count;
    }

    /// <summary>
    /// The face's height at a ground point when the point lies inside it (a fan of triangles from the first vertex).
    /// </summary>
    static float? HeightInside(List<Vector3> points, Vector2 at)
    {
        for (int i = 1; i + 1 < points.Count; i++)
        {
            Vector3 a = points[0], b = points[i], c = points[i + 1];
            float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            if (MathF.Abs(d) < 1e-6f)
                continue;
            float wa = ((b.Z - c.Z) * (at.X - c.X) + (c.X - b.X) * (at.Y - c.Z)) / d;
            float wb = ((c.Z - a.Z) * (at.X - c.X) + (a.X - c.X) * (at.Y - c.Z)) / d;
            float wc = 1 - wa - wb;
            if (wa >= 0 && wb >= 0 && wc >= 0)
                return wa * a.Y + wb * b.Y + wc * c.Y;
        }
        return null;
    }

    sealed class Grid(float originX, float originZ, int width, int height)
    {
        readonly short[] low = Enumerable.Repeat(NotWalkable, width * height).ToArray();
        readonly short[] high = Enumerable.Repeat(NotWalkable, width * height).ToArray();

        public int WalkableCells => low.Count(v => v != NotWalkable);

        public int CellX(float x) => Math.Clamp((int)MathF.Floor((x - originX) / CellSize), 0, width - 1);
        public int CellZ(float z) => Math.Clamp((int)MathF.Floor((z - originZ) / CellSize), 0, height - 1);
        public Vector2 Centre(int cx, int cz) => new(originX + (cx + 0.5f) * CellSize, originZ + (cz + 0.5f) * CellSize);

        public void Add(int cx, int cz, float lowY, float highY)
        {
            int i = cz * width + cx;
            short l = (short)Math.Clamp(MathF.Floor(lowY), short.MinValue + 1, short.MaxValue);
            short h = (short)Math.Clamp(MathF.Ceiling(highY), short.MinValue + 1, short.MaxValue);
            if (low[i] == NotWalkable || l < low[i])
                low[i] = l;
            if (high[i] == NotWalkable || h > high[i])
                high[i] = h;
        }

        public void Merge(Grid other)
        {
            for (int i = 0; i < low.Length; i++)
            {
                if (other.low[i] == NotWalkable)
                    continue;
                if (low[i] == NotWalkable || other.low[i] < low[i])
                    low[i] = other.low[i];
                if (high[i] == NotWalkable || other.high[i] > high[i])
                    high[i] = other.high[i];
            }
        }

        public void Write(string path)
        {
            using var writer = new BinaryWriter(File.Create(path));
            writer.Write("NCNG"u8);
            writer.Write(1);
            writer.Write(CellSize);
            writer.Write(originX);
            writer.Write(originZ);
            writer.Write(width);
            writer.Write(height);
            for (int i = 0; i < low.Length; i++)
            {
                writer.Write(low[i]);
                writer.Write(high[i]);
            }
        }

        /// <summary>
        /// A top view for a human check: north (+z) up, walkable cells shaded by their highest height, tile borders in grey.
        /// </summary>
        public void WritePicture(string path)
        {
            const int Scale = 4;
            var walkableHighs = high.Where(v => v != NotWalkable).ToList();
            float minY = walkableHighs.Min(v => (float)v), maxY = walkableHighs.Max(v => (float)v);
            using var bitmap = new SKBitmap(width * Scale, height * Scale);
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(new SKColor(18, 28, 48));
                using var paint = new SKPaint();
                for (int cz = 0; cz < height; cz++)
                {
                    for (int cx = 0; cx < width; cx++)
                    {
                        short h = high[cz * width + cx];
                        if (h == NotWalkable)
                            continue;
                        float t = (h - minY) / Math.Max(1f, maxY - minY);
                        paint.Color = new SKColor((byte)(60 + 180 * t), (byte)(140 + 90 * t), (byte)(60 + 120 * t));
                        canvas.DrawRect(cx * Scale, (height - 1 - cz) * Scale, Scale, Scale, paint);
                    }
                }
                paint.Color = new SKColor(128, 128, 128, 110);
                int cellsPerTile = (int)(TileSize / CellSize);
                for (int t = 0; t <= Math.Max(width, height) / cellsPerTile; t++)
                {
                    canvas.DrawLine(t * cellsPerTile * Scale, 0, t * cellsPerTile * Scale, height * Scale, paint);
                    canvas.DrawLine(0, t * cellsPerTile * Scale, width * Scale, t * cellsPerTile * Scale, paint);
                }
            }
            using var file = File.Create(path);
            bitmap.Encode(file, SKEncodedImageFormat.Png, 100);
        }
    }
}
