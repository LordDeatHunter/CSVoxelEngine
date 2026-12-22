using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Structures;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>
/// The jungle groves' rules over a generated site (Dynamic, the profile that digs them): a grove lies under jungle,
/// below the tube caves and over the barrier; its floor is whole (grass, glow moss or the pond over something solid),
/// its open run is clear two cells up, every vine hangs from the roof or a vine, its trees stand inside the cavern,
/// its share of the caves reports the jungle echo alike from the point query and the chunk map, a walkable ramp leads
/// down to it from the ground, and a Legacy world digs none.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class JungleGroveTests : IDisposable
{
    // The jungle the docs film (visual-examples/jungle.json): a grove search starts there
    private const int JungleX = 4004, JungleZ = 811;

    private readonly ITestOutputHelper _output;

    public JungleGroveTests(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    private static JungleGroveSite Nearest()
    {
        Assert.True(JungleGroves.TryFindNearest(JungleX, JungleZ, JungleGroveConfig.LocateRings, out var site),
            "no grove near the jungle");
        return site;
    }

    [Fact]
    public void AGroveLiesDeepUnderJungleAndOverTheBarrier()
    {
        var site = Nearest();
        _output.WriteLine($"grove: center {site.CenterX},{site.CenterY},{site.CenterZ}, floor {site.FloorY}, "
                          + $"radii {site.RadiusX:0}x{site.RadiusUp:0}x{site.RadiusZ:0}, pond {site.PondX},{site.PondZ}");
        Assert.Equal(Biome.Jungle, TerrainGenerator.BiomeAt(site.CenterX, site.CenterZ));
        Assert.True(RuinPlacement.HeightAt(site.CenterX, site.CenterZ) - site.CenterY > WorldGenerationConfig.JungleTubeMaxDepth);
        Assert.True(site.FloorY > WorldGenerationConfig.BarrierTopY);
        Assert.True(StructureLocator.TryFindGrove(JungleX, JungleZ, JungleGroveConfig.LocateRings, out var found));
        Assert.Equal((site.CenterX, site.FloorY, site.CenterZ), (found.X, found.Y, found.Z));
    }

    [Fact]
    public void AGroveHasAWholeFloorHeldVinesAndTreesInsideIt()
    {
        var site = Nearest();
        var chunks = new Dictionary<(int, int, int), ushort[]>();
        ushort At(int x, int y, int z)
        {
            var key = (x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
            if (!chunks.TryGetValue(key, out var blocks))
            {
                var chunk = new Chunk(null!, new Vector3(key.Item1, key.Item2, key.Item3), generateBlockData: false);
                ChunkTerrainFill.GenerateBlockData(chunk);
                chunks[key] = blocks = chunk.Storage.ToDense();
            }
            return blocks[Chunk.Idx(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask)];
        }

        ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;
        ushort vine = Id("jungle_vine"), log = Id("jungle_log"), water = Id("water");
        int floors = 0, vines = 0, logs = 0, pond = 0;
        var reach = (int)(Math.Max(site.RadiusX, site.RadiusZ) * 1.2f);
        var top = site.CenterY + (int)site.RadiusUp + 6;
        for (var x = site.CenterX - reach; x <= site.CenterX + reach; x++)
        for (var z = site.CenterZ - reach; z <= site.CenterZ + reach; z++)
        {
            if (site.Holds(x, site.FloorY, z))
            {
                floors++;
                var floor = At(x, site.FloorY - 1, z);
                if (floor == water) pond++;
                Assert.True(floor == water || BlockType.IsSolid(floor), $"the floor at ({x}, {z}) is open");
                Assert.True(BlockType.IsSolid(At(x, site.FloorY - 2, z)), $"nothing under the floor at ({x}, {z})");
                Assert.False(BlockType.Occludes(At(x, site.FloorY, z)), $"the floor row at ({x}, {z}) is rock");
            }

            for (var y = site.FloorY; y <= top; y++)
            {
                var id = At(x, y, z);
                if (id == vine)
                {
                    vines++;
                    var above = At(x, y + 1, z);
                    Assert.True(above == vine || BlockType.IsSolid(above), $"the vine cell ({x}, {y}, {z}) hangs from nothing");
                }
                else if (id == log)
                {
                    logs++;
                    Assert.True(site.Holds(x, y, z), $"the log at ({x}, {y}, {z}) is outside the cavern");
                }
            }
        }

        _output.WriteLine($"{floors} floor columns, {pond} pond cells, {vines} vine cells, {logs} logs");
        Assert.True(floors > 500 && pond > 0 && vines > 0 && logs > 0, "a grove has a floor, a pond, vines and trees");
    }

    [Fact]
    public void AGrovesCavesAreTheJungleEchoAlikeFromThePointQueryAndTheChunkMap()
    {
        var site = Nearest();
        var center = ColumnCache.Get(site.CenterX >> Chunk.SizeShift, site.CenterZ >> Chunk.SizeShift);
        var ci = ((site.CenterX & Chunk.SizeMask) << Chunk.SizeShift) | (site.CenterZ & Chunk.SizeMask);
        Assert.Equal(CaveBiome.JungleEcho, CaveBiomes.At(site.CenterX, site.FloorY + 2, site.CenterZ, center.Biomes[ci], center.Heights[ci]));

        // The chunks across the shell's edge along x, where the grove's cells meet the caves round it
        var map = new CaveBiomeMap();
        var edgeX = site.CenterX + (int)site.RadiusX;
        int inside = 0, outside = 0;
        for (var cx = (edgeX >> Chunk.SizeShift) - 1; cx <= (edgeX >> Chunk.SizeShift) + 1; cx++)
        for (var cy = (site.FloorY >> Chunk.SizeShift) - 1; cy <= (site.FloorY >> Chunk.SizeShift) + 1; cy++)
        {
            var cz = site.CenterZ >> Chunk.SizeShift;
            var column = ColumnCache.Get(cx, cz);
            int x0 = cx * Chunk.Size, y0 = cy * Chunk.Size, z0 = cz * Chunk.Size;
            var any = CaveBiomes.Fill(map, column, x0, y0, z0);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var i = (x << Chunk.SizeShift) | z;
                var expected = CaveBiomes.At(x0 + x, y0 + y, z0 + z, column.Biomes[i], column.Heights[i]);
                var actual = any ? (CaveBiome)map.Cells[Chunk.Idx(x, y, z)] : CaveBiome.Plain;
                if (actual != expected)
                    Assert.Fail($"the map and the point query disagree at ({x0 + x}, {y0 + y}, {z0 + z}): {actual} vs {expected}");
                if (site.InEcho(x0 + x, y0 + y, z0 + z)) inside++;
                else outside++;
            }
        }
        Assert.True(inside > 0 && outside > 0, "the sample never crossed the grove's edge");
    }

    [Fact]
    public void ARampLeadsFromTheGroundDownToTheGrovesFloorThroughOpenCells()
    {
        var site = Nearest();
        Assert.True(site.HasRamp, "the grove has no way in");
        Assert.True(site.RampTop > site.CenterY + site.RadiusUp, "the ramp does not start over the cavern");

        var chunks = new Dictionary<(int, int, int), ushort[]>();
        ushort At(int x, int y, int z)
        {
            var key = (x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
            if (!chunks.TryGetValue(key, out var blocks))
            {
                var chunk = new Chunk(null!, new Vector3(key.Item1, key.Item2, key.Item3), generateBlockData: false);
                ChunkTerrainFill.GenerateBlockData(chunk);
                chunks[key] = blocks = chunk.Storage.ToDense();
            }
            return blocks[Chunk.Idx(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask)];
        }

        // Walk the open cells of the tube (and the cavern it opens into) from its top: a body can reach the floor
        var span = (int)MathF.Ceiling(JungleGroveConfig.RampRadius + JungleGroveConfig.RampHalfWidth);
        bool Walkable(int x, int y, int z) =>
            (site.InRamp(x, y, z) || site.Holds(x, y, z)) && !BlockType.IsSolid(At(x, y, z));
        var start = (X: 0, Y: 0, Z: 0);
        var found = false;
        for (var x = site.RampX - span; x <= site.RampX + span && !found; x++)
        for (var z = site.RampZ - span; z <= site.RampZ + span && !found; z++)
            if (site.InRamp(x, site.RampTop - 1, z) && Walkable(x, site.RampTop - 1, z))
            {
                start = (x, site.RampTop - 1, z);
                found = true;
            }
        Assert.True(found, "the ramp's top is closed");

        var seen = new HashSet<(int, int, int)> { start };
        var queue = new Queue<(int X, int Y, int Z)>();
        queue.Enqueue(start);
        var reached = false;
        while (queue.Count > 0 && !reached)
        {
            var (x, y, z) = queue.Dequeue();
            if (y == site.FloorY && site.Holds(x, y, z)) reached = true;
            foreach (var (dx, dy, dz) in new[] { (1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1), (0, 1, 0), (0, -1, 0) })
            {
                var next = (x + dx, y + dy, z + dz);
                if (Math.Abs(next.Item1 - site.RampX) > span || Math.Abs(next.Item3 - site.RampZ) > span) continue;
                if (!seen.Contains(next) && Walkable(next.Item1, next.Item2, next.Item3))
                {
                    seen.Add(next);
                    queue.Enqueue(next);
                }
            }
        }
        var lowest = int.MaxValue;
        foreach (var (_, y, _) in seen) lowest = Math.Min(lowest, y);
        _output.WriteLine($"ramp axis ({site.RampX}, {site.RampZ}) top {site.RampTop}, floor {site.FloorY}, walked {seen.Count} cells down to y {lowest}");
        Assert.True(reached, "the ramp never opens onto the grove's floor");
    }

    [Fact]
    public void ALegacyWorldDigsNoGrove()
    {
        var site = Nearest();
        WorldSeed.Apply(WorldSeed.Default);
        Assert.False(StructureLocator.TryFindGrove(JungleX, JungleZ, JungleGroveConfig.LocateRings, out _));
        var chunk = new Chunk(null!, new Vector3(site.CenterX >> Chunk.SizeShift, site.FloorY >> Chunk.SizeShift,
            site.CenterZ >> Chunk.SizeShift), generateBlockData: false);
        ChunkTerrainFill.GenerateBlockData(chunk);
        Assert.DoesNotContain(ContentRegistry.RequireBlock("jungle_log").Id, chunk.Storage.ToDense());
    }
}
