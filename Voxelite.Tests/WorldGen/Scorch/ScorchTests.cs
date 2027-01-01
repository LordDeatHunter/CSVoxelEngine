using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Scorch;
using VoxelEngine.WorldGen.Shapes;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Scorch;

/// <summary>The shattered scorchlands (<see cref="ScorchRelief"/>, <see cref="ScorchForms"/>, <see
/// cref="ScorchColumns"/>).</summary>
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

    private static (float X, float Z) World(int chunkX, int chunkZ, int index) =>
        (chunkX * Chunk.Size + (index >> Chunk.SizeShift), chunkZ * Chunk.Size + (index & Chunk.SizeMask));

    private static IEnumerable<ISolidShape> Shapes(ScorchFormSet set) =>
        set.Shards.Cast<ISolidShape>().Concat(set.Slabs.Cast<ISolidShape>()).Concat(set.Rocks.Cast<ISolidShape>());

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
