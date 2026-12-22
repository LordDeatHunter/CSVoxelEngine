using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Desert;
using VoxelEngine.WorldGen.Features;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Desert;

/// <summary>
/// The Dynamic desert's life zones (<see cref="DesertZones"/>): a pure field that splits the desert into dead
/// sand where nothing grows and lively stretches of ground cover on red sand, the dune ridges of the dead sand,
/// and the skeletons lying on it.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class DesertZonesTests : IDisposable
{
    // A desert on the default seed holding dead sand, a sand sea, plain desert and lively stretches
    private const int AreaX = -8000;
    private const int AreaZ = 2400;
    private const int AreaRadius = 1600;

    public DesertZonesTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    private static IEnumerable<(int X, int Z)> DesertColumns(int step)
    {
        for (var x = AreaX - AreaRadius; x <= AreaX + AreaRadius; x += step)
        for (var z = AreaZ - AreaRadius; z <= AreaZ + AreaRadius; z += step)
            if (TerrainGenerator.BiomeAt(x, z) == Biome.Desert)
                yield return (x, z);
    }

    [Fact]
    public void TheDesertHoldsDeadPlainAndLivelyZones()
    {
        var lives = DesertColumns(48).Select(c => DesertZones.Life(c.X, c.Z)).ToArray();
        Assert.Contains(lives, DesertZones.IsDead);
        Assert.Contains(lives, l => !DesertZones.IsDead(l) && DesertZones.LivelyShare(l) == 0f);
        Assert.Contains(lives, l => DesertZones.LivelyShare(l) >= 1f);
    }

    [Fact]
    public void TheZonesAreAPureFunctionOfPositionAndSeed()
    {
        var columns = DesertColumns(160).ToArray();
        var first = columns.Select(c => DesertZones.Life(c.X, c.Z)).ToArray();
        var red = columns.Select(c => DesertZones.RedGroundAt(c.X, c.Z)).ToArray();
        WorldSeed.Apply(4242, WorldGenProfile.Dynamic);
        var other = columns.Select(c => DesertZones.LifeField(c.X, c.Z)).ToArray();
        WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
        Assert.Equal(first, columns.Select(c => DesertZones.Life(c.X, c.Z)).ToArray());
        Assert.Equal(red, columns.Select(c => DesertZones.RedGroundAt(c.X, c.Z)).ToArray());
        Assert.NotEqual(columns.Select(c => DesertZones.LifeField(c.X, c.Z)).ToArray(), other);
    }

    [Fact]
    public void TheSharesRiseWithLifeAndDeadSandGrowsNothing()
    {
        var last = (Flora: 0f, Lively: 0f, Tree: 0f);
        for (var life = 0f; life <= 1f; life += 0.01f)
        {
            var now = (DesertZones.FloraShare(life), DesertZones.LivelyShare(life), DesertZones.TreeShare(life));
            Assert.True(now.Item1 >= last.Flora && now.Item2 >= last.Lively && now.Item3 >= last.Tree, $"a share fell at life {life}");
            if (DesertZones.IsDead(life)) Assert.Equal((0f, 0f), (now.Item1, now.Item3));
            last = now;
        }
        Assert.Equal(1f, DesertZones.TreeShare(1f));
    }

    [Fact]
    public void ASandSeaIsDead()
    {
        // Wherever the sand sea is as strong as its hard core's threshold, life is gone
        var cores = 0;
        foreach (var (x, z) in DesertColumns(32))
        {
            TerrainGenerator.BiomeWeights(x, z, out _, out var desertWeight);
            if (TerrainErg.Weight(x, z, desertWeight) < WorldGenerationConfig.ErgCoreThreshold) continue;
            cores++;
            Assert.Equal(0f, DesertZones.Life(x, z));
        }
        Assert.True(cores > 0, "the area holds no sand-sea core");
    }

    [Fact]
    public void DeadSandCarriesNoPlantButStillBones()
    {
        var dead = 0;
        var bones = 0;
        foreach (var (x0, z0) in DesertColumns(96))
        for (var dx = 0; dx < 24; dx++)
        {
            var x = x0 + dx;
            if (!DesertZones.IsDead(DesertZones.Life(x, z0))) continue;
            dead++;
            Assert.Equal(BlockType.Air, DesertFloraGenerator.CandidateAt(x, z0));
            Assert.False(DesertFloraGenerator.BlossomsAt(x, z0));
            Assert.False(FoliageGenerator.TryGetDeadShrubOn(TerrainGenerator.SandBlock, x, z0));
            if (DesertFloraGenerator.BonesAt(x, z0) != BlockType.Air) bones++;
        }
        Assert.True(dead > 1000, $"only {dead} dead columns sampled");
        Assert.True(bones > 0, "the dead sand holds no bones at all");
    }

    [Fact]
    public void TheLivelyCoverGrowsOnlyInALivelyStretch()
    {
        var clumpKinds = new[] { DesertFloraGenerator.SmallCactusBlock, DesertFloraGenerator.DesertFlowerBlock };
        var seen = new HashSet<ushort>();
        foreach (var (x0, z0) in DesertColumns(64))
        for (var dz = 0; dz < 16; dz++)
        {
            var z = z0 + dz;
            var plant = DesertFloraGenerator.CandidateAt(x0, z);
            if (plant == BlockType.Air) continue;
            seen.Add(plant);
            if (clumpKinds.Contains(plant)) continue;
            Assert.True(DesertZones.LivelyShare(DesertZones.Life(x0, z)) > 0f,
                $"{SaveNames.NameOf(plant)} at {x0},{z} outside a lively stretch");
        }
        foreach (var kind in new[] { DesertFloraGenerator.DryGrassBlock, DesertFloraGenerator.ShrubBlock,
                     DesertFloraGenerator.BarrelCactusBlock, DesertFloraGenerator.AgaveBlock })
            Assert.Contains(kind, seen);
        Assert.True(DesertFloraGenerator.WildflowerBlocks.Count(seen.Contains) >= 2, "the wildflowers come in one color only");
    }

    [Fact]
    public void AWildflowerPatchIsOneColor()
    {
        // Neighbors almost always share their patch's color; the area still shows every color
        var same = 0;
        var total = 0;
        var colors = new HashSet<ushort>();
        for (var x = -4000; x < -3000; x += 7)
        for (var z = 500; z < 1500; z += 11)
        {
            var c = DesertFloraGenerator.WildflowerAt(x, z);
            colors.Add(c);
            total++;
            if (c == DesertFloraGenerator.WildflowerAt(x + 1, z)) same++;
        }
        Assert.True(same > total * 0.85f, $"{same} of {total} neighbors share a color");
        Assert.Equal(DesertFloraGenerator.WildflowerBlocks.Length, colors.Count);
    }

    [Fact]
    public void ADesertPlantStandsOnSandOrRedSandOnly()
    {
        Assert.True(DesertFloraGenerator.IsGround(TerrainGenerator.SandBlock));
        Assert.True(DesertFloraGenerator.IsGround(TerrainGenerator.RedSandBlock));
        Assert.False(DesertFloraGenerator.IsGround(ContentRegistry.RequireBlock("stone").Id));
        Assert.False(DesertFloraGenerator.IsGround(ContentRegistry.RequireBlock("sandstone").Id));

        // A lively column's plant over prepared red sand, and none over stone
        var (x, z) = DesertColumns(32).SelectMany(c => Enumerable.Range(0, 16).Select(d => (c.X + d, c.Z)))
            .First(c => DesertFloraGenerator.CandidateAt(c.Item1, c.Item2) is var p && p != BlockType.Air
                        && !TerrainGenerator.IsWaterColumn(c.Item1, c.Item2, 100));
        foreach (var (ground, grows) in new[] { (TerrainGenerator.RedSandBlock, true), (ContentRegistry.RequireBlock("stone").Id, false) })
        {
            var column = FlatDesertColumn(100);
            var blocks = new ushort[Chunk.BlockCount];
            var y0 = 100 & ~Chunk.SizeMask;
            blocks[Chunk.Idx(x & Chunk.SizeMask, 100 - y0, z & Chunk.SizeMask)] = ground;
            DesertFloraGenerator.Stamp(blocks, column, x & ~Chunk.SizeMask, y0, z & ~Chunk.SizeMask);
            var plant = blocks[Chunk.Idx(x & Chunk.SizeMask, 101 - y0, z & Chunk.SizeMask)];
            Assert.Equal(grows, plant != BlockType.Air);
        }
    }

    [Fact]
    public void RedGroundLiesOnlyOnLivingDesertAndNeverOnLegacy()
    {
        var red = 0;
        foreach (var (x, z) in DesertColumns(24))
        {
            if (!DesertZones.RedGroundAt(x, z)) continue;
            red++;
            Assert.False(DesertZones.IsDead(DesertZones.Life(x, z)));
        }
        Assert.True(red > 0, "no red ground in the area");
        WorldSeed.Apply(1337, WorldGenProfile.Legacy);
        Assert.DoesNotContain(DesertColumns(200), c => DesertZones.RedGroundAt(c.X, c.Z));
    }

    [Fact]
    public void ADuneRisesSlowlyToASharpBrinkAndDropsSteeply()
    {
        foreach (var stoss in new[] { DesertConfig.RidgeStossShare, WorldGenerationConfig.ErgStossShare })
        {
            Assert.Equal(0f, DesertZones.DuneProfile(0f, stoss));
            Assert.Equal(1f, DesertZones.DuneProfile(stoss, stoss), 4);
            var rise = DesertZones.DuneProfile(stoss * 0.5f, stoss) / (stoss * 0.5f);
            var nearBrink = (1f - DesertZones.DuneProfile(stoss * 0.95f, stoss)) / (stoss * 0.05f);
            var lee = (1f - DesertZones.DuneProfile(stoss + (1f - stoss) * 0.5f, stoss)) / ((1f - stoss) * 0.5f);
            Assert.True(nearBrink > rise, "the windward side does not steepen toward the brink");
            Assert.True(lee > nearBrink, "the slip face is no steeper than the windward side");
        }
    }

    [Fact]
    public void TheRidgesLeaveTheDesertEdgeTheLivelyStretchesAndLegacyUntouched()
    {
        foreach (var (x, z) in DesertColumns(40))
        {
            Assert.Equal(0f, DesertZones.RidgeDelta(x, z, DesertConfig.RidgeDesertStart, 0f));
            Assert.Equal(0f, DesertZones.RidgeDelta(x, z, 1f, 1f));
            if (DesertZones.LifeField(x, z) >= DesertConfig.RidgeLifeEnd)
                Assert.Equal(0f, DesertZones.RidgeDelta(x, z, 1f, 0f));
        }
        Assert.Contains(DesertColumns(40), c => MathF.Abs(DesertZones.RidgeDelta(c.X, c.Z, 1f, 0f)) > 1f);
        WorldSeed.Apply(1337, WorldGenProfile.Legacy);
        Assert.All(DesertColumns(200), c => Assert.Equal(0f, DesertZones.RidgeDelta(c.X, c.Z, 1f, 0f)));
    }

    [Fact]
    public void ASkeletonLiesWholeOnDeadDesertSandWithinItsReachAndBand()
    {
        var shift = DesertConfig.SkeletonCellShift;
        var found = 0;
        for (var cx = (AreaX - AreaRadius) >> shift; cx <= (AreaX + AreaRadius) >> shift; cx++)
        for (var cz = (AreaZ - AreaRadius) >> shift; cz <= (AreaZ + AreaRadius) >> shift; cz++)
        {
            if (!DesertSkeletons.TryGetSite(cx, cz, out var s)) continue;
            found++;
            Assert.True(DesertZones.IsDead(DesertZones.Life(s.X, s.Z)));
            var cells = DesertSkeletons.Cells(s).ToArray();
            Assert.Contains(cells, c => c.Block == ContentRegistry.RequireBlock("bleached_skull").Id);
            // The band, fed the tallest ground under the skeleton (a lower bound on the neighborhood's), holds every cell
            var tallest = cells.Max(c => GroundAt(c.X, c.Z));
            foreach (var (x, y, z, _) in cells)
            {
                Assert.InRange(Math.Abs(x - s.X), 0, DesertSkeletons.Reach);
                Assert.InRange(Math.Abs(z - s.Z), 0, DesertSkeletons.Reach);
                Assert.True(DesertSkeletons.WriteBand(tallest).Contains(y), $"cell y {y} over tallest ground {tallest}");
            }
            // Every bone lies on its column's ground or touches another bone by a face: none floats
            var set = cells.Select(c => (c.X, c.Y, c.Z)).ToHashSet();
            foreach (var (x, y, z, _) in cells)
                Assert.True(y == GroundAt(x, z) + 1
                    || new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) }
                        .Any(d => set.Contains((x + d.Item1, y + d.Item2, z + d.Item3))),
                    $"a loose bone at {x},{y},{z}");
            Assert.True(DesertSkeletons.TryGetSite(cx, cz, out var again) && again == s);
        }
        Assert.True(found > 0, "the area holds no skeleton");
        WorldSeed.Apply(1337, WorldGenProfile.Legacy);
        Assert.False(DesertSkeletons.TryGetCandidate(0, 0, out _) || DesertSkeletons.TryGetCandidate(-60, 20, out _));
    }

    [Fact]
    public void ACactusNeverStandsOnDeadSand()
    {
        var cacti = 0;
        foreach (var (x0, z0) in DesertColumns(96))
        for (var d = 0; d < 32; d++)
        {
            var (x, z) = (x0 + d, z0);
            if (!TreeGenerator.TryGetSite(x, z, out var species, out _) || species.Worldgen is not { DesertLife: > 0f }) continue;
            cacti++;
            Assert.False(DesertZones.IsDead(DesertZones.Life(x, z)), $"a desert-life tree on dead sand at {x},{z}");
        }
        Assert.True(cacti > 0, "no desert tree in the area");
    }

    [Fact]
    public void TheSandwormSwimsThroughRedSandToo() =>
        Assert.True(SandwormGround.IsSand(TerrainGenerator.RedSandBlock));

    private static int GroundAt(int x, int z) =>
        ColumnCache.GetHeights(x >> Chunk.SizeShift, z >> Chunk.SizeShift)
            [((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)];

    private static ColumnData FlatDesertColumn(int height)
    {
        var cellCount = Chunk.Size * Chunk.Size;
        var heights = new int[cellCount];
        Array.Fill(heights, height);
        var biomes = new Biome[cellCount];
        Array.Fill(biomes, Biome.Desert);
        return new ColumnData(heights, new byte[cellCount], new float[cellCount], new float[cellCount], biomes);
    }
}
