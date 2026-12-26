using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content;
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
/// least its minimum floors and lies buried, its way in never opening into the heart; a shaft hangs its rope unbroken from
/// the entrance's anchor into the top floor, an adit's tunnel runs open across its whole passage from its room to a door
/// over ground at its floor; and the stamp equals the point query across every chunk seam, writing nothing outside the site.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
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
            d => d.Adit = new AditDefinition { MaxLength = 12, Lining = "oak_planks", Beam = "oak_support_beam", Door = "oak_planks" },
            d => d.Adit = new AditDefinition { MaxLength = 1, Lining = "oak_planks", Beam = "oak_support_beam", Door = "oak_door" },
            d => d.MapIcon = "no_such_icon",
            d =>
            {
                d.MapIcon = "hideout";
                d.MapLabel = null;
            },
            d => d.Banner = new DungeonBannerDefinition { Icon = "catacombs", Color = [1, 2, 3] },
            d => d.Banner = new DungeonBannerDefinition { Title = "Test", Icon = "no_such_emblem", Color = [1, 2, 3] },
            d => d.Banner = new DungeonBannerDefinition { Title = "Test", Icon = "catacombs", Color = [1, 2, 256] },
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
    public void ASiteLaysItsHeartFirstAndKeepsItsFloorsBuried()
    {
        foreach (var site in Sites(6))
        {
            var spec = site.Spec;
            var first = site.Layout.Rooms[0];
            Assert.Equal(0, first.Floor);
            if (spec.Heart != null) Assert.Same(spec.Heart, first.Template);
            Assert.InRange(site.Layout.Floors, spec.MinFloors, spec.MaxFloors);
            Assert.True(site.FloorY > WorldGenerationConfig.BarrierTopY);
            if (site.Shaft is { } shaft)
            {
                Assert.InRange(shaft.GroundY - site.CeilingY, spec.MinCover, spec.MaxCover);
                Assert.Equal(RuinPlacement.HeightAt(shaft.X, shaft.Z), shaft.GroundY);
                Assert.True(spec.Allows(TerrainGenerator.BiomeAt(shaft.X, shaft.Z)));
            }
        }
    }

    [Fact]
    public void TheWayInNeverOpensIntoTheHeart()
    {
        foreach (var site in Sites(6))
        {
            var heart = site.Layout.Rooms[0];
            if (site.Layout.Rooms.Count(r => r.Floor == site.Layout.Floors - 1) < 2) continue;
            if (site.Shaft is { } shaft)
                Assert.False(site.Layout.RoomAt(heart.Floor, shaft.X - site.CenterX, shaft.Z - site.CenterZ) == heart);
            if (site.Tunnel is { } way) Assert.False(heart.Covers(way.WallX - site.CenterX, way.WallZ - site.CenterZ));
        }
    }

    [Fact]
    public void TheRopeHangsUnbrokenFromTheAnchorIntoTheTopFloor()
    {
        foreach (var site in Sites(6))
        {
            if (site.Shaft is not { } shaft) continue;
            var anchor = DungeonGenerator.CellAt(site, shaft.X, shaft.AnchorY, shaft.Z);
            Assert.True(BlockType.ById[StructureCell.BlockOf(anchor)]!.Solid, $"{site.Spec.Name}: nothing to hang the rope from");
            for (var y = shaft.RopeBottomY; y < shaft.AnchorY; y++)
                Assert.Equal(shaft.Access.Rope, StructureCell.BlockOf(DungeonGenerator.CellAt(site, shaft.X, y, shaft.Z)));

            // The rope reaches below the top ceiling, into the room, and ends over something or at the floor
            Assert.True(shaft.RopeBottomY < site.CeilingY);
            Assert.True(shaft.RopeBottomY >= site.FloorY + site.Layout.FloorRow(site.Layout.Floors - 1) + 1);
        }
    }

    [Fact]
    public void ATunnelRunsOpenFromItsRoomToItsMouthOverGroundAtItsFloor()
    {
        var tunnels = 0;
        foreach (var site in Sites(6))
        {
            if (site.Spec.Access is not AditAccess adit) continue;
            Assert.NotNull(site.Tunnel);
            var t = site.Tunnel;
            tunnels++;
            // Head room all the way and across the passage: a half step under it on a climbing tunnel's odd cells,
            // and each cell's floor at most one row over the last, so it can be walked
            var (sideX, sideZ) = (t.DirZ, t.DirX);
            for (var k = 1; k < t.Length; k++)
            for (var s = -t.HalfWidth; s <= t.HalfWidth; s++)
            {
                var (cx, cz) = (t.WallX + t.DirX * k + sideX * s, t.WallZ + t.DirZ * k + sideZ * s);
                var stepped = t.Climbs && k % 2 == 1;
                for (var dy = stepped ? 2 : 1; dy <= t.Height; dy++)
                    Assert.Equal(BlockType.Air, StructureCell.BlockOf(DungeonGenerator.CellAt(site, cx, t.FloorAt(k) + dy, cz)));
                if (stepped) Assert.Equal(adit.Step, StructureCell.BlockOf(DungeonGenerator.CellAt(site, cx, t.FloorAt(k) + 1, cz)));
                Assert.InRange(t.FloorAt(k + 1) - t.FloorAt(k), 0, 1);
            }
            // The room wall it leaves through is open across the passage as high as the set's doors
            for (var s = -t.HalfWidth; s <= t.HalfWidth; s++)
            for (var dy = 1; dy <= site.Layout.DoorHeight; dy++)
                Assert.Equal(BlockType.Air, StructureCell.BlockOf(
                    DungeonGenerator.CellAt(site, t.WallX + sideX * s, t.FloorY + dy, t.WallZ + sideZ * s)));

            var mouth = StructureCell.BlockOf(DungeonGenerator.CellAt(site, t.WallX + t.DirX * t.Length,
                t.FloorAt(t.Length) + 1, t.WallZ + t.DirZ * t.Length));
            Assert.Equal(adit.Door, mouth);
            var outsideX = t.WallX + t.DirX * (t.Length + 1);
            var outsideZ = t.WallZ + t.DirZ * (t.Length + 1);
            // The door's own cell is open to the cell in front of it: the ground there tops out at the mouth's floor row
            Assert.True(RuinPlacement.HeightAt(outsideX, outsideZ) <= t.FloorAt(t.Length),
                "the cell in front of the door is open air above the ground");
        }
        Assert.True(tunnels > 0, "no adit dungeon found");
    }

    [Fact]
    public void ALinkedOutpostsShaftHangsItsRopeToTheHallFloorAndNeverWallsTheHall()
    {
        var links = 0;
        for (var cx = -10; cx <= 10; cx++)
        for (var cz = -10; cz <= 10; cz++)
        {
            if (OutpostShafts.Of(cx, cz) is not { } link) continue;
            links++;
            var (opening, ceilingY, site) = link;
            Assert.InRange(opening.GroundY - ceilingY, 3, WorldFeatureConfig.DungeonOutpostShaftMaxDepth);
            Assert.Equal(site.FloorY + 1, opening.RopeBottomY);
            for (var y = opening.RopeBottomY; y < opening.AnchorY; y++)
                Assert.Equal(opening.Access.Rope,
                    StructureCell.BlockOf(DungeonGenerator.ShaftCell(opening, opening.X, y, opening.Z, ceilingY)));

            // The stamp keeps the lining out of the hall's open cells
            for (var y0 = (opening.RopeBottomY & ~Chunk.SizeMask); y0 <= opening.TopY; y0 += Chunk.Size)
            {
                var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
                byte[]? state = null;
                var x0 = opening.X & ~Chunk.SizeMask;
                var z0 = opening.Z & ~Chunk.SizeMask;
                OutpostShafts.Stamp(blocks, ref state, x0, y0, z0);
                for (var x = 0; x < Chunk.Size; x++)
                for (var y = 0; y < Chunk.Size; y++)
                for (var z = 0; z < Chunk.Size; z++)
                    if (blocks[Chunk.Idx(x, y, z)] == opening.Access.Wall && site.Holds(x0 + x, y0 + y, z0 + z))
                        Assert.Fail($"the shaft's lining walls the hall at ({x0 + x}, {y0 + y}, {z0 + z})");
            }
        }
        Assert.True(links > 0, "no outpost got a shaft");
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

    [Fact]
    public void EveryRoomOfTheDeepForgeHallIsWebbedAndHoldsABrood()
    {
        var web = ContentRegistry.RequireBlock("cobweb").Id;
        var brood = ContentRegistry.RequireBlock("spider_egg_sac").Id;
        var rooms = StructureRegistry.RoomsOf("forge_hall");
        Assert.NotEmpty(rooms);
        foreach (var room in rooms)
        {
            int webs = 0, sacs = 0;
            for (var y = 0; y < room.Height; y++)
            for (var z = 0; z < room.Size; z++)
            for (var x = 0; x < room.Size; x++)
            {
                var id = StructureCell.BlockOf(room.CellAt(0, x, y, z));
                if (id == web) webs++;
                else if (id == brood) sacs++;
            }

            Assert.True(webs >= 2, $"{room.Name}: no cobwebs");
            Assert.True(sacs >= 1, $"{room.Name}: no egg sac to hatch spiders");
        }
    }

    [Fact]
    public void TheHeadframeRoofIsAFrameRestingOnItsCornerPosts()
    {
        var frame = StructureRegistry.All.Single(t => t.Name == "mineshaft_headframe");
        var last = frame.Size - 1;
        for (var turns = 0; turns < 4; turns++)
        {
            bool Solid(int x, int y, int z)
            {
                var cell = frame.CellAt(turns, x, y, z);
                return cell >= 0 && StructureCell.BlockOf(cell) != 0;
            }

            // The roof row is the top of the corner posts; the beams must run edge to edge on it, and every corner holds a post under it
            var roof = 0;
            for (var y = 0; y < frame.Height; y++) if (Solid(0, y, 0)) roof = y;
            foreach (var (cx, cz) in new[] { (0, 0), (last, 0), (0, last), (last, last) })
                Assert.True(Solid(cx, roof - 1, cz) && Solid(cx, roof, cz), $"turn {turns}: a corner post does not hold the roof");
            for (var i = 0; i <= last; i++)
            {
                Assert.True(Solid(i, roof, 0) && Solid(i, roof, last), $"turn {turns}: gap in a roof edge along x");
                Assert.True(Solid(0, roof, i) && Solid(last, roof, i), $"turn {turns}: gap in a roof edge along z");
            }
        }
    }

    private static int Floor(int v) => v & ~Chunk.SizeMask;
}
