using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Coast.Wrecks;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Coast;

/// <summary>The shipwrecks (<see cref="ShipwreckSites"/>, <see cref="ShipwreckBlueprint"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ShipwreckTests : IDisposable
{
    // The scripted scenarios' own seed
    private const int Seed = 1337;

    public ShipwreckTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    [Fact]
    public void EveryChunkAWreckCrossesGeneratesItsPartOfTheOneShipWithItsOneChest()
    {
        Assert.True(ShipwreckSites.TryFindNearest(0, 0, ShipwreckConfig.LocateRings, out var site));
        var chest = ContentRegistry.RequireBlock("shipwreck_chest").Id;
        var chunks = new Dictionary<Vector3, Chunk>();
        var (mismatches, chests) = (0, 0);
        for (var y = -ShipwreckConfig.Depth; y <= ShipwreckConfig.Top; y++)
        for (var z = -ShipwreckConfig.Reach; z <= ShipwreckConfig.Reach; z++)
        for (var x = -ShipwreckConfig.Reach; x <= ShipwreckConfig.Reach; x++)
        {
            var id = site.Blueprint.At(x, y, z).Id;
            if (id == ShipwreckBlueprint.Keep) continue;
            var (wx, wy, wz) = (site.CenterX + x, site.Ground + y, site.CenterZ + z);
            var key = new Vector3(VoxelCoords.WorldToChunk(wx), VoxelCoords.WorldToChunk(wy), VoxelCoords.WorldToChunk(wz));
            if (!chunks.TryGetValue(key, out var chunk))
            {
                chunks[key] = chunk = new Chunk(null!, key, generateBlockData: false);
                ChunkTerrainFill.GenerateBlockData(chunk);
            }
            var (lx, ly, lz) = VoxelCoords.LocalOf(wx, wy, wz);
            if (chunk.GetLocalBlock(lx, ly, lz) != id) mismatches++;
            if (id == chest) chests++;
        }
        Assert.Equal(0, mismatches);
        Assert.Equal(1, chests);
    }
}
