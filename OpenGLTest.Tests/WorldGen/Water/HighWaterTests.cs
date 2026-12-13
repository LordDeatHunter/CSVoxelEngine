using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Water;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Water;

/// <summary>
/// Inland water above the sea level (<see cref="HighRivers"/>, <see cref="WaterSeal"/>, <see cref="ElevatedWaterSeal"/>,
/// <see cref="RiverFalls"/>): rivers and lakes stand at their own level, step down only at sealed sills, meet the sea at
/// the sea level, and every raised surface is already what the fluid simulation settles into.
/// </summary>
[Collection("Worldgen seed")]
public sealed class HighWaterTests : IDisposable
{
    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    private static readonly (int X, int Z)[] Neighbors = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    // Fall cells scanned for sites, around the origin
    private const int FallScan = 24;

    [Fact]
    public void RiversStandAboveTheSeaLevelInRaisedLand()
    {
        Dynamic();
        var raised = 0;
        var highest = int.MinValue;
        foreach (var site in Falls(int.MaxValue))
        {
            raised++;
            highest = Math.Max(highest, site.SpringY);
        }
        Assert.True(raised > 0, "no river steps anywhere near the origin");
        Assert.True(highest > WorldGenerationConfig.SeaLevel + 2 * HighWaterConfig.RiverStepBlocks,
            $"the highest step stands only at {highest}");
    }

    [Fact]
    public void TheLevelNeverRisesAsTheLandFallsAndStaysUnderIt()
    {
        var previous = int.MinValue;
        for (var reference = -40f; reference < 200f; reference += 0.25f)
        {
            var level = HighRivers.LevelFor(reference);
            Assert.True(level >= previous, $"the level rose from {previous} to {level} below reference {reference}");
            Assert.True(level >= WorldGenerationConfig.SeaLevel);
            if (level > WorldGenerationConfig.SeaLevel)
                Assert.True(level <= reference - HighWaterConfig.RiverLevelMargin, $"level {level} over reference {reference}");
            Assert.Equal(0, (level - WorldGenerationConfig.SeaLevel) % HighWaterConfig.RiverStepBlocks);
            previous = level;
        }
    }

