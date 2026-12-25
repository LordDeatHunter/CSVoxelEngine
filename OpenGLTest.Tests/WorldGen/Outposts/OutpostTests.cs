using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Interaction;
using VoxelEngine.Simulation.Lanterns;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Outposts;
using VoxelEngine.WorldGen.Structures;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Outposts;

/// <summary>
/// The abandoned outposts' rules over a generated site (Dynamic, the profile that builds them): a site is a pure
/// function of its cell, sits under its cover and over the barrier, and what its chunks stamp holds together across
/// their seams: every timber post stands on something, every rope and hanging lantern hangs from something, every
/// standing lantern stands on something, the hall's center is open floor (where <c>/locate outpost</c> lands), and a
/// Legacy world builds none.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class OutpostTests : IDisposable
{
    private readonly ITestOutputHelper _output;

    public OutpostTests(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    private static OutpostSite Nearest()
    {
        Assert.True(OutpostSites.TryFindNearest(0, 0, OutpostConfig.LocateRings, out var site), "no outpost near the origin");
        return site;
    }

    [Fact]
    public void ASiteIsAPureFunctionOfItsCellUnderItsCoverAndOverTheBarrier()
    {
        var site = Nearest();
        _output.WriteLine($"outpost: center {site.CenterX},{site.FloorY},{site.CenterZ}, {site.Huts.Length} huts, "
                          + $"{site.Galleries.Length} galleries");
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        Assert.True(OutpostSites.TryGetSite(site.CellX, site.CellZ, out var again));
        Assert.Equal((site.CenterX, site.CenterY, site.CenterZ, site.FloorY, site.RadiusX, site.RadiusZ, site.Hash),
            (again.CenterX, again.CenterY, again.CenterZ, again.FloorY, again.RadiusX, again.RadiusZ, again.Hash));
        Assert.Equal(site.Galleries, again.Galleries);

        Assert.True(site.FloorY > WorldGenerationConfig.BarrierTopY);
        Assert.True(site.CenterY + site.RadiusUp < RuinPlacement.HeightAt(site.CenterX, site.CenterZ));
        Assert.True(site.Galleries.Length >= 2, "an outpost has two galleries at least");
        Assert.True(site.Huts.Length >= OutpostConfig.MinHuts);
    }

    [Fact]
    public void WhatAnOutpostStampsHoldsTogetherAcrossItsChunks()
    {
        var site = Nearest();
        var world = new Region(site);
        ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;
        ushort beam = Id("oak_support_beam"), rope = Id("rope");

        int posts = 0, ropes = 0, lanterns = 0, beams = 0;
        foreach (var (x, y, z, id, state) in world.Cells())
        {
            if (id == beam && (state & Placement.UprightHollow) != 0)
            {
                posts++;
                var below = world.At(x, y - 1, z);
                Assert.True(BlockType.IsSolid(below), $"the post at ({x}, {y}, {z}) stands on nothing");
            }
            else if (id == rope)
            {
                ropes++;
                var above = world.At(x, y + 1, z);
                Assert.True(above == rope || BlockType.IsSolid(above), $"the rope cell ({x}, {y}, {z}) hangs from nothing");
            }
            else if (LanternState.IsLantern(id))
            {
                lanterns++;
                var holder = world.At(x, (state & 1) != 0 ? y - 1 : y + 1, z);
                Assert.True(BlockType.IsSolid(holder), $"the lantern at ({x}, {y}, {z}) (state {state}) is held by nothing");
                Assert.True(BlockType.Emission[id] > 0, $"the lantern at ({x}, {y}, {z}) is generated dark");
            }
            else if (id == beam)
            {
                beams++;
            }
        }

        _output.WriteLine($"{posts} posts, {beams} beams, {ropes} rope cells, {lanterns} lanterns");
        Assert.True(posts > 0 && beams > 0 && lanterns > 0, "an outpost has props, beams and lanterns");

        // The hall's center: open floor two high over something to stand on
        Assert.Equal(BlockType.Air, world.At(site.CenterX, site.FloorY, site.CenterZ));
        Assert.Equal(BlockType.Air, world.At(site.CenterX, site.FloorY + 1, site.CenterZ));
        Assert.True(BlockType.IsSolid(world.At(site.CenterX, site.FloorY - 1, site.CenterZ)));
        Assert.True(StructureLocator.TryFindOutpost(0, 0, OutpostConfig.LocateRings, out var found));
        Assert.Equal((site.CenterX, site.FloorY, site.CenterZ), (found.X, found.Y, found.Z));
    }

    [Fact]
    public void ItsOreCratesHoldTheOresOfItsDepthOnSolidFloorAndLeaveTheLanesClear()
    {
        var site = Nearest();
        var world = new Region(site);
        int hall = 0, gallery = 0;

        void Check(int x, int y, int z, ushort id)
        {
            Assert.True(id == OutpostCrates.Coal || OutpostCrates.FoundAt(id, site.FloorY),
                $"{BlockType.ById[id].Name} at ({x}, {y}, {z}): its ore has no veins at the hall's depth");
            Assert.True(BlockType.IsSolid(world.At(x, y - 1, z)), $"the ore crate at ({x}, {y}, {z}) stands on nothing");
        }

        foreach (var (x, y, z, id, _) in world.Cells())
        {
            if (!OutpostCrates.IsOreCrate(id) || !site.Holds(x, y, z)) continue;
            hall++;
            Check(x, y, z, id);
            // The lanes cross the center three wide along both axes
            Assert.True(Math.Abs(x - site.CenterX) >= 2 && Math.Abs(z - site.CenterZ) >= 2,
                $"the ore crate at ({x}, {y}, {z}) stands in a lane");
        }

        foreach (var lane in site.Galleries)
        for (var t = lane.Start; t <= lane.End; t++)
        {
            var here = 0;
            for (var side = -1; side <= 1; side++)
            {
                var (x, z) = lane.Column(site.CenterX, site.CenterZ, t, side);
                var id = world.At(x, site.FloorY, z);
                if (!OutpostCrates.IsOreCrate(id) || site.Holds(x, site.FloorY, z)) continue;
                Assert.NotEqual(0, side);
                here++;
                gallery++;
                Check(x, site.FloorY, z, id);
            }
            Assert.True(here <= 1, "a gallery keeps two lanes clear beside a crate");
        }

        _output.WriteLine($"ore crates: {hall} in the hall, {gallery} in the galleries, site ore "
                          + BlockType.ById[OutpostCrates.SiteOre(site)].Name);
        Assert.True(hall + gallery > 0, "an outpost holds ore crates");
    }

    [Fact]
    public void ItsCracksOpenOffTheHallAndNeverCrossAGallery()
    {
        // Several sites, so the rule holds whatever the rolls
        var checkedCracks = 0;
        for (var cx = -3; cx <= 3; cx++)
        for (var cz = -3; cz <= 3; cz++)
        {
            if (!OutpostSites.TryGetSite(cx, cz, out var site)) continue;
            Assert.InRange(site.Cracks.Length, OutpostConfig.MinCracks, OutpostConfig.MaxCracks);
            foreach (var crack in site.Cracks)
            {
                checkedCracks++;
                var first = crack.Nodes[0].Center;
                Assert.True(site.ShellDistance((int)first.X, site.FloorY + 1, (int)first.Z) < 1f, "a crack starts outside the hall");
                foreach (var node in crack.Nodes)
                foreach (var gallery in site.Galleries)
                {
                    // Along the gallery's heading and across it, from the hall's center
                    var dx = node.Center.X - (site.CenterX + 0.5f);
                    var dz = node.Center.Z - (site.CenterZ + 0.5f);
                    var along = dx * gallery.DirX + dz * gallery.DirZ;
                    var across = MathF.Abs(-dx * gallery.DirZ + dz * gallery.DirX);
                    if (along < gallery.Start || along > gallery.End + 1) continue;
                    Assert.True(across > 1.5f + node.Radius, $"a crack node at {node.Center} cuts into a gallery's lane");
                }
            }
        }
        Assert.True(checkedCracks > 0, "no site near the origin had a crack");
    }

    [Fact]
    public void AChunkOutsideTheGalleryBandIsTheSameWithoutThePlan()
    {
        // The chunks round every gallery's lanes, from two chunks under its band to two over it: the gated fill (which
        // reads the plan only inside OutpostPlans.GalleryBand) must equal the ungated one (which digs every gallery
        // into every chunk), and the sample must hold chunks on both sides of the band
        var site = Nearest();
        var band = OutpostPlans.GalleryBand(site);
        var columns = new HashSet<(int, int)>();
        foreach (var gallery in site.Galleries)
        for (var t = gallery.Start; t <= gallery.End + 1; t++)
        for (var side = -2; side <= 2; side++)
        {
            var (x, z) = gallery.Column(site.CenterX, site.CenterZ, t, side);
            columns.Add((x >> Chunk.SizeShift, z >> Chunk.SizeShift));
        }

        int inside = 0, outside = 0;
        foreach (var (cx, cz) in columns)
        for (var cy = (band.Min >> Chunk.SizeShift) - 2; cy <= (band.Max >> Chunk.SizeShift) + 2; cy++)
        {
            var gated = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
            var ungated = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
            ChunkTerrainFill.GenerateBlockData(gated);
            ChunkTerrainFill.GenerateBlockData(ungated, stampGates: false);
            Assert.True(gated.Storage.ToDense().AsSpan().SequenceEqual(ungated.Storage.ToDense()), $"blocks differ at chunk {cx},{cy},{cz}");
            Assert.True(gated.StateArray is null ? ungated.StateArray is null
                    : ungated.StateArray is not null && gated.StateArray.AsSpan().SequenceEqual(ungated.StateArray),
                $"state differs at chunk {cx},{cy},{cz}");
            if (band.Reaches(cy << Chunk.SizeShift)) inside++;
            else outside++;
        }

        Assert.True(inside > 0 && outside > 0, "the sample did not hold chunks both inside and outside the band");
    }

    [Fact]
    public void ALegacyWorldBuildsNoOutpostCells()
    {
        var site = Nearest();
        WorldSeed.Apply(WorldSeed.Default);
        var chunk = new Chunk(null!, new Vector3(site.CenterX >> Chunk.SizeShift, site.FloorY >> Chunk.SizeShift,
            site.CenterZ >> Chunk.SizeShift), generateBlockData: false);
        ChunkTerrainFill.GenerateBlockData(chunk);
        var beam = ContentRegistry.RequireBlock("oak_support_beam").Id;
        Assert.DoesNotContain(beam, chunk.Storage.ToDense());
    }

    /// <summary>Every chunk an outpost can write, generated on demand.</summary>
    private sealed class Region(OutpostSite site)
    {
        private readonly Dictionary<(int, int, int), (ushort[] Blocks, byte[]? State)> _chunks = new();

        private (ushort[] Blocks, byte[]? State) Chunk(int cx, int cy, int cz)
        {
            if (_chunks.TryGetValue((cx, cy, cz), out var data)) return data;
            var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
            ChunkTerrainFill.GenerateBlockData(chunk);
            data = (chunk.Storage.ToDense(), chunk.StateArray);
            _chunks[(cx, cy, cz)] = data;
            return data;
        }

        public ushort At(int x, int y, int z)
        {
            const int shift = VoxelEngine.Chunks.Chunk.SizeShift, mask = VoxelEngine.Chunks.Chunk.SizeMask;
            return Chunk(x >> shift, y >> shift, z >> shift).Blocks[VoxelEngine.Chunks.Chunk.Idx(x & mask, y & mask, z & mask)];
        }

        /// <summary>Every non-air cell of the outpost's box: its reach either way, from under its longest rope to its roof.</summary>
        public IEnumerable<(int X, int Y, int Z, ushort Id, byte State)> Cells()
        {
            const int shift = VoxelEngine.Chunks.Chunk.SizeShift, size = VoxelEngine.Chunks.Chunk.Size;
            const int reach = OutpostConfig.Reach;
            for (var cx = (site.CenterX - reach) >> shift; cx <= (site.CenterX + reach) >> shift; cx++)
            for (var cz = (site.CenterZ - reach) >> shift; cz <= (site.CenterZ + reach) >> shift; cz++)
            for (var cy = (site.FloorY - OutpostConfig.MaxRopeDrop) >> shift; cy <= (site.CenterY + (int)site.RadiusUp + 4) >> shift; cy++)
            {
                var (blocks, state) = Chunk(cx, cy, cz);
                for (var x = 0; x < size; x++)
                for (var y = 0; y < size; y++)
                for (var z = 0; z < size; z++)
                {
                    var index = VoxelEngine.Chunks.Chunk.Idx(x, y, z);
                    if (blocks[index] == BlockType.Air) continue;
                    yield return ((cx << shift) + x, (cy << shift) + y, (cz << shift) + z, blocks[index],
                        state?[index] ?? 0);
                }
            }
        }
    }
}
