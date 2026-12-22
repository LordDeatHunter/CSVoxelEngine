using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Wetlands;
using Xunit;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>
/// The swamp and mangrove rules: the weights exist only in the Dynamic profile, a mangrove needs a coast, the shape is
/// the identity outside the wetlands and its pools stay shallow, the generated wetland columns hold no dry pit and no
/// deep pool, and a wading mangrove stands on roots that all reach the ground under the water.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class WetlandTests
{
    // Inside a swamp and a mangrove stand of the default seed's Dynamic world (found by a biome scan)
    private static readonly (int X, int Z)[] WetlandCores = [(-2232, 3000), (3960, 232)];

    public WetlandTests() => TestContent.EnsureLoaded();

    [Fact]
    public void TheLegacyProfileGrowsNoWetland()
    {
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
        foreach (var (x, z) in WetlandCores)
        {
            Wetland.Weights(x, z, 0f, 1f, 0.05f, out var swamp, out var mangrove);
            Assert.Equal(0f, swamp);
            Assert.Equal(0f, mangrove);
        }
    }

    [Fact]
    public void AMangroveNeedsACoastAndAColdClimateGrowsNoSwamp()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            for (var x = -4000; x <= 4000; x += 97)
            for (var z = -4000; z <= 4000; z += 89)
            {
                Wetland.Weights(x, z, 1f, 1f, 0f, out _, out var inland);
                Assert.Equal(0f, inland);
                Wetland.Weights(x, z, -1f, 1f, 0f, out var frozen, out _);
                Assert.Equal(0f, frozen);
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Fact]
    public void TheShapeIsTheIdentityOutsideTheWetlandsAndItsPoolsStayShallow()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            for (var x = -300; x <= 300; x += 7)
            for (var z = -300; z <= 300; z += 11)
            {
                var height = (x * 31 + z * 17) % 90 + 0.37f;
                Assert.Equal(height, Wetland.Shape(x, z, height, 0f, 0f));
                // Over land at or above the sea, any weight pulls the ground cell (the height truncated, as the
                // heightmap stores it) no deeper than the pools' limit
                var land = Math.Abs(height);
                Assert.True((int)Wetland.Shape(x, z, land, 1f, 0f) >= WorldGenerationConfig.SeaLevel - WetlandConfig.MaxPoolDepth);
                Assert.True((int)Wetland.Shape(x, z, land, 0f, 1f) >= WorldGenerationConfig.SeaLevel - WetlandConfig.MaxPoolDepth);
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Fact]
    public void GeneratedWetlandColumnsHoldNoDryPitAndNoDeepPool()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var wetland = 0;
            foreach (var (x, z) in WetlandCores)
            for (var cx = (x >> Chunk.SizeShift) - 4; cx <= (x >> Chunk.SizeShift) + 4; cx++)
            for (var cz = (z >> Chunk.SizeShift) - 4; cz <= (z >> Chunk.SizeShift) + 4; cz++)
            {
                var column = ColumnCache.Get(cx, cz);
                for (var i = 0; i < Chunk.Size * Chunk.Size; i++)
                {
                    if (!Wetland.IsWetland(column.Biomes[i])) continue;
                    wetland++;
                    var height = column.Heights[i];
                    var level = column.WaterLevel[i];
                    var where = $"({cx * Chunk.Size + (i >> Chunk.SizeShift)}, {cz * Chunk.Size + (i & Chunk.SizeMask)})";
                    if (height < WorldGenerationConfig.SeaLevel)
                        Assert.True(level >= WorldGenerationConfig.SeaLevel, $"dry pit at {where}: ground {height}, water {level}");
                    if (level == WorldGenerationConfig.SeaLevel)
                        Assert.True(level - height <= WetlandConfig.MaxPoolDepth, $"deep pool at {where}: ground {height}");
                }
            }
            Assert.True(wetland > 0, "the scanned cores hold no wetland column");
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(3, false)]
    [InlineData(2, true)]
    public void EveryMangroveRootEndsOnTheGround(int waterDepth, bool pitOnOneSide)
    {
        var species = TreeSpeciesRegistry.Require("mangrove");
        const int baseY = 40;
        var floor = baseY - 1 - waterDepth;
        // A pit far deeper than any root can reach east of the trunk: a root there must not grow
        var space = new VirtualTreeSpace((x, _) => pitOnOneSide && x >= 2 ? floor - 30 : floor);
        var props = 0;
        for (var seed = 1; seed <= 12; seed++)
        {
            var graph = TreeGrower.GrowToMaturity(species, 0, baseY, 0, space, seed);
            var hasChild = new HashSet<int>();
            for (var i = 0; i < graph.Count; i++)
                if (graph[i].Parent >= 0) hasChild.Add(graph[i].Parent);
            for (var i = 0; i < graph.Count; i++)
            {
                var n = graph[i];
                if (!n.IsFeature || hasChild.Contains(i)) continue;
                if (n.X != 0 || n.Z != 0) props++;
                // Each root's last cell stands on the ground: the cell under it is not free
                Assert.False(space.IsFree(n.X, n.Y - 1, n.Z), $"seed {seed}: root end {i} at ({n.X}, {n.Y}, {n.Z}) hangs");
            }
        }
        Assert.True(props > 0, "the mangrove grows no prop root");
    }

    [Theory]
    [InlineData("mangrove", "mangrove_log", "mangrove_leaves")]
    [InlineData("swamp_oak", "swamp_oak_log", "swamp_oak_leaves")]
    public void FellingAndLeafDecayResolveTheWetlandTreesOwnSpecies(string name, string log, string leaves)
    {
        var species = TreeSpeciesRegistry.Require(name);
        Assert.Same(species, TreeSpeciesRegistry.ForBlock(ContentRegistry.RequireBlock(log).Id));
        Assert.Same(species, TreeSpeciesRegistry.ForBlock(ContentRegistry.RequireBlock(leaves).Id));
    }
}
