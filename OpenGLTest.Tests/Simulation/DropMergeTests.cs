using System.Linq;
using System.Numerics;
using VoxelEngine.Config;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// The authoritative drop housekeeping (<see cref="DropManager.MergeAndExpire"/>): loose drops of one id lying close
/// together become one stack that collects as their sum, a stack never passes its cap, and a loose drop nobody takes
/// expires while a stuck one stays.
/// </summary>
public sealed class DropMergeTests
{
    public DropMergeTests() => TestContent.EnsureLoaded();

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;
    private static ushort Dirt => ContentRegistry.RequireBlock("dirt").Id;

    // A step long enough that every call runs a housekeeping pass
    private const float Pass = SimulationConfig.DropMergeIntervalSeconds;

    private static int TotalOf(DropManager drops, ushort id) => drops.Drops.Where(d => d.BlockId == id).Sum(d => d.Count);

    [Fact]
    public void NearbyDropsOfOneIdMergeIntoAStackThatCollectsAsTheirSum()
    {
        var drops = new DropManager();
        var spot = new Vector3(8.5f, 8.5f, 8.5f);
        var near = SimulationConfig.DropMergeRadius * 0.4f;
        drops.SpawnRestored(Stone, spot, Vector3.Zero, age: 5f);
        drops.SpawnRestored(Stone, spot + new Vector3(near, 0f, 0f), Vector3.Zero, age: 5f);
        drops.SpawnRestored(Stone, spot + new Vector3(0f, 0f, near), Vector3.Zero, age: 5f);
        // Another id beside them, and the same id out of reach, stay apart
        drops.SpawnRestored(Dirt, spot + new Vector3(0f, near, 0f), Vector3.Zero, age: 5f);
        var far = spot + new Vector3(SimulationConfig.DropMergeRadius * 4f, 0f, 0f);
        drops.SpawnRestored(Stone, far, Vector3.Zero, age: 5f);

        drops.MergeAndExpire(Pass);

        Assert.Equal(3, drops.Drops.Count);
        var stack = Assert.Single(drops.Drops, d => d.BlockId == Stone && d.Count > 1);
        Assert.Equal(3, stack.Count);
        Assert.Equal(1, Assert.Single(drops.Drops, d => d.BlockId == Dirt).Count);
        Assert.Equal(1, Assert.Single(drops.Drops, d => d.Position == far).Count);

        // Collecting the stack reports one entry per item it carries
        drops.Remove(drops.Drops.First(d => d.BlockId == Dirt));
        drops.Remove(drops.Drops.First(d => d.Position == far));
        var chunks = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false) { IsBlockDataReady = true };
        chunks.Chunks[Vector3.Zero] = chunk;
        var eye = stack.Position + new Vector3(0.6f, DropManager.CollectHeightOffset, 0f);
        for (var frame = 0; frame < 300 && drops.Drops.Count > 0; frame++)
            drops.Update(1f / 60, [new DropCollector(eye, null)], chunks);
        Assert.Empty(drops.Drops);
        Assert.Equal(3, drops.Collected.Length);
        Assert.All(drops.Collected.ToArray(), id => Assert.Equal(Stone, id));
        Assert.Equal(3, drops.CollectedBy.Length);
    }

    [Fact]
    public void AStackNeverPassesItsCapAndNoItemIsLost()
    {
        var drops = new DropManager();
        var spot = new Vector3(8.5f, 8.5f, 8.5f);
        var spawned = SimulationConfig.DropMaxMergedCount + 5;
        for (var i = 0; i < spawned; i++)
            drops.SpawnRestored(Stone, spot, Vector3.Zero, age: 5f);

        drops.MergeAndExpire(Pass);

        Assert.True(drops.Drops.Count > 1, "drops past the cap must stay a second stack");
        Assert.All(drops.Drops, d => Assert.True(d.Count <= SimulationConfig.DropMaxMergedCount));
        Assert.Equal(spawned, TotalOf(drops, Stone));
    }

    [Fact]
    public void ALooseDropExpiresButAStuckOneStays()
    {
        var drops = new DropManager();
        var spot = new Vector3(8.5f, 8.5f, 8.5f);
        var old = SimulationConfig.DropDespawnSeconds + 1f;
        drops.SpawnRestored(Stone, spot, Vector3.Zero, age: old);
        drops.SpawnRestored(Dirt, spot + new Vector3(4f, 0f, 0f), Vector3.Zero, age: 1f);
        Assert.True(drops.SpawnRestoredStuck(Stone, spot + new Vector3(0f, 4f, 0f), Vector3.UnitX, inBody: false, old));

        drops.MergeAndExpire(Pass);

        Assert.Equal(2, drops.Drops.Count);
        Assert.Contains(drops.Drops, d => d.BlockId == Dirt);
        Assert.Contains(drops.Drops, d => d.IsStuck);
    }

    [Fact]
    public void AStackLivesAsLongAsItsYoungestMember()
    {
        var drops = new DropManager();
        var spot = new Vector3(8.5f, 8.5f, 8.5f);
        drops.SpawnRestored(Stone, spot, Vector3.Zero, age: SimulationConfig.DropDespawnSeconds - Pass);
        drops.SpawnRestored(Stone, spot, Vector3.Zero, age: 0f);

        drops.MergeAndExpire(Pass);
        var stack = Assert.Single(drops.Drops);
        Assert.Equal(2, stack.Count);

        // Past the old member's lifetime, the merged stack is still there
        stack.Update(Pass * 2f, stack.Position, inRange: false, null!);
        drops.MergeAndExpire(Pass);
        Assert.Same(stack, Assert.Single(drops.Drops));
    }
}
