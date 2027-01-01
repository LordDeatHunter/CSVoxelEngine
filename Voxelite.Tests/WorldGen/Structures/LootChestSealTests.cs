using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Structures;

/// <summary>
/// Generation seals the loot chests it makes (<see cref="LootChestSeal"/>): every chest of a real generated tower floor
/// carries <see cref="ChestProfile.SealedBit"/> over its tier, so it rolls its loot, while a placed chest never does.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class LootChestSealTests
{
    public LootChestSealTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    [Fact]
    public void EveryChestOfAGeneratedTowerFloorIsSealedOverItsTier()
    {
        Assert.True(TowerPlacement.TryFindNearest(0, 0, 4, out var site), "no tower near the origin");
        var checkedChests = 0;
        for (var floor = 0; floor < site.Floors; floor++)
        {
            foreach (var (x, y, z) in TowerGenerator.ChestCells(site, floor))
            {
                var chunk = new Chunk(null!, new Vector3(VoxelCoords.WorldToChunk(x), VoxelCoords.WorldToChunk(y),
                    VoxelCoords.WorldToChunk(z)), generateBlockData: false);
                ChunkTerrainFill.GenerateBlockData(chunk);
                var (lx, ly, lz) = VoxelCoords.LocalOf(x, y, z);
                Assert.Equal(TowerPalette.ChestBlock, chunk.Storage.Get(Chunk.Idx(lx, ly, lz)));
                var state = chunk.GetLocalState(lx, ly, lz);
                Assert.True(ChestProfile.IsSealed(state), $"the chest at ({x}, {y}, {z}) was not sealed");
                Assert.Equal(site.Tier(floor), ChestProfile.TierOf(state));
                checkedChests++;
            }
        }
        Assert.True(checkedChests > 0, "the tower held no chest to check");
    }
}
