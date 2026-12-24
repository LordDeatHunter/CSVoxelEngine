using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Loot;
using VoxelEngine.Content.Structures;
using VoxelEngine.Interaction;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Pyramids;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Pyramids;

/// <summary>
/// The pyramid's dungeon rules over many seeded layouts: the main path is always walkable to the burial chamber, every
/// room is reachable, the treasury opens only through the seal, the rise and fall of its undead stand on floor, every
/// sarcophagus is one block two cells long with its mummy's place at an end of it, and a pyramid holds exactly one sealed
/// retort.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class PyramidLayoutTests
{
    // Layouts from many site hashes, sizes and entrance sides (a layout is a pure function of its site)
    private static IEnumerable<PyramidSite> Sites()
    {
        for (var i = 0; i < 40; i++)
        {
            var hash = SplitMix64.Hash(i, -i, 0x5E88);
            var halfWidth = PyramidConfig.MinHalfWidth + i % (PyramidConfig.MaxHalfWidth - PyramidConfig.MinHalfWidth + 1);
            yield return new PyramidSite(i, -i, 4000 + i * 3000, -2000, 20, halfWidth, i & 3, i % 3, hash);
        }
    }

    private static void InDynamicWorld(Action test)
    {
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            TestContent.EnsureLoaded();
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            test();
        }
        finally
        {
            WorldSeed.Apply(previousSeed, previousProfile);
        }
    }

    // The rooms reachable from the entry through links of the allowed kinds
    private static HashSet<int> Reachable(PyramidLayout layout, Func<PyramidLinkKind, bool> passable)
    {
        var seen = new HashSet<int> { layout.EntryRoom.Index };
        var queue = new Queue<int>(seen);
        while (queue.Count > 0)
        {
            var room = queue.Dequeue();
            foreach (var link in layout.Links)
            {
                if (!passable(link.Kind)) continue;
                var other = link.A == room ? link.B : link.B == room ? link.A : -1;
                if (other >= 0 && seen.Add(other)) queue.Enqueue(other);
            }
        }
        return seen;
    }

    private static bool Open(PyramidLinkKind kind) => kind is PyramidLinkKind.Door or PyramidLinkKind.Stair;

    [Fact]
    public void The_main_path_walks_from_the_entry_to_the_burial_chamber_through_open_ways_only() => InDynamicWorld(() =>
    {
        foreach (var site in Sites())
        {
            var layout = site.Layout;
            var path = layout.MainPath;
            Assert.Equal(layout.EntryRoom.Index, path[0]);
            Assert.Contains(layout.Chamber.Index, path);
            for (var i = 1; i < path.Count; i++)
            {
                var (a, b) = (path[i - 1], path[i]);
                Assert.Contains(layout.Links, l => Open(l.Kind) && (l.A == a && l.B == b || l.A == b && l.B == a));
            }
            Assert.Contains(layout.Chamber.Index, Reachable(layout, Open));
        }
    });

    [Fact]
    public void Every_room_is_reachable_and_the_treasury_only_through_the_seal() => InDynamicWorld(() =>
    {
        foreach (var site in Sites())
        {
            var layout = site.Layout;
            Assert.Equal(layout.Rooms.Count, Reachable(layout, _ => true).Count);
            Assert.DoesNotContain(layout.Treasury.Index, Reachable(layout, k => k != PyramidLinkKind.Sealed));
            var seal = Assert.Single(layout.Links, l => l.Kind == PyramidLinkKind.Sealed);
            Assert.Equal(new[] { layout.Chamber.Index, layout.Treasury.Index }.Order(), new[] { seal.A, seal.B }.Order());
        }
    });

    [Fact]
    public void A_layout_spans_several_levels_and_is_a_pure_function_of_its_site() => InDynamicWorld(() =>
    {
        foreach (var site in Sites())
        {
            Assert.True(site.Layout.Rooms.Select(r => r.Level).Distinct().Count() >= 3);
            var again = new PyramidSite(site.CellX, site.CellZ, site.CenterX, site.CenterZ, site.BaseY, site.HalfWidth,
                site.Entrance, site.SunkSide, site.Hash);
            Assert.Equal(site.Layout.Rooms.Select(r => (r.Kind, r.Level, r.U0, r.V0)),
                again.Layout.Rooms.Select(r => (r.Kind, r.Level, r.U0, r.V0)));
            Assert.Equal(site.Layout.Links, again.Layout.Links);
        }
    });

    [Fact]
    public void Every_mummy_and_the_pharaoh_stand_in_open_air_on_floor() => InDynamicWorld(() =>
    {
        foreach (var site in Sites().Take(12))
        {
            var features = site.Features;
            Assert.NotEmpty(features.Sarcophagi);
            foreach (var feet in features.Sarcophagi.Select(s => s.Feet).Append(features.ThroneFeet))
            {
                var (x, y, z) = feet.BlockCell();
                Assert.True(IsAir(site, x, y, z) && IsAir(site, x, y + 1, z), $"{feet} is not open: {Name(site, x, y, z)} / {Name(site, x, y + 1, z)} in {site.Features.RoomAt(x, y, z)?.Kind} of site {site.CellX}");
                Assert.False(IsAir(site, x, y - 1, z), $"{feet} has no floor");
            }
        }
    });

    [Fact]
    public void Every_sarcophagus_is_one_block_head_to_foot_whichever_way_it_lies() => InDynamicWorld(() =>
    {
        var head = ContentRegistry.RequireBlock("sarcophagus");
        var facings = new HashSet<byte>();
        foreach (var site in Sites().Take(12))
        {
            // Every half standing anywhere in the pyramid has its other half beside it, with its own state byte
            int heads = 0, feet = 0;
            for (var x = site.MinX; x <= site.MaxX; x++)
            for (var z = site.MinZ; z <= site.MaxZ; z++)
            for (var y = site.BottomY; y <= site.WriteTopY; y++)
            {
                var cell = PyramidCells.CellAt(site, x, y, z);
                if (cell < 0) continue;
                var id = StructureCell.BlockOf(cell);
                if (id != head.Id && id != head.SideHalfId) continue;
                if (id == head.Id) heads++;
                else feet++;
                var state = StructureCell.StateOf(cell);
                Assert.True(TallBlock.TryGetPartner(id, state, new System.Numerics.Vector3(x, y, z), out var other, out var otherId));
                var partner = PyramidCells.CellAt(site, (int)other.X, (int)other.Y, (int)other.Z);
                Assert.True(partner >= 0 && StructureCell.BlockOf(partner) == otherId && StructureCell.StateOf(partner) == state,
                    $"the {head.Name} half at ({x}, {y}, {z}) of site {site.CellX} stands alone");
                facings.Add(state);
            }
            Assert.Equal(heads, feet);
            // The features list each of them once, the false burial chamber's empty one with those that hold a mummy
            Assert.Equal(heads, site.Features.Coffins.Count);
            Assert.True(site.Features.Coffins.Count >= site.Features.Sarcophagi.Count);
        }
        Assert.Equal(4, facings.Count);
    });

    [Fact]
    public void Every_mummy_stands_up_at_an_end_of_its_own_sarcophagus() => InDynamicWorld(() =>
    {
        foreach (var site in Sites().Take(12))
        {
            var claimed = new HashSet<PyramidCoffin>();
            foreach (var sarcophagus in site.Features.Sarcophagi)
            {
                var feet = sarcophagus.Feet.BlockCell();
                // In line with the coffin, on the floor one cell past its head or its foot
                var own = site.Features.Coffins.Where(c =>
                {
                    var (dx, dz) = (c.Foot.X - c.Head.X, c.Foot.Z - c.Head.Z);
                    return feet == (c.Foot.X + dx, c.Foot.Y, c.Foot.Z + dz) || feet == (c.Head.X - dx, c.Head.Y, c.Head.Z - dz);
                }).ToList();
                Assert.True(own.Count > 0, $"the mummy at {sarcophagus.Feet} of site {site.CellX} rises beside no sarcophagus");
                claimed.UnionWith(own);
            }
            Assert.True(claimed.Count >= site.Features.Sarcophagi.Count);
        }
    });

    private static string Name(PyramidSite site, int x, int y, int z)
    {
        var cell = PyramidCells.CellAt(site, x, y, z);
        return cell < 0 ? "none" : BlockType.ById[StructureCell.BlockOf(cell)]?.Name ?? "?";
    }

    private static bool IsAir(PyramidSite site, int x, int y, int z)
    {
        var cell = PyramidCells.CellAt(site, x, y, z);
        return cell >= 0 && StructureCell.BlockOf(cell) == BlockType.Air;
    }

    [Fact]
    public void A_pyramid_holds_exactly_one_sealed_retort() => InDynamicWorld(() =>
    {
        var retort = ContentRegistry.Require("item/sealed_retort");
        foreach (var site in Sites().Take(6))
        {
            var retorts = 0;
            for (var x = site.MinX; x <= site.MaxX; x++)
            for (var z = site.MinZ; z <= site.MaxZ; z++)
            for (var y = site.BottomY; y <= site.WriteTopY; y++)
            {
                var cell = PyramidCells.CellAt(site, x, y, z);
                if (cell < 0 || BlockType.ById[StructureCell.BlockOf(cell)]?.Chest is not { } chest) continue;
                var table = chest.TableFor((byte)(StructureCell.StateOf(cell) | ChestProfile.SealedBit));
                if (table == null || ContentRegistry.LootTables.GetValueOrDefault(table) is not { } loot) continue;
                var into = new List<ushort>();
                loot.Roll(new LootContext(x, y, z), into);
                retorts += into.Count(id => id == retort);
            }
            Assert.Equal(1, retorts);
        }
    });

    [Fact]
    public void Every_sealed_off_side_room_opens_through_one_layer_of_mineable_plug() => InDynamicWorld(() =>
    {
        var pickaxe = ContentRegistry.RequireItem("primitive_pickaxe");
        var plugged = 0;
        foreach (var site in Sites())
        {
            var layout = site.Layout;
            var open = Reachable(layout, Open);
            // Every room the open ways miss, but the treasury (which the conquest opens), is behind a mineable mouth
            foreach (var room in layout.Rooms)
            {
                if (open.Contains(room.Index) || room.Index == layout.Treasury.Index) continue;
                Assert.Contains(layout.Links, l => l.Kind is PyramidLinkKind.Plugged or PyramidLinkKind.Hidden
                    && (l.B == room.Index && open.Contains(l.A) || l.A == room.Index && open.Contains(l.B)));
            }

            foreach (var link in layout.Links.Where(l => l.Kind == PyramidLinkKind.Plugged))
            {
                plugged++;
                var host = layout.Rooms[link.A];
                var sealedRoom = layout.Rooms[link.B];
                Assert.DoesNotContain(sealedRoom.Index, layout.MainPath);
                Assert.DoesNotContain(sealedRoom.Index, open);

                // The mouth: the host's wall cells facing the sealed room, three wide on the host's middle line
                var du = Math.Sign(sealedRoom.CenterU - host.CenterU);
                var dv = Math.Sign(sealedRoom.CenterV - host.CenterV);
                var wallU = du > 0 ? host.U1 + 1 : du < 0 ? host.U0 - 1 : host.CenterU;
                var wallV = dv > 0 ? host.V1 + 1 : dv < 0 ? host.V0 - 1 : host.CenterV;
                for (var h = 1; h <= 3; h++)
                {
                    for (var across = -1; across <= 1; across++)
                    {
                        var plug = Block(site, wallU + (du == 0 ? across : 0), host.FloorY + h, wallV + (dv == 0 ? across : 0));
                        Assert.False(BlockType.IsSiteLocked(plug));
                        Assert.True(Mining.CanMine(plug, pickaxe));
                    }
                    // One layer of cracked brick: nothing locked in front of it in the host room (a collapsed passage's
                    // sand may lie there), the open passage to the sealed room behind it
                    Assert.False(BlockType.IsSiteLocked(Block(site, wallU - du, host.FloorY + h, wallV - dv)));
                    Assert.Equal(BlockType.Air, Block(site, wallU + du, host.FloorY + h, wallV + dv));
                }

                // And the room behind it holds loot
                var chests = 0;
                for (var u = sealedRoom.U0; u <= sealedRoom.U1; u++)
                for (var v = sealedRoom.V0; v <= sealedRoom.V1; v++)
                for (var y = sealedRoom.FloorY + 1; y < sealedRoom.CeilingY; y++)
                    if (Block(site, u, y, v) == ContentRegistry.RequireBlock("pyramid_chest").Id) chests++;
                Assert.True(chests > 0);
            }
        }
        Assert.True(plugged > 0);
    });

    private static ushort Block(PyramidSite site, int u, int y, int v)
    {
        var cell = PyramidCells.CellAtLocal(site, u, y, v);
        return cell >= 0 ? StructureCell.BlockOf(cell) : BlockType.Air;
    }

    [Fact]
    public void No_ground_shows_in_the_porchs_back_wall_or_the_tunnel() => InDynamicWorld(() =>
    {
        foreach (var site in Sites())
        {
            var face = -site.HalfWidth;
            for (var h = 0; h < PyramidShape.LintelRise; h++)
            for (var v = -PyramidShape.PorchHalfWidth; v <= PyramidShape.PorchHalfWidth; v++)
            {
                // The pyramid writes the whole front itself, and the ground over the tunnel all the way in
                Assert.NotEqual(StructureCell.None, PyramidCells.CellAtLocal(site, face, site.BaseY + h, v));
                if (Math.Abs(v) > 2) continue;
                for (var u = face; u < site.Layout.EntryRoom.U0; u++)
                    Assert.NotEqual(StructureCell.None, PyramidCells.CellAtLocal(site, u, site.BaseY + h, v));
            }
        }
    });

    [Fact]
    public void The_chunk_stamp_writes_what_the_point_query_answers_across_every_seam() => InDynamicWorld(() =>
    {
        foreach (var site in Sites().Take(4))
        {
            var reach = site.HalfWidth + 16;
            for (var cx = Floor(site.CenterX - reach); cx <= Floor(site.CenterX + reach); cx++)
            for (var cz = Floor(site.CenterZ - reach); cz <= Floor(site.CenterZ + reach); cz++)
            for (var cy = Floor(site.BottomY); cy <= Floor(site.WriteTopY); cy++)
            {
                var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
                byte[]? state = null;
                PyramidCells.StampSite(blocks, ref state, cx * Chunk.Size, cy * Chunk.Size, cz * Chunk.Size, site);
                for (var lx = 0; lx < Chunk.Size; lx++)
                for (var ly = 0; ly < Chunk.Size; ly++)
                for (var lz = 0; lz < Chunk.Size; lz++)
                {
                    var cell = PyramidCells.CellAt(site, cx * Chunk.Size + lx, cy * Chunk.Size + ly, cz * Chunk.Size + lz);
                    var expected = cell >= 0 ? StructureCell.BlockOf(cell) : BlockType.Air;
                    Assert.Equal(expected, blocks[Chunk.Idx(lx, ly, lz)]);
                }
            }
        }
    });

    private static int Floor(int world) => (int)Math.Floor(world / (double)Chunk.Size);
}
