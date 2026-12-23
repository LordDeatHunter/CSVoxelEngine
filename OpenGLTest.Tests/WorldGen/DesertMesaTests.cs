using System;
using System.Numerics;
using VoxelEngine.WorldGen;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen;

[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class DesertMesaTests(ITestOutputHelper output)
{
    [Fact]
    public void DesertMesaHasAContinuousRockCapAcrossChunks()
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;

        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            // Seed 1337's western desert belt, around the existing dune scenarios.
            var site = FindMesa();
            var x = (int)MathF.Round(site.X);
            var z = (int)MathF.Round(site.Z);
            var seamX = (int)MathF.Round(site.X / Chunk.Size) * Chunk.Size;
            var height = HeightAt(seamX, z, out var firstColumn, out var firstIndex);
            var neighborHeight = HeightAt(seamX - 1, z, out var secondColumn, out var secondIndex);

            Assert.Equal(height, neighborHeight);
            var east = TerrainGenerator.LandHeight(site.X + site.Radius + 1f, site.Z, out _, out _, out _, out _);
            var west = TerrainGenerator.LandHeight(site.X - site.Radius - 1f, site.Z, out _, out _, out _, out _);
            var north = TerrainGenerator.LandHeight(site.X, site.Z - site.Radius - 1f, out _, out _, out _, out _);
            var south = TerrainGenerator.LandHeight(site.X, site.Z + site.Radius + 1f, out _, out _, out _, out _);
            Assert.True(height > MathF.Min(MathF.Min(east, west), MathF.Min(north, south)),
                $"Mesa ({site.X:F2}, {site.Z:F2}) at {height} with summit {site.Summit}; bed {firstColumn.Bed[firstIndex]}, foot heights {east}, {west}, {north}, {south}");
            Assert.Equal(Biome.Desert, firstColumn.Biomes[firstIndex]);
            Assert.Equal(Biome.Desert, secondColumn.Biomes[secondIndex]);
            Assert.Equal(0, firstColumn.DirtDepth[firstIndex]);
            Assert.Equal(0, secondColumn.DirtDepth[secondIndex]);
            Assert.False(TerrainErg.IsCore(seamX >> Chunk.SizeShift, z >> Chunk.SizeShift));
            Assert.False(firstColumn.Oasis[firstIndex]);
            Assert.True(height > firstColumn.WaterLevel[firstIndex]);

            // The filled cap is bare rock on both sides of the seam, whichever rock the strata or the
            // desert stone pass chose, with nothing solid (no sand, no soil) lying on it.
            foreach (var capX in (ReadOnlySpan<int>)[seamX - 1, seamX])
            {
                var top = FilledBlockAt(capX, height, z);
                Assert.True(IsBareRock(top), $"Cap top at ({capX}, {height}, {z}) is block {top}, not bare rock");
                Assert.False(BlockType.IsSolid(FilledBlockAt(capX, height + 1, z)),
                    $"Something solid lies on the cap at ({capX}, {height + 1}, {z})");
            }

            var unchanged = TerrainMesas.WithMesa(site.X + site.Radius + 1f, site.Z, -7f, 1f, out var rockOutside);
            Assert.Equal(-7f, unchanged);
            Assert.False(rockOutside);
            output.WriteLine($"Mesa center ({site.X:F2}, {site.Z:F2}), radius {site.Radius:F2}, summit {height}; seam at ({seamX}, {z})");

            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            Assert.Equal(-7f, TerrainMesas.WithMesa(x, z, -7f, 1f, out var legacyRock));
            Assert.False(legacyRock);
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            Assert.Equal(height, HeightAt(seamX, z, out _, out _));
        }
        finally { WorldSeed.Apply(previousSeed, previousProfile); }
    }

    private static TerrainMesas.Site FindMesa()
    {
        for (var gx = -25; gx <= -14; gx++)
        for (var gz = -24; gz <= 12; gz++)
        {
            var site = TerrainMesas.SiteAt(gx, gz);
            if (site.Radius < 60f) continue;
            var x = (int)MathF.Round(site.X / Chunk.Size) * Chunk.Size;
            var z = (int)MathF.Round(site.Z);
            // Both sides of a chunk seam must reach the same plateau in the pure height
            // field. The assertions exercise final column data and the fill.
            var left = TerrainGenerator.LandHeight(x - 1, z, out _, out _, out _, out _);
            var right = TerrainGenerator.LandHeight(x, z, out _, out _, out _, out _);
            if (left != site.Summit || right != site.Summit) continue;
            // Ravines and canyons can cross mesas. Use an intact part of a cap here.
            if (HeightAt(x - 1, z, out _, out _) == left && HeightAt(x, z, out _, out _) == right)
                return site;
        }

        throw new InvalidOperationException("No mesa cap crosses a chunk boundary in the fixed desert window.");
    }

    // The block the terrain fill puts at a cell, in a freshly generated chunk
    private static ushort FilledBlockAt(int x, int y, int z)
    {
        var chunk = new Chunk(null!, new Vector3(x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift),
            generateBlockData: false);
        ChunkTerrainFill.GenerateBlockData(chunk);
        return chunk.Storage.Get(Chunk.Idx(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask));
    }

    // Rock: a solid, occluding cube that stays put and only a pickaxe mines (stone, sandstone, a strata band)
    private static bool IsBareRock(ushort id) =>
        BlockType.IsSolid(id) && BlockType.Occludes(id) && !BlockType.IsFalling(id)
        && BlockType.ById[id] is { RequiresTool: true, Tools: { } tools } && tools.ContainsKey("pickaxe");

    private static int HeightAt(int x, int z, out ColumnData column, out int index)
    {
        column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        index = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
        return column.Heights[index];
    }
}
