using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Entities;
using VoxelEngine.Quests;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// Dropped hot metal in water (<see cref="HotMetalQuench"/>): the whole pile turns into its cold item where it lies, once,
/// with one hiss; dry ground and lava cool nothing, and cold things are left alone.
/// </summary>
public sealed class HotMetalQuenchTests
{
    private const int PoolX = 8, PoolZ = 8;

    private readonly DropManager _drops = new();
    private readonly WorldSounds _sounds = new(null, serverMode: true);

    // A one-chunk world with a stone floor and one cell of the fluid on it
    private HotMetalQuench Over(string fluid)
    {
        TestContent.EnsureLoaded();
        var chunks = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false) { IsBlockDataReady = true };
        chunks.Chunks[Vector3.Zero] = chunk;
        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(x, 0, z, stone, 0);
        chunk.SetBlockRaw(PoolX, 1, PoolZ, ContentRegistry.RequireBlock(fluid).Id, FluidState.Source);
        return new HotMetalQuench(chunks, _drops, _ => null);
    }

    private ItemDrop Lay(ushort id, int count, int x = PoolX)
    {
        Assert.True(_drops.SpawnRestored(id, new Vector3(x + 0.5f, 1.4f, PoolZ + 0.5f), Vector3.Zero, 0f, count: count));
        return _drops.Drops[^1];
    }

    [Fact]
    public void WaterCoolsAWholePileOfEveryHotMetalAndLosesNothing()
    {
        var quench = Over("water");
        foreach (var (cold, hot) in HotMetals.Pairs)
        {
            _drops.Clear();
            _sounds.ClearPending();
            var drop = Lay(hot, 7);
            quench.Update(_sounds);
            quench.Update(_sounds);
            Assert.Same(drop, Assert.Single(_drops.Drops));
            Assert.Equal((cold, 7), (drop.BlockId, drop.Count));
            Assert.Single(_sounds.Pending);
        }
    }

    [Fact]
    public void HotMetalStaysHotOnDryGroundAndInLava()
    {
        var hot = HotMetals.Pairs.Values.First();
        var dry = Over("water");
        var beside = Lay(hot, 2, PoolX + 2);
        dry.Update(_sounds);
        Assert.Equal(hot, beside.BlockId);

        _drops.Clear();
        var lava = Over("lava");
        var sunk = Lay(hot, 2);
        lava.Update(_sounds);
        Assert.Equal(hot, sunk.BlockId);
        Assert.Empty(_sounds.Pending);
    }

    [Fact]
    public void AColdThingInWaterStaysWhatItIs()
    {
        var quench = Over("water");
        var cold = HotMetals.Pairs.Keys.First();
        var drop = Lay(cold, 3);
        quench.Update(_sounds);
        Assert.Equal((cold, 3), (drop.BlockId, drop.Count));
        Assert.Empty(_sounds.Pending);
    }

    [Fact]
    public void TheThrowersLogIsAskedForAndAPileLyingAroundCreditsNobody()
    {
        TestContent.EnsureLoaded();
        var asked = 0;
        var chunks = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false) { IsBlockDataReady = true };
        chunks.Chunks[Vector3.Zero] = chunk;
        chunk.SetBlockRaw(PoolX, 1, PoolZ, ContentRegistry.RequireBlock("water").Id, FluidState.Source);
        var thrower = Inventory.Empty();
        var quench = new HotMetalQuench(chunks, _drops, inventory =>
        {
            Assert.Same(thrower, inventory);
            asked++;
            return (QuestLog?)null;
        });
        var hot = HotMetals.Pairs.Values.First();
        Lay(hot, 1);
        quench.Update(_sounds);
        Assert.Equal(0, asked);
        Lay(hot, 1).ThrownFrom = thrower;
        quench.Update(_sounds);
        Assert.Equal(1, asked);
    }
}
