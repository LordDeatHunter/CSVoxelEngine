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
/// and a Legacy world digs none.
/// </summary>
[Collection("Worldgen seed")]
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
