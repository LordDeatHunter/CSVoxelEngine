using System;
using System.Collections.Generic;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Spires;
using VoxelEngine.WorldGen.Water;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Spires;

/// <summary>The funky spires (<see cref="SpireSites"/>, <see cref="SpireColumns"/>) and the falls a cluster by water
/// pours off its horn (<see cref="SpireFalls"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SpireTests : IDisposable
{
    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    private const int ScanCells = 16;

    [Fact]
    public void AGeneratedSpireFallIsAlreadySettled()
    {
        foreach (var site in Falls(2))
        {
            var world = new GeneratedCells();
            var (minX, minZ, maxX, maxZ) = site.Box;
            int minY = site.Level - 1, maxY = site.SpringY + 1;
            var before = new Dictionary<(int, int, int), (ushort, byte)>();
            for (var x = minX - 1; x <= maxX + 1; x++)
            for (var z = minZ - 1; z <= maxZ + 1; z++)
            for (var y = minY; y <= maxY; y++)
                before[(x, y, z)] = world.Cell(x, y, z);

            var fluids = new FluidManager();
            foreach (var ((x, y, z), (id, _)) in before)
                if (BlockType.IsFluid(id)) fluids.ScheduleAround(x, y, z);
            var drops = new DropManager();
            for (var tick = 0; tick < 20; tick++) fluids.Update(1f, world.Manager, drops);

            foreach (var ((x, y, z), cell) in before)
                Assert.True(cell == world.Cell(x, y, z),
                    $"spire fall at ({site.SpringX},{site.SpringZ}): ({x},{y},{z}) went from {cell} to {world.Cell(x, y, z)}");
        }
    }

    [Fact]
    public void ChunkSidesKeepEveryFormCellSoNeighborsMeetWithoutASeam()
    {
        // The cleanup never decides across a chunk side, so a side column holds every cell of the forms: the two
        // chunks either side of a border both show the forms' own shape there
        var checkedCells = 0;
        foreach (var (_, cluster) in Clusters(2))
        foreach (var (cx, cz) in ChunkColumns(cluster))
        {
            var column = TerrainGenerator.Compute(cx, cz);
            for (var i = 0; i < Chunk.Size * Chunk.Size; i++)
            {
                int lx = i >> Chunk.SizeShift, lz = i & Chunk.SizeMask;
                if (lx is > 0 and < Chunk.Size - 1 && lz is > 0 and < Chunk.Size - 1) continue;
                int x = cx * Chunk.Size + lx, z = cz * Chunk.Size + lz;
                var wet = column.Bed[i] < column.WaterLevel[i];
                var floor = wet ? column.WaterLevel[i] + SpireConfig.WaterHeadroom : int.MinValue;
                foreach (var form in cluster.Forms)
                {
                    if (!form.MayCover(x, z)) continue;
                    for (var y = Math.Max(floor + 1, form.BaseY - 20); y <= form.Top; y++)
                    {
                        if (!form.Contains(x, y, z)) continue;
                        checkedCells++;
                        Assert.True(column.IsFilledSolid(i, y), $"form cell ({x},{y},{z}) lost at a chunk side");
                    }
                }
            }
        }
        Assert.True(checkedCells > 0, "no form reaches a chunk side");
    }

    /// <summary>The accepted clusters of the default Dynamic world near the origin, at most <paramref name="count"/>
    /// (asserts there is at least one).</summary>
    private static List<((int X, int Z) Cell, SpireCluster Cluster)> Clusters(int count = int.MaxValue)
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        var clusters = new List<((int, int), SpireCluster)>();
        for (var gx = -ScanCells; gx < ScanCells && clusters.Count < count; gx++)
        for (var gz = -ScanCells; gz < ScanCells && clusters.Count < count; gz++)
        {
            var cluster = SpireSites.ClusterAt(gx, gz);
            if (cluster.Accepted) clusters.Add(((gx, gz), cluster));
        }
        Assert.NotEmpty(clusters);
        return clusters;
    }

    /// <summary>The first <paramref name="count"/> accepted spire falls (asserts there is at least one).</summary>
    private static List<WaterfallSite> Falls(int count)
    {
        var falls = new List<WaterfallSite>();
        foreach (var (cell, _) in Clusters())
        {
            if (falls.Count >= count) break;
            var fall = SpireFalls.FallAt(cell.X, cell.Z);
            if (fall.Accepted) falls.Add(fall);
        }
        Assert.NotEmpty(falls);
        return falls;
    }

    private static IEnumerable<(int X, int Z)> ChunkColumns(SpireCluster cluster)
    {
        for (var cx = cluster.MinX >> Chunk.SizeShift; cx <= cluster.MaxX >> Chunk.SizeShift; cx++)
        for (var cz = cluster.MinZ >> Chunk.SizeShift; cz <= cluster.MaxZ >> Chunk.SizeShift; cz++)
            yield return (cx, cz);
    }
}
