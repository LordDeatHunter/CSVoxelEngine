using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Interaction;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>
/// The cave floor crates' rules on hand-built chunks: a crate stands on the floor against a wall with air over it and
/// only where the way round it stays open, never in a corridor it would close or at a cave mouth; only the top crate
/// of a stack stands open; and the mix turns from supplies to tools and banded crates with depth.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CaveCratesTests
{
    private const int Size = Chunk.Size;
    private const int Chunks = 600;
    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;

    public CaveCratesTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    private static ColumnData Column(int height)
    {
        var heights = new int[Size * Size];
        Array.Fill(heights, height);
        var biomes = new Biome[Size * Size];
        Array.Fill(biomes, Biome.Forest);
        return new ColumnData(heights, new byte[Size * Size], new float[Size * Size], new float[Size * Size], biomes);
    }

    // A chunk of stone with one hollow: x and z from `from` to `to`, `high` cells over the floor at y = 4
    private static ushort[] Hollow(int fromX, int toX, int fromZ, int toZ, int high)
    {
        var blocks = new ushort[Chunk.BlockCount];
        Array.Fill(blocks, Id("stone"));
        for (var x = fromX; x <= toX; x++)
        for (var z = fromZ; z <= toZ; z++)
        for (var y = 4; y < 4 + high; y++)
            blocks[Chunk.Idx(x, y, z)] = BlockType.Air;
        return blocks;
    }

    private static bool IsCrate(ushort id) => Array.IndexOf(CaveCrates.Kinds, id) >= 0;

    // The crate cells of a stamped chunk in the order the pass wrote them
    private static IEnumerable<(int X, int Y, int Z)> Crates(ushort[] blocks)
    {
        for (var x = 0; x < Size; x++)
        for (var z = 0; z < Size; z++)
        for (var y = Size - 1; y >= 0; y--)
            if (IsCrate(blocks[Chunk.Idx(x, y, z)])) yield return (x, y, z);
    }

    private static int CountOver(Func<ushort[]> terrain, int height)
    {
        var count = 0;
        for (var cx = 0; cx < Chunks; cx++)
        {
            var blocks = terrain();
            byte[]? state = null;
            CaveCrates.Stamp(blocks, ref state, Column(height), null, cx * Size, 0, 0);
            count += Crates(blocks).Count();
        }
        return count;
    }

    [Fact]
    public void ACrateStandsOnTheFloorAgainstAWallWithTheWayRoundItOpen()
    {
        var stone = Id("stone");
        int standing = 0, stacked = 0;
        for (var cx = 0; cx < Chunks; cx++)
        {
            var before = Hollow(2, 13, 2, 13, 5);
            var blocks = (ushort[])before.Clone();
            byte[]? state = null;
            CaveCrates.Stamp(blocks, ref state, Column(600), null, cx * Size, 0, 0);

            // Replayed in the pass's order: each crate passed its rule against the chunk as it stood then
            var replay = before;
            foreach (var (x, y, z) in Crates(blocks))
            {
                var index = Chunk.Idx(x, y, z);
                var below = blocks[index - Size];
                if (IsCrate(below))
                {
                    stacked++;
                    Assert.True(BlockType.IsSolid(blocks[index - 2 * Size]), "a stack is two crates, the lower on the floor");
                    Assert.True(((state?[index - Size] ?? 0) & DoorState.OpenBit) == 0, "a crate under another stands shut");
                    replay[index] = blocks[index];
                    continue;
                }

                standing++;
                Assert.Equal(stone, below);
                Assert.True(new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }.Any(d => replay[Chunk.Idx(x + d.Item1, y, z + d.Item2)] == stone),
                    $"the crate at ({x}, {y}, {z}) stands out in the open");
                Assert.True(CaveCrates.LeavesTheWayOpen(replay, x, y, z), $"the crate at ({x}, {y}, {z}) closes the way round it");
                replay[index] = blocks[index];
            }
        }

        Assert.True(standing > 0, "a cavern holds crates");
        Assert.True(stacked > 0, "some crates are stacked");
    }

    [Fact]
    public void ACorridorACrateWouldCloseHoldsNone()
    {
        // One cell wide and running on through the chunk: a crate anywhere would close it. A roomy cavern of the same
        // depth holds some
        Assert.Equal(0, CountOver(() => Hollow(0, 15, 7, 7, 3), 600));
        Assert.True(CountOver(() => Hollow(2, 13, 2, 13, 3), 600) > 0);

        // The rule itself: a corridor cell, a cell at a room's wall, and a corner a body could only cut through
        var corridor = Hollow(1, 14, 7, 7, 3);
        Assert.False(CaveCrates.LeavesTheWayOpen(corridor, 7, 4, 7));
        var room = Hollow(2, 13, 2, 13, 3);
        Assert.True(CaveCrates.LeavesTheWayOpen(room, 2, 4, 7));
        Assert.True(CaveCrates.LeavesTheWayOpen(room, 2, 4, 2));
        var bend = Hollow(7, 7, 2, 7, 3);
        for (var x = 7; x <= 13; x++)
        for (var y = 4; y < 7; y++)
            bend[Chunk.Idx(x, y, 7)] = BlockType.Air;
        Assert.False(CaveCrates.LeavesTheWayOpen(bend, 7, 4, 7));
    }

    [Fact]
    public void NoCrateStandsAtACaveMouth()
    {
        // The same cavern right under its column's top holds none; deep under it, some
        Assert.Equal(0, CountOver(() => Hollow(2, 13, 2, 13, 5), Size + 2));
        Assert.True(CountOver(() => Hollow(2, 13, 2, 13, 5), 600) > 0);
    }

    [Fact]
    public void TheMixTurnsFromSuppliesToToolsAndBandedCratesWithDepth()
    {
        ushort wooden = Id("wooden_crate"), barrel = Id("provision_barrel"), tool = Id("tool_crate"), banded = Id("reinforced_crate");

        static float Share(int depth, CaveBiome cave, params ushort[] of)
        {
            const int rolls = 2000;
            var hits = 0;
            for (var i = 0; i < rolls; i++)
                if (of.Contains(CaveCrates.KindAt(depth, cave, (i + 0.5f) / rolls))) hits++;
            return hits / (float)rolls;
        }

        int shallow = CrateConfig.CaveMinDepth, middle = CrateConfig.MidDepth, deep = CrateConfig.DeepDepth;
        Assert.True(Share(shallow, CaveBiome.Plain, tool, banded) < Share(middle, CaveBiome.Plain, tool, banded));
        Assert.True(Share(middle, CaveBiome.Plain, tool, banded) < Share(deep, CaveBiome.Plain, tool, banded));
        Assert.True(Share(shallow, CaveBiome.Plain, banded) < Share(deep, CaveBiome.Plain, banded));
        // A banded crate stays the rare one at every depth
        foreach (var depth in new[] { shallow, middle, deep })
            Assert.True(Share(depth, CaveBiome.Plain, banded) < Share(depth, CaveBiome.Plain, wooden));

        // The cave biome leans the mix: provisions keep in the damp and the cold, a crystal cave holds more banded crates
        Assert.True(Share(middle, CaveBiome.Fungal, barrel) > Share(middle, CaveBiome.Plain, barrel));
        Assert.True(Share(middle, CaveBiome.FrozenEcho, barrel) > Share(middle, CaveBiome.Plain, barrel));
        Assert.True(Share(middle, CaveBiome.Crystal, banded) > Share(middle, CaveBiome.Plain, banded));
    }
}
