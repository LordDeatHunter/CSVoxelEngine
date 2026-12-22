using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Scorch;
using VoxelEngine.WorldGen.Shapes;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Scorch;

/// <summary>
/// The shattered scorchlands (<see cref="ScorchRelief"/>, <see cref="ScorchForms"/>, <see cref="ScorchColumns"/>): every
/// anomaly kind turns up in the Charred province and none outside it, the province is wrecked nearly everywhere, the
/// forms meet across chunk sides without a seam, no tiny mass floats, generated lava is always walled in, and all of it
/// is a function of the seed.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ScorchTests : IDisposable
{
    private const int Seed = 1337;
    // The square of chunk columns the province tests read, centered on a fully scorched point
    private const int RegionChunks = 40;

    private readonly ITestOutputHelper _output;
    private readonly int _previousSeed;
    private readonly WorldGenProfile _previousProfile;

    public ScorchTests(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
        _previousSeed = WorldSeed.Value;
        _previousProfile = WorldSeed.Profile;
        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(_previousSeed, _previousProfile);

    [Fact]
    public void EveryAnomalyKindAppearsInTheProvince()
    {
        var region = Region.Get();
        // The district kinds over a wider square of the province than the region (a district is a few hundred blocks)
        var kinds = new HashSet<ScorchDistrict>();
        for (var dx = -2400; dx <= 2400; dx += 80)
        for (var dz = -2400; dz <= 2400; dz += 80)
        {
            float x = region.CenterX + dx, z = region.CenterZ + dz;
            if (ScorchStrength.At(x, z) >= 1f) kinds.Add(ScorchDistricts.KindAt(x, z));
        }
        int lava = 0, ash = 0, glass = 0;
        foreach (var (_, _, column) in region.Columns)
            for (var i = 0; i < column.Heights.Length; i++)
            {
                if (column.LavaPool[i] && column.Bed[i] < column.WaterLevel[i]) lava++;
                if (column.Scorch?[i] == ScorchSurface.Ash) ash++;
                if (column.Scorch?[i] == ScorchSurface.Glass) glass++;
            }
        var sets = region.Sets;
        var shards = sets.Sum(s => s.Shards.Length);
        var slabs = sets.Sum(s => s.Slabs.Length);
        var rocks = sets.Sum(s => s.Rocks.Length);
        _output.WriteLine($"kinds {kinds.Count}, lava columns {lava}, ash {ash}, glass {glass}, shards {shards}, slabs {slabs}, rocks {rocks}");
        Assert.Equal(Enum.GetValues<ScorchDistrict>().Length, kinds.Count);
        Assert.True(lava > 0 && ash > 0 && glass > 0, "a cover or the lava floors never appear");
        Assert.True(shards > 0 && slabs > 0 && rocks > 0, "a form kind never appears");
    }

    [Fact]
    public void AlmostNoStretchOfTheProvinceIsPlain()
    {
        // A 16x16 stretch is plain when its ground spans at most a few blocks and nothing stands on it, lies in it or
        // covers it. Compared with the same rule on the province's unscorched fringe, the scorched land is nearly all wreck
        var region = Region.Get();
        int full = 0, plain = 0;
        foreach (var (cx, cz, column) in region.Columns)
        {
            var (x, z) = World(cx, cz, 8 * Chunk.Size + 8);
            if (ScorchStrength.At(x, z) < 1f) continue;
            full++;
            if (IsPlain(column)) plain++;
        }
        _output.WriteLine($"plain {plain} of {full} fully scorched chunk columns");
        Assert.True(full >= 100, $"only {full} fully scorched chunk columns in the region");
        Assert.True(plain * 10 < full, $"{plain} of {full} stretches are plain");
    }

    [Fact]
    public void NoAnomalyReachesOutsideTheProvince()
    {
        var region = Region.Get();
        // The strength is 0 wherever the land is not Charred or the province is short of the line plus an ecotone band
        for (var dx = -3000; dx <= 3000; dx += 37)
        for (var dz = -3000; dz <= 3000; dz += 41)
        {
            float x = region.CenterX + dx, z = region.CenterZ + dz;
            var strength = ScorchStrength.At(x, z);
            if (strength <= 0f) continue;
            var biome = TerrainGenerator.BiomeWeights(x, z, out var ocean, out _);
            Assert.Equal(Biome.Charred, biome);
            Assert.True(BiomeClassifier.VolcanicProvince(x, z, ocean) > ScorchConfig.StrengthStartProvince);
        }
        // Every form stands on scorched Charred ground
        foreach (var set in region.Sets)
        {
            foreach (var shard in set.Shards) AssertScorched(shard.BaseX, shard.BaseZ);
            foreach (var slab in set.Slabs) AssertScorched(slab.CenterX, slab.CenterZ);
            foreach (var rock in set.Rocks) AssertScorched(rock.CenterX, rock.CenterZ);
        }
        // A Legacy world has no scorchlands at all
        WorldSeed.Apply(Seed, WorldGenProfile.Legacy);
        Assert.False(ScorchStrength.Active);
        var legacy = TerrainGenerator.Compute(region.CenterChunkX, region.CenterChunkZ);
        Assert.Null(legacy.Scorch);
        Assert.Null(legacy.Funky);
    }

    [Fact]
    public void TheSameSeedGivesTheSameWreckAndAnotherSeedAnother()
    {
        var region = Region.Get();
        var picks = region.Columns.Where(c => c.Column.Funky is not null).Take(4)
            .Concat(region.Columns.Where(c => c.Column.Scorch is not null).Take(4)).ToList();
        Assert.NotEmpty(picks);
        foreach (var (cx, cz, column) in picks)
        {
            WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
            var again = TerrainGenerator.Compute(cx, cz);
            Assert.Equal(column.Heights, again.Heights);
            Assert.Equal(column.WaterLevel, again.WaterLevel);
            Assert.Equal(column.LavaPool, again.LavaPool);
            Assert.Equal(column.Scorch, again.Scorch);
            Assert.Equal(column.Funky?.Solid, again.Funky?.Solid);
            Assert.Equal(column.Funky?.Base, again.Funky?.Base);
        }
        WorldSeed.Apply(Seed + 1, WorldGenProfile.Dynamic);
        var differs = picks.Any(p => !TerrainGenerator.Compute(p.ChunkX, p.ChunkZ).Heights.SequenceEqual(p.Column.Heights));
        Assert.True(differs, "another seed left the scorched columns unchanged");
    }

    [Fact]
    public void FormsMeetAcrossChunkSidesWithoutASeam()
    {
        // The cleanup never drops a mass touching a chunk column's side, so on a side every cell of every form over its
        // column's band base is solid, whichever chunk column holds it
        var region = Region.Get();
        var checkedCells = 0;
        foreach (var set in region.Sets)
        foreach (var shape in Shapes(set))
        {
            var b = shape.Bounds;
            for (var x = b.MinX; x <= b.MaxX; x++)
            for (var z = b.MinZ; z <= b.MaxZ; z++)
            {
                if ((x & Chunk.SizeMask) is not (0 or Chunk.SizeMask) && (z & Chunk.SizeMask) is not (0 or Chunk.SizeMask))
                    continue;
                var (column, i) = region.At(x, z);
                if (column.Bed[i] < column.WaterLevel[i]) continue;
                var bandBase = column.Funky is { } f && f.Solid[i] != UInt128.Zero ? f.Base[i] : column.Heights[i];
                for (var y = Math.Max(b.MinY, bandBase + 1); y <= Math.Min(b.MaxY, bandBase + 127); y++)
                {
                    if (!shape.Contains(x, y, z)) continue;
                    checkedCells++;
                    Assert.True(column.IsFilledSolid(i, y), $"form cell ({x},{y},{z}) is missing at a chunk side");
                }
            }
        }
        Assert.True(checkedCells > 0, "no form crosses a chunk side in the region");
    }

    [Fact]
    public void NoSmallMassFloats()
    {
        // Round every form set, every solid mass not joined to the ground is at least the cleanup's floating minimum
        var region = Region.Get();
        var masses = 0;
        foreach (var set in region.Sets.Where(s => s.Rocks.Length > 0 || s.Shards.Length > 0).Take(24))
        {
            var (minX, minZ, maxX, maxZ) = set.Box;
            minX -= 2; minZ -= 2; maxX += 2; maxZ += 2;
            int minY = int.MaxValue, maxY = int.MinValue;
            for (var x = minX; x <= maxX; x++)
            for (var z = minZ; z <= maxZ; z++)
            {
                var (column, i) = region.At(x, z);
                minY = Math.Min(minY, column.UndergroundTop(i));
                maxY = Math.Max(maxY, column.Heights[i] + 1);
            }
            foreach (var size in FloatingMassSizes(region, minX, minY, minZ, maxX, maxY, maxZ))
            {
                masses++;
                Assert.True(size >= FunkyTerrainConfig.MinFloatingCells, $"a {size}-cell mass floats near ({minX},{minZ})");
            }
        }
        _output.WriteLine($"floating masses checked: {masses}");
        Assert.True(masses > 0, "no floating rock in the sample");
    }

    [Fact]
    public void GeneratedLavaIsWalledIn()
    {
        // Every lava cell the scorchlands generate (fissure floors and sinkhole pools) has a solid or fluid cell on its
        // four sides and under it, so nothing spills and nothing wakes
        var region = Region.Get();
        var cells = new GeneratedCells();
        var lavaBlock = LavaGenerator.LavaBlock;
        var lavaColumns = new List<(int X, int Z, int Bed, int Level)>();
        foreach (var (cx, cz, column) in region.Columns)
            for (var i = 0; i < column.Heights.Length; i++)
            {
                if (!column.LavaPool[i] || column.Bed[i] >= column.WaterLevel[i]) continue;
                var (x, z) = World(cx, cz, i);
                if (ScorchStrength.At(x, z) <= 0f) continue;
                lavaColumns.Add(((int)x, (int)z, column.Bed[i], column.WaterLevel[i]));
            }
        Assert.NotEmpty(lavaColumns);
        var lavaCells = 0;
        for (var k = 0; k < lavaColumns.Count; k += Math.Max(1, lavaColumns.Count / 60))
        {
            var (x, z, bed, level) = lavaColumns[k];
            for (var y = bed + 1; y <= level; y++)
            {
                if (cells.Cell(x, y, z).Id != lavaBlock) continue;
                lavaCells++;
                foreach (var (dx, dy, dz) in new[] { (1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1), (0, -1, 0) })
                    Assert.True(cells.Cell(x + dx, y + dy, z + dz).Id != BlockType.Air,
                        $"lava at ({x},{y},{z}) spills toward ({x + dx},{y + dy},{z + dz})");
            }
        }
        _output.WriteLine($"lava columns {lavaColumns.Count}, lava cells checked {lavaCells}");
        Assert.True(lavaCells > 0, "every sampled lava column was plugged");
    }

    [Fact]
    public void ReportCostAndPlaces()
    {
        // Not a timing assertion: prints the per-chunk-column Compute cost over fully scorched land against unscorched
        // Charred and temperate land, and where each anomaly kind stands, for the scenario and PERF.md
        var region = Region.Get();
        var scorched = region.Columns.Where(c => ScorchStrength.At(c.ChunkX * 16 + 8, c.ChunkZ * 16 + 8) >= 1f)
            .Take(80).Select(c => (c.ChunkX, c.ChunkZ)).ToList();
        var plain = new List<(int, int)>();
        for (var cx = 0; plain.Count < 80; cx += 3) plain.Add((cx, 40));
        _output.WriteLine($"center ({region.CenterX}, {region.CenterZ})");
        _output.WriteLine($"scorched: {Cost(scorched):F3} ms per chunk column, temperate: {Cost(plain):F3} ms");
        foreach (var kind in Enum.GetValues<ScorchDistrict>())
        {
            var spot = (X: 0f, Z: 0f);
            for (var d = 0; d < 2400 && spot == default; d += 40)
            for (var a = 0; a < 16 && spot == default; a++)
            {
                float x = region.CenterX + d * MathF.Cos(a * MathF.Tau / 16), z = region.CenterZ + d * MathF.Sin(a * MathF.Tau / 16);
                if (ScorchDistricts.KindAt(x, z) == kind && ScorchStrength.At(x, z) >= 1f
                    && ScorchDistricts.Sample(x, z).NearWeight >= 1f) spot = (MathF.Round(x), MathF.Round(z));
            }
            _output.WriteLine($"{kind}: ({spot.X}, {Height(region, spot.X, spot.Z)}, {spot.Z})");
        }
        foreach (var depth in new[] { 1, ScorchConfig.SinkholeLavaDepth })
        {
            var pool = region.Columns.SelectMany(c => Enumerable.Range(0, c.Column.Heights.Length)
                    .Where(i => c.Column.LavaPool[i] && c.Column.WaterLevel[i] - c.Column.Bed[i] == depth)
                    .Select(i => (World(c.ChunkX, c.ChunkZ, i), c.Column.Heights[i])))
                .Skip(depth * 37).FirstOrDefault();
            _output.WriteLine($"lava {depth} deep at ({pool.Item1.X}, {pool.Item2}, {pool.Item1.Z})");
        }
        foreach (var set in region.Sets.Where(s => s.Slabs.Length > 1).Take(4)
                     .Concat(region.Sets.Where(s => s.Rocks.Length > 1).Take(4))
                     .Concat(region.Sets.OrderByDescending(s => s.Shards.Length).Take(4)))
        {
            float x = (set.Box.MinX + set.Box.MaxX) / 2, z = (set.Box.MinZ + set.Box.MaxZ) / 2;
            _output.WriteLine($"set at ({x}, {Height(region, x, z)}, {z}) box {set.Box}: "
                              + $"{set.Shards.Length} shards, {set.Slabs.Length} slabs, {set.Rocks.Length} rocks");
        }
        Assert.NotEmpty(scorched);
    }

    private static int Height(Region region, float x, float z)
    {
        var (column, i) = region.At((int)MathF.Floor(x), (int)MathF.Floor(z));
        return column.Heights[i];
    }

    private static double Cost(List<(int X, int Z)> chunks)
    {
        foreach (var (x, z) in chunks) TerrainGenerator.Compute(x, z);
        var watch = Stopwatch.StartNew();
        foreach (var (x, z) in chunks) TerrainGenerator.Compute(x, z);
        return watch.Elapsed.TotalMilliseconds / chunks.Count;
    }

    private static void AssertScorched(float x, float z) =>
        Assert.True(ScorchStrength.At(x, z) >= ScorchConfig.FormMinStrength, $"a form stands at ({x}, {z}) off the scorchlands");

    private static bool IsPlain(ColumnData column)
    {
        if (column.Funky is not null || column.Scorch is not null) return false;
        if (column.LavaPool.Any(l => l)) return false;
        return column.MaxHeight - column.MinHeight <= 3;
    }

    private static (float X, float Z) World(int chunkX, int chunkZ, int index) =>
        (chunkX * Chunk.Size + (index >> Chunk.SizeShift), chunkZ * Chunk.Size + (index & Chunk.SizeMask));

    private static IEnumerable<ISolidShape> Shapes(ScorchFormSet set) =>
        set.Shards.Cast<ISolidShape>().Concat(set.Slabs.Cast<ISolidShape>()).Concat(set.Rocks.Cast<ISolidShape>());

    // The sizes of the solid masses in the box that touch neither its floor (the ground) nor its sides
    private static IEnumerable<int> FloatingMassSizes(Region region, int minX, int minY, int minZ, int maxX, int maxY, int maxZ)
    {
        int sx = maxX - minX + 1, sy = maxY - minY + 1, sz = maxZ - minZ + 1;
        var seen = new bool[sx * sy * sz];
        int Index(int x, int y, int z) => ((y - minY) * sz + (z - minZ)) * sx + (x - minX);
        for (var y = minY + 1; y <= maxY; y++)
        for (var x = minX + 1; x < maxX; x++)
        for (var z = minZ + 1; z < maxZ; z++)
        {
            if (seen[Index(x, y, z)] || !region.Solid(x, y, z)) continue;
            var queue = new Queue<(int, int, int)>();
            queue.Enqueue((x, y, z));
            seen[Index(x, y, z)] = true;
            var size = 0;
            var anchored = false;
            while (queue.Count > 0)
            {
                var (qx, qy, qz) = queue.Dequeue();
                size++;
                if (qy == minY + 1 || qx == minX || qx == maxX || qz == minZ || qz == maxZ) anchored = true;
                foreach (var (dx, dy, dz) in new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) })
                {
                    int nx = qx + dx, ny = qy + dy, nz = qz + dz;
                    if (nx < minX || nx > maxX || nz < minZ || nz > maxZ || ny <= minY || ny > maxY) continue;
                    var n = Index(nx, ny, nz);
                    if (seen[n] || !region.Solid(nx, ny, nz)) continue;
                    seen[n] = true;
                    queue.Enqueue((nx, ny, nz));
                }
            }
            if (!anchored) yield return size;
        }
    }

    /// <summary>
    /// The computed chunk columns of a square round a fully scorched point of the seed's province, and the form sets
    /// meeting it; built once per test run (the seed is fixed).
    /// </summary>
    private sealed class Region
    {
        private static Region? _instance;

        internal readonly float CenterX, CenterZ;
        internal readonly int CenterChunkX, CenterChunkZ;
        internal readonly List<(int ChunkX, int ChunkZ, ColumnData Column)> Columns = new();
        internal readonly List<ScorchFormSet> Sets = new();
        private readonly Dictionary<(int, int), ColumnData> _byChunk = new();

        private Region()
        {
            (CenterX, CenterZ) = FindScorchedPoint();
            CenterChunkX = (int)MathF.Floor(CenterX / Chunk.Size);
            CenterChunkZ = (int)MathF.Floor(CenterZ / Chunk.Size);
            for (var cx = CenterChunkX - RegionChunks / 2; cx < CenterChunkX + RegionChunks / 2; cx++)
            for (var cz = CenterChunkZ - RegionChunks / 2; cz < CenterChunkZ + RegionChunks / 2; cz++)
            {
                var column = TerrainGenerator.Compute(cx, cz);
                Columns.Add((cx, cz, column));
                _byChunk[(cx, cz)] = column;
            }
            int x0 = (CenterChunkX - RegionChunks / 2) * Chunk.Size, z0 = (CenterChunkZ - RegionChunks / 2) * Chunk.Size;
            int x1 = x0 + RegionChunks * Chunk.Size - 1, z1 = z0 + RegionChunks * Chunk.Size - 1;
            // Only the sets wholly inside, so every column a test reads round them is in the region
            var margin = 4;
            ScorchForms.SetsMeeting(x0, z0, x1, z1, Sets);
            Sets.RemoveAll(s => s.Box.MinX < x0 + margin || s.Box.MinZ < z0 + margin || s.Box.MaxX > x1 - margin
                                || s.Box.MaxZ > z1 - margin);
            Sets.Sort((a, b) => (a.Box.MinX, a.Box.MinZ).CompareTo((b.Box.MinX, b.Box.MinZ)));
        }

        internal static Region Get()
        {
            if (_instance is { } region && WorldSeed.Value == Seed) return region;
            return _instance = new Region();
        }

        internal (ColumnData Column, int Index) At(int x, int z)
        {
            var key = (x >> Chunk.SizeShift, z >> Chunk.SizeShift);
            if (!_byChunk.TryGetValue(key, out var column)) _byChunk[key] = column = TerrainGenerator.Compute(key.Item1, key.Item2);
            return (column, ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask));
        }

        internal bool Solid(int x, int y, int z)
        {
            var (column, i) = At(x, z);
            return column.IsFilledSolid(i, y);
        }

        // The fully scorched point nearest the province's known deep stretch of the default seed's map, searched on a
        // coarse grid so a retune of the province moves the region with it
        private static (float, float) FindScorchedPoint()
        {
            for (var ring = 0; ring <= 40; ring++)
            for (var dx = -ring; dx <= ring; dx++)
            for (var dz = -ring; dz <= ring; dz++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring) continue;
                float x = -6000 + dx * 200, z = 10500 + dz * 200;
                if (ScorchStrength.At(x, z) < 1f) continue;
                // The whole region round it scorched at its corners too
                const int half = RegionChunks * Chunk.Size / 2 - 32;
                if (ScorchStrength.At(x - half, z - half) < 1f || ScorchStrength.At(x + half, z + half) < 1f
                    || ScorchStrength.At(x - half, z + half) < 1f || ScorchStrength.At(x + half, z - half) < 1f) continue;
                return (x, z);
            }
            throw new InvalidOperationException("no fully scorched region near the province's deep stretch");
        }
    }
}
