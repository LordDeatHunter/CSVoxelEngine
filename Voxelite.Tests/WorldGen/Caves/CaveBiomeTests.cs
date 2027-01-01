using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>The cave biomes (<see cref="CaveBiomes"/>, CB-1).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CaveBiomeTests
{
    private const int ColumnRange = 1250;

    private static readonly Lazy<(int Cx, int Cz)> FrozenColumn = new(() => FindColumn(Biome.Frozen, 0xC4FE_0001UL));
    private static readonly Lazy<(int Cx, int Cz)> TaigaColumn = new(() => FindColumn(Biome.Taiga, 0xC4FE_0003UL));
    private static readonly Lazy<(int Cx, int Cz)> DesertColumn = new(() => FindColumn(Biome.Desert, 0xC4FE_0002UL));

    public CaveBiomeTests() => TestContent.EnsureLoaded();

    /// <summary>A chunk column whose center column's stored biome is <paramref name="biome"/>, by bounded draws.</summary>
    private static (int Cx, int Cz) FindColumn(Biome biome, ulong seed)
    {
        var state = seed;
        for (var draw = 0; draw < 20000; draw++)
        {
            var cx = (int)(Next(ref state) % (2 * ColumnRange)) - ColumnRange;
            var cz = (int)(Next(ref state) % (2 * ColumnRange)) - ColumnRange;
            // The cheap point query first, so only likely candidates pay a column
            if (TerrainGenerator.BiomeAt(cx * Chunk.Size + 8, cz * Chunk.Size + 8) != biome) continue;
            if (ColumnCache.Get(cx, cz).Biomes[(8 << Chunk.SizeShift) | 8] == biome) return (cx, cz);
        }

        throw new InvalidOperationException($"no {biome} chunk column found");
    }

    private static ulong Next(ref ulong state) => SplitMix64.Mix(state += 0x9E3779B97F4A7C15UL);

    /// <summary>The chunk y two chunks under the lowest ground of chunk column (cx, cz): inside its echo band.</summary>
    private static int EchoChunkY(int cx, int cz) => (ColumnCache.Get(cx, cz).MinHeight >> Chunk.SizeShift) - 2;

    [Fact]
    public void TheStampMatchesThePointQueryAcrossEverySeam()
    {
        var (fx, fz) = FrozenColumn.Value;
        var (dx, dz) = DesertColumn.Value;
        var (tx, tz) = TaigaColumn.Value;
        // Each block: the 2x2 chunk columns ending at (cx, cz) and the two chunk ys ending at cy. An echo
        // block and a block reaching under the deep's lowest top always hold biome rock, so they must change
        var blocks = new List<(int Cx, int Cz, int Cy, bool MustChange)>
        {
            (fx, fz, EchoChunkY(fx, fz), true),
            (dx, dz, EchoChunkY(dx, dz), true),
            (tx, tz, EchoChunkY(tx, tz), true),
            (tx, tz, -17, false),
            (dx, dz, -14, false),
            (fx, fz, -17, true),
            (-2, -4, -14, false),
            (-2, -4, -17, true),
        };

        var stone = ContentRegistry.RequireBlock("stone").Id;
        var others = new[] { TinGenerator.OreBlock, UndergroundPoolGenerator.WaterBlock, GlowMushroomGenerator.MushroomBlock };
        var input = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        var output = new ushort[input.Length];
        var changed = 0;
        foreach (var (bcx, bcz, bcy, mustChange) in blocks)
        {
            var blockChanged = 0;
            for (var cx = bcx - 1; cx <= bcx; cx++)
            for (var cz = bcz - 1; cz <= bcz; cz++)
            for (var cy = bcy - 1; cy <= bcy; cy++)
            {
                var column = ColumnCache.Get(cx, cz);
                int x0 = cx * Chunk.Size, y0 = cy * Chunk.Size, z0 = cz * Chunk.Size;
                FillSynthetic(input, stone, others, x0, y0, z0);
                Array.Copy(input, output, input.Length);
                CaveBiomes.Stamp(output, column, x0, y0, z0);

                for (var x = 0; x < Chunk.Size; x++)
                for (var y = 0; y < Chunk.Size; y++)
                for (var z = 0; z < Chunk.Size; z++)
                {
                    var idx = Chunk.Idx(x, y, z);
                    if (output[idx] != input[idx]) blockChanged++;
                    if (input[idx] != stone)
                    {
                        Assert.True(output[idx] == input[idx], $"a non-stone cell changed at ({x0 + x}, {y0 + y}, {z0 + z})");
                        continue;
                    }

                    var i = (x << Chunk.SizeShift) | z;
                    var biome = CaveBiomes.At(x0 + x, y0 + y, z0 + z, column.Biomes[i], column.Heights[i]);
                    var expected = CaveBiomes.BlockFor(biome, CaveBiomes.RoleAt(input, x, y, z), x0 + x, y0 + y, z0 + z);
                    if (output[idx] == expected) continue;
                    Assert.Fail($"the stamp and the point query disagree at ({x0 + x}, {y0 + y}, {z0 + z}): {biome}");
                }
            }

            Assert.True(!mustChange || blockChanged > 0, $"nothing changed around chunk ({bcx}, {bcy}, {bcz}), so it proves nothing");
            changed += blockChanged;
        }

        Assert.True(changed > 0);
    }

    [Fact]
    public void TheMapMatchesThePointQueryAcrossEverySeam()
    {
        var (fx, fz) = FrozenColumn.Value;
        var (dx, dz) = DesertColumn.Value;
        var (tx, tz) = TaigaColumn.Value;
        var blocks = new (int Cx, int Cz, int Cy)[]
        {
            (fx, fz, EchoChunkY(fx, fz)),
            (fx, fz, EchoChunkY(fx, fz) + 3),
            (dx, dz, EchoChunkY(dx, dz)),
            (tx, tz, EchoChunkY(tx, tz)),
            (tx, tz, -17),
            (dx, dz, -14),
            (fx, fz, -17),
            (-2, -4, -14),
            (-2, -4, -17),
            (-2, -4, 2),
            (5, 7, (WorldGenerationConfig.BarrierTopY >> Chunk.SizeShift) + 1),
            // More of the sub band and the deep line, where Fill decides whole lattice cells at once
            (12, -9, -13),
            (-21, 17, -15),
            (30, 30, -16),
        };

        var map = new CaveBiomeMap();
        int filled = 0, empty = 0;
        foreach (var (bcx, bcz, bcy) in blocks)
        for (var cx = bcx - 1; cx <= bcx; cx++)
        for (var cz = bcz - 1; cz <= bcz; cz++)
        for (var cy = bcy - 1; cy <= bcy; cy++)
        {
            var column = ColumnCache.Get(cx, cz);
            int x0 = cx * Chunk.Size, y0 = cy * Chunk.Size, z0 = cz * Chunk.Size;
            var any = CaveBiomes.Fill(map, column, x0, y0, z0);
            var anyExpected = false;
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var i = (x << Chunk.SizeShift) | z;
                var expected = CaveBiomes.At(x0 + x, y0 + y, z0 + z, column.Biomes[i], column.Heights[i]);
                anyExpected |= expected != CaveBiome.Plain;
                if (!any) continue;

                var actual = (CaveBiome)map.Cells[Chunk.Idx(x, y, z)];
                if (actual != expected)
                    Assert.Fail($"the map and the point query disagree at ({x0 + x}, {y0 + y}, {z0 + z}): {actual} vs {expected}");
                Assert.True(map.Has(actual));
            }

            Assert.True(any == anyExpected, $"Fill reported {any} for chunk ({cx}, {cy}, {cz}), the point query {anyExpected}");
            if (any) filled++;
            else empty++;
        }

        Assert.True(filled > 0 && empty > 0, "the sample never held both a plain and a non-plain chunk");
    }

    /// <summary>All stone, about a quarter opened to air and a few other blocks, by a hash of the world cell.</summary>
    private static void FillSynthetic(ushort[] blocks, ushort stone, ushort[] others, int x0, int y0, int z0)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var h = SplitMix64.Mix((ulong)(uint)(x0 + x) * 0x9E3779B97F4A7C15UL
                                   ^ (ulong)(uint)(y0 + y) * 0xC2B2AE3D27D4EB4FUL
                                   ^ (ulong)(uint)(z0 + z) * 0x165667B19E3779F9UL);
            var roll = (int)(h % 100);
            blocks[Chunk.Idx(x, y, z)] = roll switch
            {
                < 25 => BlockType.Air,
                < 28 => others[(int)((h >> 32) % (ulong)others.Length)],
                _ => stone,
            };
        }
    }

    [Fact]
    public void TheFieldIsDeterministicPerSeed()
    {
        var points = new List<(int X, int Y, int Z, Biome Surface, int Height)>();
        var state = 0xC4FE_0005UL;
        for (var n = 0; n < 400; n++)
        {
            var x = (int)(Next(ref state) % 4000) - 2000;
            var z = (int)(Next(ref state) % 4000) - 2000;
            var y = WorldGenerationConfig.BarrierTopY + 1 + (int)(Next(ref state) % 260);
            var surface = (n & 1) == 0 ? Biome.Frozen : Biome.Desert;
            points.Add((x, y, z, surface, 60));
        }

        CaveBiome[] Sample() => points.Select(p => CaveBiomes.At(p.X, p.Y, p.Z, p.Surface, p.Height)).ToArray();

        var first = Sample();
        try
        {
            WorldSeed.Apply(WorldSeed.Default + 7919);
            Assert.False(first.SequenceEqual(Sample()), "another seed laid out exactly the same cave biomes");
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }

        Assert.True(first.SequenceEqual(Sample()), "the same seed laid out different cave biomes");
    }
}
