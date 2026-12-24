using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>
/// The sticks worldgen lays on the ground: one mostly and two at most, on the soil trees stand in and never in a
/// pebble's or a flower's place, gathered under leafy trees and absent where none grow, the same whichever order the
/// chunks generate in, and only in a Dynamic world.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class StickGeneratorTests : IDisposable
{
    public StickGeneratorTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    /// <summary>Every generated stick pile of the 5x5 chunk columns round a wooded forest column, with the ground
    /// under it and its state.</summary>
    private static List<(int X, int Y, int Z, ushort Ground, byte State)> ForestPiles(bool reverse = false)
    {
        var (cx, cz) = TreeWorldgenFixture.FindForestTreeColumn();
        var cells = TreeWorldgenFixture.Generate(cx, cz, reverse, radius: 2);
        return cells.Where(c => c.Value.Block == StickGenerator.PileBlock)
            .Select(c => (c.Key.X, c.Key.Y, c.Key.Z, cells[(c.Key.X, c.Key.Y - 1, c.Key.Z)].Block, c.Value.State))
            .OrderBy(p => p.X).ThenBy(p => p.Z).ThenBy(p => p.Y)
            .ToList();
    }

    [Fact]
    public void ANaturalPileHoldsOneStickMostlyAndTwoAtMost()
    {
        int singles = 0, pairs = 0;
        for (var x = -300; x < 300; x += 3)
        for (var z = -300; z < 300; z += 3)
        {
            var count = StickGenerator.CountAt(x, z);
            Assert.InRange(count, 1, 2);
            if (count == 1) singles++;
            else pairs++;
        }
        Assert.True(pairs > 0, "some piles hold two sticks");
        Assert.True(singles > pairs, $"a lone stick ({singles}) must be commoner than a pair ({pairs})");

        // The generated cell reads back as the count the scatter drew, inside what the pile block can hold
        var pile = BlockType.ById[StickGenerator.PileBlock]!;
        Assert.All(ForestPiles(), p =>
        {
            var held = BranchPileGenerator.CountWithState(p.State, pile.StackMax);
            Assert.Equal(StickGenerator.CountAt(p.X, p.Z), held);
            Assert.InRange(held, 1, Math.Min(2, (int)pile.StackMax));
        });
    }

    [Fact]
    public void AForestFloorHoldsSticksOnTreeSoilAndNeverInAPebblesOrAFlowersPlace()
    {
        var piles = ForestPiles();
        Assert.NotEmpty(piles);
        Assert.All(piles, p =>
        {
            Assert.True(ContentRegistry.IsInTag(StickGenerator.GroundTag, p.Ground),
                $"the stick at ({p.X}, {p.Y}, {p.Z}) lies on {BlockType.ById[p.Ground]?.Name}");
            Assert.True(BlockType.IsSolid(p.Ground));
            Assert.Equal(TreeWorldgenFixture.HeightAt(p.X, p.Z) + 1, p.Y);
            Assert.Equal(BlockType.Air, PebbleGenerator.PileAt(p.X, p.Z, p.Ground));
            Assert.False(FlowerGenerator.ClaimsColumn(p.X, p.Z, TerrainGenerator.FloraBiomeAt(p.X, p.Z)));
            Assert.False(TerrainGenerator.IsWaterColumn(p.X, p.Z, p.Y - 1));
        });
    }

    [Fact]
    public void SticksGatherUnderLeafyTreesAndThinOutOnOpenGround()
    {
        var (cx, cz) = TreeWorldgenFixture.FindForestTreeColumn();
        int near = 0, nearSticks = 0, open = 0, openSticks = 0;
        for (var x = (cx - 5) * Chunk.Size; x < (cx + 5) * Chunk.Size; x++)
        for (var z = (cz - 5) * Chunk.Size; z < (cz + 5) * Chunk.Size; z++)
        {
            var sticks = StickGenerator.TryGetSticks(x, z, Biome.Forest, out _);
            if (StickGenerator.IsNearLeafyTree(x, z))
            {
                near++;
                if (sticks) nearSticks++;
            }
            else
            {
                open++;
                if (sticks) openSticks++;
            }
        }
        Assert.True(near > 0 && open > 0, "the area holds both wooded and open ground");
        Assert.True(openSticks > 0, "open forest ground keeps a thin litter");
        Assert.True((double)nearSticks / near > 2.0 * openSticks / open,
            $"sticks must gather under trees: {nearSticks}/{near} near against {openSticks}/{open} in the open");
    }

    [Theory]
    [InlineData(Biome.Desert)]
    [InlineData(Biome.Frozen)]
    [InlineData(Biome.Steppe)]
    [InlineData(Biome.Ocean)]
    [InlineData(Biome.Charred)]
    public void ATreelessBiomeKeepsNoSticksAwayFromALeafyTree(Biome biome)
    {
        for (var x = -400; x < 400; x++)
        for (var z = -400; z < 400; z += 3)
        {
            if (!StickGenerator.TryGetSticks(x, z, biome, out _)) continue;
            Assert.True(StickGenerator.IsNearLeafyTree(x, z), $"a stick lies in the open {biome} at ({x}, {z})");
        }
    }

    [Fact]
    public void ASavannaKeepsAThinnerLitterThanAForest()
    {
        int forest = 0, savanna = 0;
        for (var x = -600; x < 600; x++)
        for (var z = -600; z < 600; z += 2)
        {
            // The roll first: it rejects nearly every column before the tree search
            var inForest = StickGenerator.TryGetSticks(x, z, Biome.Forest, out _);
            var inSavanna = StickGenerator.TryGetSticks(x, z, Biome.Savanna, out _);
            if (!inForest && !inSavanna || StickGenerator.IsNearLeafyTree(x, z)) continue;
            if (inForest) forest++;
            if (inSavanna) savanna++;
        }
        Assert.True(savanna > 0, "a savanna keeps some litter");
        Assert.True(forest > savanna, $"a forest ({forest}) must keep more litter than a savanna ({savanna})");
    }

    [Fact]
    public void TheScatterIsTheSameWhicheverOrderTheChunksGenerateIn()
    {
        var forward = ForestPiles();
        Assert.NotEmpty(forward);
        Assert.Equal(forward, ForestPiles(reverse: true));
    }

    [Fact]
    public void ALegacyWorldKeepsItsFrozenGenerationWithoutSticks()
    {
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
        Assert.Empty(ForestPiles());
    }
}
