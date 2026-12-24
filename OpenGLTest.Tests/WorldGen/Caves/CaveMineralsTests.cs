using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Features;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>
/// The caves' black-powder minerals (<see cref="CaveMinerals"/>) in generated chunks: saltpeter crusts a minority of the
/// cave faces under the dry biomes in patches, never the caves under a wet one; magnetite piles lie only in the deep
/// caves, on a floor, with more stones than a surface pebble pile. In the "Worldgen seed" collection because it applies
/// the Dynamic profile.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CaveMineralsTests(ITestOutputHelper output)
{
    // Chunk columns whose center column classifies to one of the biomes, on a coarse grid round the origin
    private static List<(int Cx, int Cz, ColumnData Column)> ColumnsOf(Func<Biome, bool> wanted, int count)
    {
        var found = new List<(int, int, ColumnData)>();
        for (var r = 0; r <= 400 && found.Count < count; r += 3)
        for (var cx = -r; cx <= r && found.Count < count; cx += 3)
        for (var cz = -r; cz <= r && found.Count < count; cz += 3)
        {
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) != r) continue;
            var column = ColumnCache.Get(cx, cz);
            if (wanted(column.Biomes[(8 << Chunk.SizeShift) | 8])) found.Add((cx, cz, column));
        }
        return found;
    }

    private static ushort[] Generate(int cx, int cy, int cz, out byte[]? state)
    {
        var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
        ChunkTerrainFill.GenerateBlockData(chunk);
        state = chunk.StateArray;
        return chunk.Storage.ToDense();
    }

    private static void InDynamic(Action body)
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            body();
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    // Every chunk from a little under the column's lowest top down to the given depth
    private static IEnumerable<(int Cy, ushort[] Blocks, byte[]? State)> Underground(int cx, int cz, ColumnData column, int depth)
    {
        var top = (column.MinHeight - 4) >> Chunk.SizeShift;
        for (var cy = top; cy >= (column.MinHeight - depth) >> Chunk.SizeShift; cy--)
        {
            var blocks = Generate(cx, cy, cz, out var state);
            yield return (cy, blocks, state);
        }
    }

    private static bool OpenAir(ushort[] blocks, int x, int y, int z) =>
        (uint)x < Chunk.Size && (uint)y < Chunk.Size && (uint)z < Chunk.Size && blocks[Chunk.Idx(x, y, z)] == BlockType.Air;

    private static bool FacesAir(ushort[] blocks, int x, int y, int z) =>
        OpenAir(blocks, x - 1, y, z) || OpenAir(blocks, x + 1, y, z) || OpenAir(blocks, x, y - 1, z)
        || OpenAir(blocks, x, y + 1, z) || OpenAir(blocks, x, y, z - 1) || OpenAir(blocks, x, y, z + 1);

    [Fact]
    public void SaltpeterCrustsAMinorityOfTheDryCavesFacesInPatches()
    {
        InDynamic(() =>
        {
            int faces = 0, crust = 0, joined = 0;
            foreach (var (cx, cz, column) in ColumnsOf(CaveMinerals.IsDry, 24))
            foreach (var (_, blocks, _) in Underground(cx, cz, column, 64))
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var id = blocks[Chunk.Idx(x, y, z)];
                if (id == BlockType.Air || BlockType.IsFluid(id) || !FacesAir(blocks, x, y, z)) continue;
                faces++;
                if (id != CaveMinerals.Saltpeter) continue;
                crust++;
                // A patch, not a speck: some other crust cell within two cells
                var near = false;
                for (var dx = -2; dx <= 2 && !near; dx++)
                for (var dy = -2; dy <= 2 && !near; dy++)
                for (var dz = -2; dz <= 2 && !near; dz++)
                {
                    if (dx == 0 && dy == 0 && dz == 0) continue;
                    var (nx, ny, nz) = (x + dx, y + dy, z + dz);
                    near = (uint)nx < Chunk.Size && (uint)ny < Chunk.Size && (uint)nz < Chunk.Size
                           && blocks[Chunk.Idx(nx, ny, nz)] == CaveMinerals.Saltpeter;
                }
                if (near) joined++;
            }
            output.WriteLine($"{faces} cave faces under dry land, {crust} crusted, {joined} beside another crust cell");
            Assert.True(crust > 0, "no saltpeter under the dry biomes");
            Assert.True(crust * 3 < faces, "saltpeter covers too much of the caves");
            Assert.True(joined * 10 >= crust * 8, "the saltpeter lies in specks, not patches");
        });
    }

    [Fact]
    public void TheCavesUnderAWetBiomeWearNoSaltpeter()
    {
        InDynamic(() =>
        {
            foreach (var (cx, cz, column) in ColumnsOf(b => b is Biome.Forest or Biome.Taiga or Biome.Jungle, 8))
            foreach (var (cy, blocks, _) in Underground(cx, cz, column, 48))
            for (var i = 0; i < blocks.Length; i++)
            {
                if (blocks[i] != CaveMinerals.Saltpeter) continue;
                // Only a column of the chunk that is itself dry may hold it
                var biome = column.Biomes[((i >> (2 * Chunk.SizeShift)) << Chunk.SizeShift) | (i & Chunk.SizeMask)];
                Assert.True(CaveMinerals.IsDry(biome), $"saltpeter in chunk ({cx},{cy},{cz}) under {biome}");
            }
        });
    }

    [Fact]
    public void MagnetitePilesLieOnDeepCaveFloorsWithMoreStonesThanASurfacePile()
    {
        InDynamic(() =>
        {
            var piles = new List<int>();
            var max = (int)BlockType.ById[CaveMinerals.Magnetite]!.StackMax;
            foreach (var (cx, cz, column) in ColumnsOf(_ => true, 16))
            foreach (var (cy, blocks, state) in Underground(cx, cz, column, 140))
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                if (blocks[Chunk.Idx(x, y, z)] != CaveMinerals.Magnetite) continue;
                var wy = cy * Chunk.Size + y;
                var depth = column.Heights[(x << Chunk.SizeShift) | z] - wy;
                Assert.True(depth >= MineralConfig.MagnetiteMinDepth, $"magnetite {depth} under the surface");
                Assert.True(y == 0 || BlockType.IsSolid(blocks[Chunk.Idx(x, y - 1, z)]), "magnetite with no floor");
                Assert.NotNull(state);
                Assert.True(PebbleGenerator.TryDecode(state[Chunk.Idx(x, y, z)], max, out var total, out _));
                piles.Add(total);
            }

            var surface = Enumerable.Range(0, 4000).Average(i => PebbleGenerator.CountAt(i * 7, i * 13));
            output.WriteLine($"{piles.Count} magnetite piles, {piles.DefaultIfEmpty().Average():0.00} stones each; surface piles {surface:0.00}");
            Assert.True(piles.Count > 0, "no magnetite in the deep caves");
            Assert.True(piles.Average() > surface, "magnetite piles are no bigger than the surface pebbles");
        });
    }
}