    [Fact]
    public void AdjacentWetColumnsShareOneLevelAcrossChunkSeams()
    {
        Dynamic();
        var checkedPairs = 0;
        foreach (var site in Falls(3))
        {
            var (cx, cz) = (site.SpringX >> Chunk.SizeShift, site.SpringZ >> Chunk.SizeShift);
            var columns = new Dictionary<(int, int), ColumnData>();
            ColumnData At(int x, int z)
            {
                var key = (x >> Chunk.SizeShift, z >> Chunk.SizeShift);
                if (!columns.TryGetValue(key, out var c)) columns[key] = c = TerrainGenerator.Compute(key.Item1, key.Item2);
                return c;
            }
            static int Index(int x, int z) => ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);

            for (var x = (cx - 1) * Chunk.Size; x < (cx + 2) * Chunk.Size; x++)
            for (var z = (cz - 1) * Chunk.Size; z < (cz + 2) * Chunk.Size; z++)
            {
                var a = At(x, z);
                var ia = Index(x, z);
                if (a.Bed[ia] >= a.WaterLevel[ia] || a.WaterLevel[ia] <= WorldGenerationConfig.SeaLevel) continue;
                foreach (var (dx, dz) in new[] { (1, 0), (0, 1) })
                {
                    var b = At(x + dx, z + dz);
                    var ib = Index(x + dx, z + dz);
                    if (b.Bed[ib] >= b.WaterLevel[ib])
                    {
                        // A dry neighbor stands at least at the raised level beside it
                        Assert.True(b.Heights[ib] >= a.WaterLevel[ia],
                            $"({x + dx},{z + dz}) stands at {b.Heights[ib]} beside water at {a.WaterLevel[ia]}");
                        continue;
                    }
                    checkedPairs++;
                    Assert.True(a.WaterLevel[ia] == b.WaterLevel[ib],
                        $"water at {a.WaterLevel[ia]} in ({x},{z}) touches water at {b.WaterLevel[ib]} in ({x + dx},{z + dz})");
                }
            }
        }
        Assert.True(checkedPairs > 0, "no raised water pairs were checked");
    }

    [Fact]
    public void RaisedWaterStaysPutWhenTheSimulationWakesIt()
    {
        Dynamic();
        foreach (var site in Falls(2))
        {
            var world = new GeneratedCells();
            // The fall and the river round it: a chunk either way of the step
            var (minX, minZ, maxX, maxZ) = site.Box;
            minX -= Chunk.Size;
            minZ -= Chunk.Size;
            maxX += Chunk.Size;
            maxZ += Chunk.Size;
            int minY = site.Level - Chunk.Size, maxY = site.SpringY + 2;
            var before = new Dictionary<(int, int, int), (ushort, byte)>();
            for (var x = minX - 1; x <= maxX + 1; x++)
            for (var z = minZ - 1; z <= maxZ + 1; z++)
            for (var y = minY - 1; y <= maxY + 1; y++)
                before[(x, y, z)] = world.Cell(x, y, z);

            var fluids = new FluidManager();
            var scheduled = 0;
            foreach (var ((x, y, z), (id, _)) in before)
            {
                if (x < minX || x > maxX || z < minZ || z > maxZ || y < minY || y > maxY) continue;
                if (!BlockType.IsFluid(id) || y <= WorldGenerationConfig.SeaLevel) continue;
                fluids.ScheduleAround(x, y, z);
                scheduled++;
            }
            Assert.True(scheduled > 0);
            var drops = new DropManager();
            for (var tick = 0; tick < 24; tick++) fluids.Update(1f, world.Manager, drops);

            foreach (var ((x, y, z), cell) in before)
                Assert.True(cell == world.Cell(x, y, z),
                    $"step at ({site.SpringX},{site.SpringZ}): ({x},{y},{z}) went from {cell} to {world.Cell(x, y, z)}");
        }
    }

    [Fact]
    public void EveryStepFallPoursFromTheUpperLevelIntoTheLower()
    {
        Dynamic();
        foreach (var site in Falls(4))
        {
            Assert.True(site.SpringY - site.Level >= HighWaterConfig.FallMinDrop);
            Assert.Equal(site.SpringY, HighRivers.LevelAt(site.SpringX, site.SpringZ));
            var world = new GeneratedCells();
            for (var lane = 0; lane < site.Width; lane++)
            {
                var (sx, sz) = site.At(0, lane);
                var (fx, fz) = site.At(1, lane);
                Assert.True(world.IsWater(sx, site.SpringY, sz, out var spring) && FluidState.IsSource(spring));
                Assert.True(world.IsWater(fx, site.SpringY, fz, out var lip) && lip == FluidState.Flowing(1));
                for (var y = site.Level + 1; y < site.SpringY; y++)
                    Assert.True(world.IsWater(fx, y, fz, out var falling) && FluidState.IsFalling(falling));
                Assert.True(world.IsWater(fx, site.Level, fz, out _), "no pool at the foot");
            }
        }
    }

    [Fact]
    public void AStreamedStepReachesAClientCellForCell()
    {
        Dynamic();
        var site = Falls(1)[0];
        var (fx, fz) = site.At(1, 0);
        var key = new Vector3(fx >> Chunk.SizeShift, site.SpringY >> Chunk.SizeShift, fz >> Chunk.SizeShift);
        var chunk = new Chunk(null!, key, generateBlockData: false);
        ChunkTerrainFill.GenerateBlockData(chunk);
        int cx = (int)key.X, cy = (int)key.Y, cz = (int)key.Z;
        var sent = ChunkNetCodec.Encode(WireCellState.ResolveChunk(chunk.CaptureForNetwork(), cx, cy, cz));
        var received = ChunkNetCodec.Decode(sent);
        Assert.Equal(chunk.CaptureForNetwork().Storage.ToDense(), received.Storage.ToDense());
        for (var i = 0; i < Chunk.BlockCount; i++)
            if (BlockType.IsFluid(received.Storage.Get(i)))
                Assert.Equal(chunk.StateArray?[i] ?? 0, received.State?[i] ?? 0);
    }

    [Fact]
    public void TheRaisedWaterIsAFunctionOfTheSeed()
    {
        Dynamic();
        var site = Falls(1)[0];
        var (cx, cz) = (site.SpringX >> Chunk.SizeShift, site.SpringZ >> Chunk.SizeShift);
        var first = TerrainGenerator.Compute(cx, cz);
        Dynamic();
        var second = TerrainGenerator.Compute(cx, cz);
        Assert.Equal(first.Heights, second.Heights);
        Assert.Equal(first.WaterLevel, second.WaterLevel);
        Assert.Equal(new List<WaterfallSite>(Falls(int.MaxValue)), FallsNoReset());
    }

    [Fact]
    public void ALegacyWorldKeepsItsRiversAtTheSeaLevel()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
        for (var x = -4096; x <= 4096; x += 97)
        for (var z = -4096; z <= 4096; z += 89)
            Assert.Equal(WorldGenerationConfig.SeaLevel, HighRivers.LevelAt(x, z));
        Assert.False(RiverFalls.SiteAt(3, 3).Accepted);
    }

    private static void Dynamic()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    /// <summary>The first <paramref name="count"/> river falls of the default Dynamic world near the origin (asserts there
    /// is one, so a rule test never passes on an empty world).</summary>
    private static List<WaterfallSite> Falls(int count)
    {
        Dynamic();
        var sites = FallsNoReset(count);
        Assert.NotEmpty(sites);
        return sites;
    }

    private static List<WaterfallSite> FallsNoReset(int count = int.MaxValue)
    {
        var sites = new List<WaterfallSite>();
        for (var gx = -FallScan; gx < FallScan && sites.Count < count; gx++)
        for (var gz = -FallScan; gz < FallScan && sites.Count < count; gz++)
        {
            var site = RiverFalls.SiteAt(gx, gz);
            if (site.Accepted) sites.Add(site);
        }
        return sites;
    }
}
