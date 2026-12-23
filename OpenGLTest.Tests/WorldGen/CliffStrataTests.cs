using System;
using System.Numerics;
using VoxelEngine.WorldGen;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>The wavy rock bands of cliff faces (<see cref="CliffStrata"/>): deterministic, only on exposed plain
/// rock, never on flat soiled ground, and never over an ore, air or any other cell.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CliffStrataTests(ITestOutputHelper output)
{
    private static (int cx, int cz, int x, int z)? FindCliffColumn(Func<ColumnData, int, int, bool> wanted)
    {
        for (var cx = -30; cx <= 30; cx++)
        for (var cz = -30; cz <= 30; cz++)
        {
            var column = ColumnCache.Get(cx, cz);
            if (column.MaxHeight - column.MinHeight < 12) continue;
            for (var x = 1; x < Chunk.SizeMask; x++)
            for (var z = 1; z < Chunk.SizeMask; z++)
                if (wanted(column, x, z)) return (cx, cz, x, z);
        }
        return null;
    }

    private static int Drop(ColumnData column, int x, int z)
    {
        var i = (x << Chunk.SizeShift) | z;
        var h = column.Heights[i];
        return h - Math.Min(Math.Min(column.Heights[i - Chunk.Size], column.Heights[i + Chunk.Size]),
            Math.Min(column.Heights[i - 1], column.Heights[i + 1]));
    }

    private static void WithDynamicSeed(Action body)
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            body();
        }
        finally { WorldSeed.Apply(previousSeed, previousProfile); }
    }

    [Fact]
    public void TheBandsAreDeterministicAndSweepAcrossAFace()
    {
        WithDynamicSeed(() =>
        {
            var kinds = new System.Collections.Generic.HashSet<ushort>();
            for (var y = 0; y < 120; y++) kinds.Add(CliffStrata.BlockAt(CliffStrata.OffsetAt(300, 40), y, Biome.Forest));
            Assert.True(kinds.Count >= 3, "a temperate face shows contrasting bands");
            Assert.Equal(CliffStrata.BlockAt(3.3f, 57, Biome.Forest), CliffStrata.BlockAt(3.3f, 57, Biome.Forest));

            // The warp moves a band's height across the land, so one y is not one material everywhere
            var distinct = new System.Collections.Generic.HashSet<ushort>();
            for (var x = 0; x < 4000; x += 50) distinct.Add(CliffStrata.BlockAt(CliffStrata.OffsetAt(x, 0), 60, Biome.Forest));
            Assert.True(distinct.Count > 1, "bands are not flat planes");
        });
    }

    [Fact]
    public void OnlyPlainStoneOnAnExposedFaceIsBanded()
    {
        WithDynamicSeed(() =>
        {
            var found = FindCliffColumn((column, x, z) =>
                column.DirtDepth[(x << Chunk.SizeShift) | z] != 0 && Drop(column, x, z) >= 8
                && CliffStrata.Bands(column.Biomes[(x << Chunk.SizeShift) | z]));
            Assert.NotNull(found);
            var (cx, cz, x0, z0) = found.Value;
            var column = ColumnCache.Get(cx, cz);
            var i = (x0 << Chunk.SizeShift) | z0;
            var top = column.Heights[i];
            var lowerY = (top - 4) & ~Chunk.SizeMask;
            var worldX0 = cx * Chunk.Size;
            var worldZ0 = cz * Chunk.Size;

            // Plain stone everywhere under the ground, with a marker ore and a cave cell inside the face
            var ore = TerrainGenerator.SandBlock;
            var blocks = new ushort[Chunk.BlockCount];
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
            for (var y = 0; y < Chunk.Size; y++)
                if (lowerY + y <= column.Heights[(x << Chunk.SizeShift) | z]) blocks[Chunk.Idx(x, y, z)] = TerrainGenerator.RockBlock;
            var below = Math.Max(0, top - lowerY - 6);
            blocks[Chunk.Idx(x0, below, z0)] = ore;
            blocks[Chunk.Idx(x0, below + 1, z0)] = BlockType.Air;
            var before = (ushort[])blocks.Clone();

            CliffStrata.Stamp(blocks, column, null, worldX0, lowerY, worldZ0);

            Assert.Equal(ore, blocks[Chunk.Idx(x0, below, z0)]);
            Assert.Equal(BlockType.Air, blocks[Chunk.Idx(x0, below + 1, z0)]);
            var changed = 0;
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
            for (var y = 0; y < Chunk.Size; y++)
            {
                var idx = Chunk.Idx(x, y, z);
                if (blocks[idx] == before[idx]) continue;
                changed++;
                var col = (x << Chunk.SizeShift) | z;
                var wy = lowerY + y;
                Assert.Equal(TerrainGenerator.RockBlock, before[idx]);
                Assert.True(wy <= column.Heights[col], "a band never rises above the ground");
                Assert.Equal(CliffStrata.BlockAt(CliffStrata.OffsetAt(worldX0 + x, worldZ0 + z), wy, column.Biomes[col]), blocks[idx]);
            }
            output.WriteLine($"cliff ({worldX0 + x0}, {worldZ0 + z0}) drop {Drop(column, x0, z0)}: {changed} cells re-banded");
            Assert.True(changed > 0, "an exposed cliff face wears bands");
        });
    }

    [Fact]
    public void FlatSoiledGroundKeepsItsLayers()
    {
        WithDynamicSeed(() =>
        {
            var found = FindCliffColumn((column, x, z) =>
                column.DirtDepth[(x << Chunk.SizeShift) | z] != 0 && Drop(column, x, z) < WorldGenerationConfig.CliffStrataMinDrop
                && CliffStrata.Bands(column.Biomes[(x << Chunk.SizeShift) | z]));
            Assert.NotNull(found);
            var (cx, cz, x0, z0) = found.Value;
            var column = ColumnCache.Get(cx, cz);
            var top = column.Heights[(x0 << Chunk.SizeShift) | z0];
            var lowerY = (top - 4) & ~Chunk.SizeMask;
            var blocks = new ushort[Chunk.BlockCount];
            for (var y = 0; y < Chunk.Size; y++)
                if (lowerY + y < top) blocks[Chunk.Idx(x0, y, z0)] = TerrainGenerator.RockBlock;
            var before = (ushort[])blocks.Clone();

            CliffStrata.Stamp(blocks, column, null, cx * Chunk.Size, lowerY, cz * Chunk.Size);

            Assert.Equal(before, blocks);
        });
    }

    [Fact]
    public void ALegacyWorldIsNeverBanded()
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            var column = ColumnCache.Get(0, 0);
            var blocks = new ushort[Chunk.BlockCount];
            Array.Fill(blocks, TerrainGenerator.RockBlock);
            var before = (ushort[])blocks.Clone();
            CliffStrata.Stamp(blocks, column, null, 0, (column.MinHeight - 4) & ~Chunk.SizeMask, 0);
            Assert.Equal(before, blocks);
        }
        finally { WorldSeed.Apply(previousSeed, previousProfile); }
    }
}
