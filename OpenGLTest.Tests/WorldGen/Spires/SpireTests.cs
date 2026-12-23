using System;
using System.Collections.Generic;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Funky;
using VoxelEngine.WorldGen.Spires;
using VoxelEngine.WorldGen.Water;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Spires;

/// <summary>
/// The funky spires (<see cref="SpireSites"/>, <see cref="SpireColumns"/>) and the falls a cluster by water pours off
/// its horn (<see cref="SpireFalls"/>): rare clusters in grassland and hill country wherever the land allows, a fall
/// only where a river or lake really lies near, landing in that water from a spring sealed in the horn's tip and
/// already settled, and the forms folded into the columns the same way from every chunk.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SpireTests : IDisposable
{
    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    private const int ScanCells = 16;

    [Fact]
    public void ClustersAreRareAndStandInGrasslandOrHillCountry()
    {
        var clusters = Clusters();
        long covered = 0;
        foreach (var (_, cluster) in clusters)
        {
            covered += (long)(cluster.MaxX - cluster.MinX + 1) * (cluster.MaxZ - cluster.MinZ + 1);
            Assert.True(TerrainGenerator.BiomeAt(cluster.CenterX, cluster.CenterZ) is Biome.Forest or Biome.Steppe
                or Biome.Savanna, $"cluster at ({cluster.CenterX}, {cluster.CenterZ})");
            Assert.True(TerrainGenerator.ColdWeight(cluster.CenterX, cluster.CenterZ)
                        < WorldGenerationConfig.SnowColdThreshold);
            var r = SpireConfig.SpawnClearRadius;
            Assert.True(cluster.CenterX * cluster.CenterX + cluster.CenterZ * cluster.CenterZ >= r * r);
        }
        // Rare: the clusters' whole boxes cover a small share of the land scanned
        var scanned = (double)(2 * ScanCells * SpireConfig.ClusterCellBlocks) * (2 * ScanCells * SpireConfig.ClusterCellBlocks);
        Assert.True(covered / scanned < 0.02, $"spire boxes cover {covered / scanned:P2} of the land");
    }

    [Fact]
    public void OnlyAClusterByARiverOrLakeHasAFall()
    {
        var dry = 0;
        var falls = 0;
        foreach (var (cell, cluster) in Clusters())
        {
            var fall = SpireFalls.FallAt(cell.X, cell.Z);
            if (fall.Accepted) falls++;
            if (SpireSites.TryNearestWater(cluster.CenterX, cluster.CenterZ, new WaterfallProbe(), out _, out _)) continue;
            dry++;
            Assert.False(cluster.HasFall, $"cluster at ({cluster.CenterX}, {cluster.CenterZ}) has no water near");
            Assert.False(fall.Accepted);
        }
        Assert.True(dry > 0, "no cluster away from water to check");
        Assert.True(falls > 0, "no cluster by water has a fall");
    }

    [Fact]
    public void EveryLaneFallsFromASealedSpringInTheHornIntoItsWater()
    {
        foreach (var site in Falls(4))
        {
            var world = new GeneratedCells();
            for (var lane = 0; lane < site.Width; lane++)
            {
                var (sx, sz) = site.At(0, lane);
                var (fx, fz) = site.At(1, lane);
                var where = $"spire fall at ({sx},{sz}) lane {lane}";
                Assert.True(world.IsWater(sx, site.SpringY, sz, out var spring), where);
                Assert.True(FluidState.IsSource(spring), where);
                Assert.True(world.IsWater(fx, site.SpringY, fz, out var lip), where);
                Assert.Equal(FluidState.Flowing(1), lip);
                for (var y = site.Level + 1; y < site.SpringY; y++)
                {
                    Assert.True(world.IsWater(fx, y, fz, out var falling), $"{where} y {y}");
                    Assert.True(FluidState.IsFalling(falling), $"{where} y {y}");
                }
                Assert.True(world.IsWater(fx, site.Level, fz, out _), $"{where}: no water at the foot");
                var (bx, bz) = site.At(-1, lane);
                Assert.True(world.IsSolid(bx, site.SpringY, bz), $"{where}: open behind");
                Assert.True(world.IsSolid(sx, site.SpringY - 1, sz), $"{where}: open under");
                Assert.True(world.IsSolid(sx, site.SpringY + 1, sz), $"{where}: open over");
            }
            foreach (var side in new[] { -1, site.Width })
            {
                var (x, z) = site.At(0, side);
                Assert.True(world.IsSolid(x, site.SpringY, z), $"spire fall at ({site.SpringX},{site.SpringZ}): open beside");
            }
        }
    }

    [Fact]
    public void TheFallPoursOffAnOverhang()
    {
        // Under the spring's sill the horn's tip column is open: the fall leaves the rock at an overhang, not a cliff
        foreach (var site in Falls(4))
        {
            var world = new GeneratedCells();
            var open = false;
            for (var y = site.Level + 1; y < site.SpringY - 2 && !open; y++)
                open = !world.IsSolid(site.SpringX, y, site.SpringZ);
            Assert.True(open, $"spire fall at ({site.SpringX},{site.SpringZ}) pours down a wall");
        }
    }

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

    [Fact]
    public void WaterKeepsItsColumnsUnderAnOverhang()
    {
        foreach (var (_, cluster) in Clusters(4))
        foreach (var (cx, cz) in ChunkColumns(cluster))
        {
            var column = TerrainGenerator.Compute(cx, cz);
            for (var i = 0; i < Chunk.Size * Chunk.Size; i++)
            {
                if (column.Bed[i] >= column.WaterLevel[i]) continue;
                for (var y = column.Bed[i] + 1; y <= column.WaterLevel[i] + SpireConfig.WaterHeadroom; y++)
                    Assert.False(column.IsFilledSolid(i, y), $"a spire fills water at chunk ({cx},{cz}) column {i} y {y}");
            }
        }
    }

    [Fact]
    public void SpireColumnsRaiseTheirHeightToTheirTopAndAreAFunctionOfTheSeed()
    {
        var (_, cluster) = Clusters(1)[0];
        foreach (var (cx, cz) in ChunkColumns(cluster))
        {
            var first = TerrainGenerator.Compute(cx, cz);
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var second = TerrainGenerator.Compute(cx, cz);
            Assert.Equal(first.Heights, second.Heights);
            if (first.Funky is null)
            {
                Assert.Null(second.Funky);
                continue;
            }
            Assert.Equal(first.Funky.Solid, second.Funky!.Solid);
            Assert.Equal(first.Funky.Base, second.Funky.Base);
            for (var i = 0; i < first.Heights.Length; i++)
                if (first.Funky.Solid[i] != UInt128.Zero)
                    Assert.Equal(FunkyColumns.TopOf(first.Funky.Base[i], first.Funky.Solid[i]), first.Heights[i]);
        }
    }

    [Fact]
    public void ClustersAndFallsAreAFunctionOfTheSeed()
    {
        var first = Falls(int.MaxValue);
        var forms = new List<SweptForm>();
        foreach (var (_, c) in Clusters()) forms.AddRange(c.Forms);
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        Assert.Equal(first, Falls(int.MaxValue));
        var again = new List<SweptForm>();
        foreach (var (_, c) in Clusters()) again.AddRange(c.Forms);
        Assert.Equal(forms, again);
    }

    [Fact]
    public void ALegacyWorldHasNoSpires()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
        for (var gx = -ScanCells; gx < ScanCells; gx++)
        for (var gz = -ScanCells; gz < ScanCells; gz++)
        {
            Assert.False(SpireSites.ClusterAt(gx, gz).Accepted);
            Assert.False(SpireFalls.FallAt(gx, gz).Accepted);
        }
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
