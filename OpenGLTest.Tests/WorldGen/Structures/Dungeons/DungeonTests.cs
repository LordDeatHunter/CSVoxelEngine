using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Dungeons;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Structures.Dungeons;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Structures.Dungeons;

/// <summary>
/// The buried dungeons (<see cref="DungeonLoader"/>, <see cref="DungeonPlacement"/>, <see cref="DungeonGenerator"/>): a bad
/// dungeon file is refused naming itself; every placed site lays its heart first at the bottom floor's center, keeps at
/// least its minimum floors, lies buried under its cover with its entrance on the ground over the shaft, and hangs its rope
/// unbroken from the entrance's anchor into the top floor; and the stamp equals the point query across every chunk seam,
/// writing nothing outside the site.
/// </summary>
[Collection("Worldgen seed")]
public sealed class DungeonTests
{
    public DungeonTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    private static List<DungeonSite> Sites(int want)
    {
        var sites = new List<DungeonSite>();
        foreach (var spec in DungeonRegistry.All)
        for (var r = 0; r < 12 && sites.Count(s => s.Spec == spec) < want; r++)
        for (var cx = -r; cx <= r; cx++)
        for (var cz = -r; cz <= r; cz++)
        {
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) != r) continue;
            if (DungeonPlacement.SiteOf(spec, cx, cz) is { } site) sites.Add(site);
        }

        Assert.NotEmpty(DungeonRegistry.All);
        foreach (var spec in DungeonRegistry.All)
            Assert.True(sites.Any(s => s.Spec == spec), $"no {spec.Name} found");
        return sites;
    }

    private static DungeonDefinition Valid() => new()
    {
        Set = "catacombs", Entrance = "catacomb_entrance", CellShift = 9, Chance = 0.5f, Floors = [2, 3],
        MaxRooms = [4], MaxExtent = 20, Cover = [4, 6], ShaftWall = "stone_bricks", ShaftRope = "rope",
    };

    [Fact]
    public void ABadDungeonFileIsRefusedNamingItself()
    {
        DungeonLoader.Compile("test", 0, Valid(), "test.json");
        var cases = new Action<DungeonDefinition>[]
        {
            d => d.Set = "no_such_set",
            d => d.Heart = "ruined_hall",
            d => d.Entrance = "catacomb_crypt",
            d => d.Floors = [3, 2],
            d => d.Cover = [0, 4],
            d => d.MaxExtent = 2,
            d => d.ShaftRope = "no_such_block",
            d => d.Biomes = ["ocean"],
        };
        foreach (var breakIt in cases)
        {
            var d = Valid();
            breakIt(d);
            var error = Assert.Throws<InvalidOperationException>(() => DungeonLoader.Compile("test", 0, d, "bad/dungeon.json"));
            Assert.Contains("bad/dungeon.json", error.Message);
        }
    }

    [Fact]
    public void ASiteLaysItsHeartFirstAndKeepsItsFloorsBuriedUnderItsEntrance()
    {
        foreach (var site in Sites(6))
        {
            var spec = site.Spec;
            var first = site.Layout.Rooms[0];
            Assert.Equal(0, first.Floor);
            if (spec.Heart != null) Assert.Same(spec.Heart, first.Template);
            Assert.InRange(site.Layout.Floors, spec.MinFloors, spec.MaxFloors);
            Assert.InRange(site.GroundY - site.CeilingY, spec.MinCover, spec.MaxCover);
            Assert.Equal(RuinPlacement.HeightAt(site.ShaftX, site.ShaftZ), site.GroundY);
            Assert.True(spec.Allows(TerrainGenerator.BiomeAt(site.ShaftX, site.ShaftZ)));
            Assert.True(site.FloorY > WorldGenerationConfig.BarrierTopY);
        }
    }

    [Fact]
    public void TheRopeHangsUnbrokenFromTheAnchorIntoTheTopFloor()
    {
        foreach (var site in Sites(6))
        {
            var spec = site.Spec;
            var anchor = DungeonGenerator.CellAt(site, site.ShaftX, site.AnchorY, site.ShaftZ);
            Assert.True(BlockType.ById[StructureCell.BlockOf(anchor)]!.Solid, $"{spec.Name}: nothing to hang the rope from");
            for (var y = site.RopeBottomY; y < site.AnchorY; y++)
                Assert.Equal(spec.ShaftRope, StructureCell.BlockOf(DungeonGenerator.CellAt(site, site.ShaftX, y, site.ShaftZ)));

            // The rope reaches below the top ceiling, into the room, and ends over something or at the floor
            Assert.True(site.RopeBottomY < site.CeilingY);
            Assert.True(site.RopeBottomY >= site.FloorY + site.Layout.FloorRow(site.Layout.Floors - 1) + 1);
        }
    }

    [Fact]
    public void TheStampEqualsThePointQueryAcrossChunkSeams()
    {
        const ushort sentinel = 1;
        var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        var wrote = 0;
        foreach (var site in Sites(1).Take(1))
        for (var x0 = Floor(site.MinX - 1); x0 <= site.MaxX + 1; x0 += Chunk.Size)
        for (var z0 = Floor(site.MinZ - 1); z0 <= site.MaxZ + 1; z0 += Chunk.Size)
        for (var y0 = Floor(site.BottomY - 1); y0 <= site.TopY + 1; y0 += Chunk.Size)
        {
            Array.Fill(blocks, sentinel);
            byte[]? state = null;
            DungeonPlacement.Stamp(blocks, ref state, x0, y0, z0);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var i = Chunk.Idx(x, y, z);
                var inside = x0 + x >= site.MinX && x0 + x <= site.MaxX && z0 + z >= site.MinZ && z0 + z <= site.MaxZ
                             && y0 + y >= site.BottomY && y0 + y <= site.TopY;
                var cell = inside ? DungeonGenerator.CellAt(site, x0 + x, y0 + y, z0 + z) : StructureCell.None;
                if (cell < 0)
                {
                    Assert.Equal(sentinel, blocks[i]);
                    continue;
                }
                Assert.Equal(StructureCell.BlockOf(cell), blocks[i]);
                Assert.Equal(StructureCell.StateOf(cell), state?[i] ?? 0);
                wrote++;
            }
        }
        Assert.True(wrote > 0);
    }

    private static int Floor(int v) => v & ~Chunk.SizeMask;
}
