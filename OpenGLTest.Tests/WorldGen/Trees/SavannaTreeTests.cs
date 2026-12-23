using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Trees;

/// <summary>
/// The Dynamic savanna's two trees: the stone pine stays the common tree and the baobab a rare landmark among them, no
/// two baobabs nearer than the species' landmark spacing, and every baobab's wide trunk stands whole on the ground it
/// rooted on. In the seed collection because it switches the process to the Dynamic profile and other seeds.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SavannaTreeTests
{
    private const int Window = 256;

    public SavannaTreeTests() => TestContent.EnsureLoaded();

    [Theory]
    [InlineData(1337)]
    [InlineData(2024)]
    public void BaobabsStandAloneAmongTheStonePines(int seed)
    {
        RunDynamic(seed, () =>
        {
            var baobab = TreeSpeciesRegistry.Require("baobab");
            var pine = TreeSpeciesRegistry.Require("stone_pine");
            var (cx, cz) = FindSavanna();
            var pines = 0;
            var baobabs = new List<(int X, int BaseY, int Z)>();
            for (var x = cx - Window; x < cx + Window; x++)
            for (var z = cz - Window; z < cz + Window; z++)
            {
                if (!TreeGenerator.TryGetTree(x, z, out var species, out var baseY)) continue;
                if (species == pine) pines++;
                else if (species == baobab) baobabs.Add((x, baseY, z));
            }

            Assert.NotEmpty(baobabs);
            // The pines stay the savanna's common tree, the baobabs a few landmarks among them
            Assert.True(pines >= 4 * baobabs.Count, $"{pines} stone pines but {baobabs.Count} baobabs");
            var gap = baobab.Worldgen!.LandmarkSpacing;
            foreach (var a in baobabs)
            foreach (var b in baobabs)
            {
                if (a == b) continue;
                Assert.True(Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Z - b.Z)) > gap,
                    $"baobabs at ({a.X}, {a.Z}) and ({b.X}, {b.Z}) stand within {gap} blocks");
            }

            // No column of the widest trunk footprint lies under the base's ground, so no shell can hang
            var r = TreeRasterizer.BlockRadius(baobab.MaxPx);
            Assert.True(r > 0, "the baobab grows no wide trunk");
            foreach (var (x, baseY, z) in baobabs)
            for (var dx = -r; dx <= r; dx++)
            for (var dz = -r; dz <= r; dz++)
                if (TreeRasterizer.InFootprint(baobab.TrunkShape, r, dx, dz))
                    Assert.True(TreeGenerator.HeightAt(x + dx, z + dz) >= baseY - 1,
                        $"the baobab at ({x}, {baseY}, {z}) reaches over the lower column ({x + dx}, {z + dz})");
        });
    }

    [Fact]
    public void AGeneratedBaobabStandsWholeOnSolidGround()
    {
        RunDynamic(1337, () =>
        {
            var baobab = TreeSpeciesRegistry.Require("baobab");
            var (sx, sz) = FindSavanna();
            for (var x = sx - Window; x < sx + Window; x++)
            for (var z = sz - Window; z < sz + Window; z++)
            {
                if (!TreeGenerator.TryGetTree(x, z, out var species, out var baseY) || species != baobab) continue;
                int cx = x >> Chunk.SizeShift, cz = z >> Chunk.SizeShift;
                var cells = TreeWorldgenFixture.Generate(cx, cz, reverse: false, TreeGenerator.ReachChunkRadius + 1);
                Assert.True(TreeWorldgenFixture.AssertTreesIntact(cells, cx, cz) > 0);
                // Its trunk is wide where it meets the ground: more than one wood cell on the base layer
                var shape = TreeBatches.BatchShapeOf(x, z);
                var baseWood = 0;
                for (var i = 0; i < shape.WoodCount; i++)
                    if (shape.Cells[i].Y == baseY && cells[(shape.Cells[i].X, baseY, shape.Cells[i].Z)].Block == baobab.WoodId)
                        baseWood++;
                Assert.True(baseWood > 1, $"the baobab at ({x}, {baseY}, {z}) stands on {baseWood} wood cell");
                return;
            }
            Assert.Fail("no baobab near the savanna");
        });
    }

    // The savanna column nearest the origin on a coarse grid
    private static (int X, int Z) FindSavanna()
    {
        for (var r = 0; r <= 64; r++)
        for (var i = -r; i <= r; i++)
        for (var j = -r; j <= r; j++)
        {
            if (Math.Max(Math.Abs(i), Math.Abs(j)) != r) continue;
            int x = i * 32, z = j * 32;
            if (TerrainGenerator.BiomeAt(x, z) == Biome.Savanna) return (x, z);
        }
        throw new InvalidOperationException("no savanna within 2048 blocks of the origin");
    }

    private static void RunDynamic(int seed, Action body)
    {
        WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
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
