using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Water;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Water;

/// <summary>
/// The Dynamic world's generated waterfalls (<see cref="WaterfallSites"/>, <see cref="WaterfallStamp"/>): each lane is a
/// source spring sealed into its cliff, a one-level lip and a falling column down to open water, already in the state the
/// fluid simulation settles it into, so it never floods the world or keeps the simulation busy.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class WaterfallTests : IDisposable
{
    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    private const int ScanCells = 40;

    [Fact]
    public void EveryLaneFallsFromASealedSpringIntoItsWater()
    {
        foreach (var site in Sites(4))
        {
            var world = new GeneratedCells();
            for (var lane = 0; lane < site.Width; lane++)
            {
                var (sx, sz) = site.At(0, lane);
                var (fx, fz) = site.At(1, lane);
                var where = $"fall at ({sx},{sz}) lane {lane}";

                Assert.True(world.IsWater(sx, site.SpringY, sz, out var spring), where);
                Assert.True(FluidState.IsSource(spring), where);
                Assert.True(world.IsWater(fx, site.SpringY, fz, out var lip), where);
                Assert.Equal(FluidState.Flowing(1), lip);
                for (var y = site.Level + 1; y < site.SpringY; y++)
                {
                    Assert.True(world.IsWater(fx, y, fz, out var falling), $"{where} y {y}");
                    Assert.True(FluidState.IsFalling(falling), $"{where} y {y}");
                }
                Assert.True(world.IsWater(fx, site.Level, fz, out _), $"{where}: no water at the foot");

                // The spring's only opening is its own lip
                var (bx, bz) = site.At(-1, lane);
                Assert.True(world.IsSolid(bx, site.SpringY, bz), $"{where}: open behind");
                Assert.True(world.IsSolid(sx, site.SpringY - 1, sz), $"{where}: open under");
                Assert.True(world.IsSolid(sx, site.SpringY + 1, sz), $"{where}: open over");
            }
            foreach (var side in new[] { -1, site.Width })
            {
                var (x, z) = site.At(0, side);
                Assert.True(world.IsSolid(x, site.SpringY, z), $"fall at ({site.SpringX},{site.SpringZ}): open beside");
            }
        }
    }

    [Fact]
    public void AGeneratedFallIsAlreadySettled()
    {
        foreach (var site in Sites(2))
        {
            var world = new GeneratedCells();
            var (minX, minZ, maxX, maxZ) = site.Box;
            int minY = site.Level - 1, maxY = site.SpringY + 1;
            var before = new Dictionary<(int, int, int), (ushort, byte)>();
            for (var x = minX - 1; x <= maxX + 1; x++)
            for (var z = minZ - 1; z <= maxZ + 1; z++)
            for (var y = minY; y <= maxY; y++)
                before[(x, y, z)] = world.Cell(x, y, z);

            var fluids = new FluidManager();
            foreach (var ((x, y, z), (id, _)) in before)
                if (BlockType.IsFluid(id)) fluids.ScheduleAround(x, y, z);
            var drops = new DropManager();
            for (var tick = 0; tick < 20; tick++) fluids.Update(1f, world.Manager, drops);

            foreach (var ((x, y, z), cell) in before)
                Assert.True(cell == world.Cell(x, y, z),
                    $"fall at ({site.SpringX},{site.SpringZ}): ({x},{y},{z}) went from {cell} to {world.Cell(x, y, z)}");
        }
    }

    [Fact]
    public void AStreamedFallReachesAClientCellForCell()
    {
        var site = Sites(1)[0];
        var (fx, fz) = site.At(1, 0);
        var key = new Vector3(fx >> Chunk.SizeShift, site.SpringY >> Chunk.SizeShift, fz >> Chunk.SizeShift);
        var chunk = new Chunk(null!, key, generateBlockData: false);
        ChunkTerrainFill.GenerateBlockData(chunk);
        Assert.NotNull(chunk.StateArray);

        // The server's chunk frame payload, decoded the way a client restores it
        int cx = (int)key.X, cy = (int)key.Y, cz = (int)key.Z;
        var sent = ChunkNetCodec.Encode(WireCellState.ResolveChunk(chunk.CaptureForNetwork(), cx, cy, cz));
        var received = ChunkNetCodec.Decode(sent);

        Assert.Equal(chunk.CaptureForNetwork().Storage.ToDense(), received.Storage.ToDense());
        var fluidCells = 0;
        for (var i = 0; i < Chunk.BlockCount; i++)
        {
            if (!BlockType.IsFluid(received.Storage.Get(i))) continue;
            fluidCells++;
            Assert.Equal(chunk.StateArray![i], received.State![i]);
        }
        Assert.True(fluidCells > 0, "the fall's chunk holds no water");
    }

    [Fact]
    public void NoTreeRootsInAFall()
    {
        var oak = TreeSpeciesRegistry.Require("oak");
        foreach (var site in Sites(4))
        {
            var (minX, minZ, maxX, maxZ) = site.Box;
            var x = (minX + maxX) / 2;
            var z = (minZ + maxZ) / 2;
            Assert.False(TreeFooting.Holds(oak, x, site.Level + 1, z, 0), $"a tree roots in the fall at ({x},{z})");
        }
    }

    [Fact]
    public void ALegacyWorldHasNoFalls()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
        for (var gx = -ScanCells; gx < ScanCells; gx++)
        for (var gz = -ScanCells; gz < ScanCells; gz++)
            Assert.False(WaterfallSites.SiteAt(gx, gz).Accepted);
    }

    [Fact]
    public void FallsAreAFunctionOfTheSeed()
    {
        var first = new List<WaterfallSite>(Sites(int.MaxValue));
        Assert.NotEmpty(first);
        Assert.Equal(first, Sites(int.MaxValue));
    }

    /// <summary>The first <paramref name="count"/> accepted sites of the default Dynamic world near the origin (asserts
    /// there is at least one, so a rule test never passes on an empty world).</summary>
    private static List<WaterfallSite> Sites(int count)
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        var sites = new List<WaterfallSite>();
        for (var gx = -ScanCells; gx < ScanCells && sites.Count < count; gx++)
        for (var gz = -ScanCells; gz < ScanCells && sites.Count < count; gz++)
        {
            var site = WaterfallSites.SiteAt(gx, gz);
            if (site.Accepted) sites.Add(site);
        }
        Assert.NotEmpty(sites);
        return sites;
    }

    /// <summary>Generated chunks on demand, in a manager the fluid simulation can run on.</summary>
    private sealed class GeneratedCells
    {
        internal readonly ChunkManager Manager = new(null!);

        internal (ushort Id, byte State) Cell(int x, int y, int z)
        {
            var key = new Vector3(x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
            if (!Manager.Chunks.TryGetValue(key, out var chunk))
            {
                chunk = new Chunk(null!, key, generateBlockData: false);
                ChunkTerrainFill.GenerateBlockData(chunk);
                chunk.IsBlockDataReady = true;
                Manager.Chunks[key] = chunk;
            }
            int lx = x & Chunk.SizeMask, ly = y & Chunk.SizeMask, lz = z & Chunk.SizeMask;
            return (chunk.GetLocalBlock(lx, ly, lz), chunk.GetLocalState(lx, ly, lz));
        }

        internal bool IsWater(int x, int y, int z, out byte state)
        {
            var (id, s) = Cell(x, y, z);
            state = s;
            return id == TerrainGenerator.SeaBlock;
        }

        internal bool IsSolid(int x, int y, int z)
        {
            var id = Cell(x, y, z).Id;
            return BlockType.IsSolid(id) && !BlockType.IsFluid(id);
        }
    }
}
