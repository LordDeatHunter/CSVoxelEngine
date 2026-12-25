using System;
using System.Collections.Generic;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Sky;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Structures.Citadels;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Garden;

/// <summary>
/// The gardens as the world generates them: at most one on a landmass and none outside a Dynamic world, nothing else of the
/// sky standing on their hill, and every generated chunk of one holding exactly the cells the point query answers, seams
/// included, with one waystone whole in it.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenWorldTests
{
    private const int Rings = 4;
    private static readonly int[] Seeds = [WorldSeed.Default, 42, 9001];

    [Fact]
    public void Gardens_stand_whole_inside_their_landmass_and_only_in_Dynamic_worlds()
    {
        foreach (var seed in Seeds)
            TestGardens.InDynamicWorld(seed, () =>
            {
                var sites = TestGardens.Near(Rings);
                Assert.NotEmpty(sites);
                foreach (var site in sites)
                {
                    Assert.True(SkyLandmasses.TryGetLandmass(site.CellX, site.CellZ, out var landmass, site.Set));
                    double dx = site.CenterX - landmass.CenterX, dz = site.CenterZ - landmass.CenterZ;
                    Assert.True(Math.Sqrt(dx * dx + dz * dz) + GardenShape.Reach <= landmass.Radius, "a plate cut off by its landmass");
                    Assert.True(site.BottomY >= SkyStoreys.LandmassBottom(site.Set) && site.TopY <= SkyStoreys.LandmassTop(site.Set),
                        "a garden out of its band");
                    Assert.True(GardenPlacement.TryFindHolding(site.CenterX, site.BaseY + 1, site.CenterZ, out var held));
                    Assert.Equal(site.Key, held.Key);
                }
            });

        TestContent.EnsureLoaded();
        Assert.Empty(TestGardens.Near(Rings));
        Assert.False(GardenPlacement.TryFindNearest(0, 0, GardenConfig.LocateRings, out _));
    }

    [Fact]
    public void No_ruin_waystone_or_citadel_stands_on_a_garden()
    {
        foreach (var seed in Seeds)
            TestGardens.InDynamicWorld(seed, () =>
            {
                foreach (var site in TestGardens.Near(Rings))
                {
                    var islands = new List<SkyIsland>();
                    SkyIslands.CollectIslands(site.MinX, site.MinZ, site.MaxX, site.MaxZ, islands);
                    foreach (var island in islands)
                    {
                        if (RuinPlacement.TryFindSkySite(island, out var template, out _, out var x, out var z, out var top))
                            Assert.False(MeetsHill(site, x - template.Half, z - template.Half, x + template.Half, z + template.Half, top),
                                $"a sky ruin on {site.Key}");
                        if (WaystonePlacement.TryFindSky(island, out _, out var waystone))
                            Assert.False(MeetsHill(site, waystone.MinX, waystone.MinZ, waystone.MaxX, waystone.MaxZ, waystone.OriginY),
                                $"a ruin's waystone on {site.Key}");
                    }
                    const int hill = (int)GardenConfig.HillRadius;
                    Assert.False(SkyCitadels.Meets(site.CenterX - hill, site.BottomY, site.CenterZ - hill, site.CenterX + hill,
                        site.TopY, site.CenterZ + hill), $"a citadel through {site.Key}");
                }
            });
    }

    // The garden's land is a disc: an island past the corner of its box is clear of it
    private static bool MeetsHill(GardenSite site, int minX, int minZ, int maxX, int maxZ, int y)
    {
        var dx = Math.Clamp(site.CenterX, minX, maxX) - site.CenterX;
        var dz = Math.Clamp(site.CenterZ, minZ, maxZ) - site.CenterZ;
        return dx * dx + dz * dz <= GardenShape.Reach * GardenShape.Reach && y >= site.BottomY && y <= site.TopY;
    }

    [Fact]
    public void Every_generated_chunk_holds_the_cells_the_point_query_answers_and_one_whole_waystone() => TestGardens.WithFirst(site =>
    {
        // The whole hill with the path before it, from under the boss's floor to over the hill's top
        const int reach = (int)(GardenConfig.RimMinBlocks - GardenConfig.BlendBlocks);
        var stones = new List<(int X, int Y, int Z)>();
        var written = 0;
        for (var cx = site.CenterX - reach >> Chunk.SizeShift; cx <= site.CenterX + reach >> Chunk.SizeShift; cx++)
        for (var cz = site.CenterZ - reach >> Chunk.SizeShift; cz <= site.CenterZ + reach >> Chunk.SizeShift; cz++)
        for (var cy = site.BaseY - GardenConfig.BossFloorDrop - GardenConfig.ShellBlocks >> Chunk.SizeShift;
             cy <= site.BaseY + GardenConfig.HillMaxRows >> Chunk.SizeShift; cy++)
        {
            var chunk = new Chunk(null!, new System.Numerics.Vector3(cx, cy, cz), generateBlockData: false);
            ChunkTerrainFill.GenerateBlockData(chunk);
            for (var lx = 0; lx < Chunk.Size; lx++)
            for (var ly = 0; ly < Chunk.Size; ly++)
            for (var lz = 0; lz < Chunk.Size; lz++)
            {
                int x = cx * Chunk.Size + lx, y = cy * Chunk.Size + ly, z = cz * Chunk.Size + lz;
                var block = chunk.GetLocalBlock(lx, ly, lz);
                if (block == GardenPalette.Waystone) stones.Add((x, y, z));
                var cell = GardenCells.CellAt(site, x, y, z);
                if (cell < 0) continue;
                written++;
                // Generation seals every loot chest after all stamps
                var state = StructureCell.StateOf(cell);
                if (BlockType.ById[StructureCell.BlockOf(cell)]?.Chest is { HasLoot: true }) state |= ChestProfile.SealedBit;
                if (StructureCell.BlockOf(cell) != block || state != chunk.GetLocalState(lx, ly, lz))
                    Assert.Fail($"({x}, {y}, {z}) holds {BlockType.ById[block]?.Name ?? "air"} where the garden puts "
                                + $"{BlockType.ById[StructureCell.BlockOf(cell)]?.Name ?? "air"}");
            }
        }
        Assert.True(written > 0);
        var stone = Assert.Single(stones);
        Assert.Equal(GardenMouth.WaystoneCell(site), stone);
        // Both halves in one chunk, so a player never finds half a stone at the edge of the loaded world
        Assert.Equal(stone.Y >> Chunk.SizeShift, stone.Y + 1 >> Chunk.SizeShift);
    });
}
