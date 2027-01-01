using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Trees;

/// <summary>The Dynamic tree footing (<see cref="TreeFooting"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class TreeFootingTests
{
    public TreeFootingTests() => TestContent.EnsureLoaded();

    [Fact]
    public void CarverPointTwinsAnswerExactlyWhatTheChunkCarvesClear()
    {
        RunDynamic(() =>
        {
            var (cx, cz) = FindCaveMouthColumn();
            var column = ColumnCache.Get(cx, cz);
            var stone = ContentRegistry.RequireBlock("stone").Id;
            var carved = 0;
            // The chunk holding the mouth's surface and the one under it: across the shared floor both must agree
            var surfaceCy = column.MaxHeight >> Chunk.SizeShift;
            for (var cy = surfaceCy - 1; cy <= surfaceCy; cy++)
            {
                int x0 = cx * Chunk.Size, y0 = cy * Chunk.Size, z0 = cz * Chunk.Size;
                var noise = SolidChunk(stone);
                var map = new CaveBiomeMap();
                NoiseCaves.Carve(noise, column, x0, y0, z0, CaveBiomes.Fill(map, column, x0, y0, z0) ? map : null);
                var worms = SolidChunk(stone);
                WormCarver.Carve(worms, column, x0, y0, z0);

                for (var x = 0; x < Chunk.Size; x++)
                for (var z = 0; z < Chunk.Size; z++)
                for (var y = 0; y < Chunk.Size; y++)
                {
                    var li = (x << Chunk.SizeShift) | z;
                    var i = Chunk.Idx(x, y, z);
                    Assert.True(NoiseCaves.CarvesAt(x0 + x, y0 + y, z0 + z, column, li) == (noise[i] == BlockType.Air),
                        $"noise caves at ({x0 + x}, {y0 + y}, {z0 + z})");
                    Assert.True(WormCarver.CarvesAt(x0 + x, y0 + y, z0 + z, column, li) == (worms[i] == BlockType.Air),
                        $"worms at ({x0 + x}, {y0 + y}, {z0 + z})");
                    if (noise[i] == BlockType.Air || worms[i] == BlockType.Air) carved++;
                }
            }
            Assert.True(carved > 0, "the cave mouth's chunks carved nothing");
        });
    }

    [Fact]
    public void NoTreeRootsOverACarvedFloorAndTheTreesRoundItStandWhateverTheChunkOrder()
    {
        RunDynamic(() =>
        {
            // A site whose base sits on a chunk floor, with the cell under it carved in the chunk below: the chunk holding
            // the base cannot see that cell, so only the placement can keep the trunk from hanging there
            var (x, z) = FindCarvedFloorSite();
            Assert.False(TreeGenerator.TryGetTree(x, z, out _, out _));

            int cx = x >> Chunk.SizeShift, cz = z >> Chunk.SizeShift;
            var radius = TreeGenerator.ReachChunkRadius + 1;
            var forward = TreeWorldgenFixture.Generate(cx, cz, reverse: false, radius);
            TreeGenerator.ResetCaches();
            var backward = TreeWorldgenFixture.Generate(cx, cz, reverse: true, radius);
            foreach (var (cell, value) in forward)
                Assert.True(backward[cell] == value, $"{cell}: {value} forward, {backward[cell]} backward");

            Assert.True(TreeWorldgenFixture.AssertTreesIntact(forward, cx, cz) > 0, "no tree rooted round the carved site");
        });
    }

    // A chunk column whose surface a carver opens (a cave mouth in an entrance zone), searched outward from the origin
    private static (int Cx, int Cz) FindCaveMouthColumn()
    {
        foreach (var (cx, cz) in ChunkRings(48))
        {
            var column = ColumnCache.Get(cx, cz);
            for (var li = 0; li < Chunk.Size * Chunk.Size; li++)
            {
                if (column.EntranceWeight[li] <= 0f) continue;
                int x = cx * Chunk.Size + (li >> Chunk.SizeShift), z = cz * Chunk.Size + (li & Chunk.SizeMask);
                var y = column.Heights[li];
                if (NoiseCaves.CarvesAt(x, y, z, column, li) || WormCarver.CarvesAt(x, y, z, column, li)) return (cx, cz);
            }
        }
        throw new InvalidOperationException("no cave mouth found near the origin");
    }

    // A tree site over the heightmap whose base cell sits on a chunk floor and whose ground a carver opens
    private static (int X, int Z) FindCarvedFloorSite()
    {
        foreach (var (cx, cz) in ChunkRings(48))
        {
            var column = ColumnCache.Get(cx, cz);
            for (var li = 0; li < Chunk.Size * Chunk.Size; li++)
            {
                // Cheap rejects first: the base must sit on a chunk floor and a carver must be able to reach the surface
                if (((column.Heights[li] + 1) & Chunk.SizeMask) != 0 || column.EntranceWeight[li] <= 0f) continue;
                int x = cx * Chunk.Size + (li >> Chunk.SizeShift), z = cz * Chunk.Size + (li & Chunk.SizeMask);
                if (TreeGenerator.TryGetSite(x, z, out var species, out var baseY)
                    && !TreeFooting.GroundHolds(species, x, baseY, z))
                    return (x, z);
            }
        }
        throw new InvalidOperationException("no carved chunk-floor tree site found near the origin");
    }

    private static IEnumerable<(int Cx, int Cz)> ChunkRings(int maxRadius)
    {
        for (var r = 0; r <= maxRadius; r++)
        for (var cx = -r; cx <= r; cx++)
        for (var cz = -r; cz <= r; cz++)
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) == r)
                yield return (cx, cz);
    }

    private static ushort[] SolidChunk(ushort block)
    {
        var blocks = new ushort[Chunk.BlockCount];
        Array.Fill(blocks, block);
        return blocks;
    }

    private static void RunDynamic(Action body)
    {
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try
        {
            body();
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }
}
