using System;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Features;
using VoxelEngine.WorldGen.Trees.Logics;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Trees;

/// <summary>The shipped tree species under <c>assets/data/trees</c>.</summary>
public sealed class TreeSpeciesContentTests
{
    public TreeSpeciesContentTests() => TestContent.EnsureLoaded();

    [Fact]
    public void EveryShippedSpeciesResolvesToRealContent()
    {
        foreach (var s in TreeSpeciesRegistry.All)
        {
            Assert.NotNull(BlockType.ById[s.WoodId]);
            Assert.False(BlockType.IsFluid(s.WoodId), s.Name);
            Assert.True(BlockType.IsTreeWood(s.WoodId), s.Name);
            if (s.HasLeaves)
                Assert.NotNull(BlockType.ById[s.LeavesId]);

            Assert.Same(GrowthLogicRegistry.Require(s.Logic.Name), s.Logic);
            foreach (var f in s.Features)
                Assert.Same(TreeFeatureRegistry.Require(f.Feature.Name), f.Feature);

            Assert.True(s.TipPx <= s.MaxPx, s.Name);
            Assert.True(s.MaturityStepsMin <= s.MaturityStepsMax, s.Name);

            if (s.Worldgen is not { } rules) continue;
            foreach (var biome in Enum.GetValues<Biome>())
            {
                var listed = rules.Biomes.Contains(biome);
                Assert.Equal(listed, rules.GrowsIn(biome));
            }
            Assert.All(rules.Biomes, b => Assert.True(Enum.IsDefined(b), s.Name));
        }
    }
}
