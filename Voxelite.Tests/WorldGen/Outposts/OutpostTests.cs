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

/// <summary>The abandoned outposts' rules over a generated site (Dynamic, the profile that builds them).</summary>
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
