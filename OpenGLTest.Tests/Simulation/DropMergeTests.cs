using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Config;
using VoxelEngine.Entities;
using VoxelEngine.Simulation;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// The authoritative drop housekeeping (<see cref="DropManager.MergeAndExpire"/>): loose drops of one id lying close
/// together become one pile that collects as their sum, a pile of any size stays one, a drop with its own instance data
/// never merges, and a loose drop nobody takes expires while a stuck one stays.
/// </summary>
public sealed class DropMergeTests
{
    public DropMergeTests() => TestContent.EnsureLoaded();

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;
    private static ushort Dirt => ContentRegistry.RequireBlock("dirt").Id;

    // A step long enough that every call runs a housekeeping pass
    private const float Pass = SimulationConfig.DropMergeIntervalSeconds;

    private static int TotalOf(DropManager drops, ushort id) => drops.Drops.CountOf(id);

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

        // Collecting the pile reports it once, carrying every item
        drops.Remove(drops.Drops.First(d => d.BlockId == Dirt));
        drops.Remove(drops.Drops.First(d => d.Position == far));
        var chunks = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false) { IsBlockDataReady = true };
        chunks.Chunks[Vector3.Zero] = chunk;
        var eye = stack.Position + new Vector3(0.6f, DropManager.CollectHeightOffset, 0f);
        for (var frame = 0; frame < 300 && drops.Drops.Count > 0; frame++)
            drops.Update(1f / 60, [new DropCollector(eye, null)], chunks);
        Assert.Empty(drops.Drops);
        Assert.Equal(Stone, Assert.Single(drops.Collected.ToArray()));
        Assert.Equal(3, Assert.Single(drops.CollectedCounts.ToArray()));
        Assert.Single(drops.CollectedBy.ToArray());
    }

    [Fact]
    public void AnyNumberOfOneItemLyingTogetherBecomesOnePileAndNoItemIsLost()
    {
        var drops = new DropManager();
        var spot = new Vector3(8.5f, 8.5f, 8.5f);
        // Several hundred, some as piles already, spread within the merge radius
        var spawned = 0;
        for (var i = 0; i < 300; i++)
        {
            var count = 1 + i % 4;
            var offset = new Vector3(MathF.Cos(i), 0f, MathF.Sin(i)) * (SimulationConfig.DropMergeRadius * 0.45f);
            drops.SpawnRestored(Stone, spot + offset, Vector3.Zero, age: 5f, count: count);
            spawned += count;
        }

        for (var pass = 0; pass < 4; pass++) drops.MergeAndExpire(Pass);

        Assert.Equal(spawned, Assert.Single(drops.Drops).Count);
    }

    [Fact]
    public void ADropWithItsOwnInstanceNeverMergesAndKeepsItsData()
    {
        var drops = new DropManager();
        var spot = new Vector3(8.5f, 8.5f, 8.5f);
        var pick = ContentRegistry.RequireItem("primitive_pickaxe").Id;
        var first = new ItemStack(7, pick);
        var second = new ItemStack(8, pick);
        drops.SpawnRestored(pick, spot, Vector3.Zero, age: 5f, instance: first);
        drops.SpawnRestored(pick, spot, Vector3.Zero, age: 5f, instance: second, count: 5);

        drops.MergeAndExpire(Pass);

        Assert.Equal(2, drops.Drops.Count);
        Assert.All(drops.Drops, d => Assert.Equal(1, d.Count));
        Assert.Contains(drops.Drops, d => ReferenceEquals(d.Instance, first));
        Assert.Contains(drops.Drops, d => ReferenceEquals(d.Instance, second));
    }

    [Fact]
    public void AStackThrownOntoAPileKeepsThePickupWaitItHadLeft()
    {
        var drops = new DropManager();
        var spot = new Vector3(8.5f, 8.5f, 8.5f);
        drops.SpawnRestored(Stone, spot, Vector3.Zero, age: 60f, count: 9);
        drops.SpawnRestored(Stone, spot, Vector3.Zero, age: 0.5f, pickupDelaySeconds: 2f);

        drops.MergeAndExpire(Pass);

        var pile = Assert.Single(drops.Drops);
        Assert.Equal(1.5f, pile.PickupDelay - pile.Age, 3);
    }

    [Fact]
    public void TakingOneOffAPileLeavesTheRestAndTheLastOneTakesTheDrop()
    {
        var drops = new DropManager();
        drops.SpawnAt(Stone, new Vector3(8.5f), count: 2);
        var pile = drops.Drops[0];

        Assert.True(drops.TakeOne(pile));
        Assert.Equal(1, Assert.Single(drops.Drops).Count);
        Assert.True(drops.TakeOne(pile));
        Assert.Empty(drops.Drops);
        Assert.False(drops.TakeOne(pile));
    }

    [Fact]
    public void AWideSpillPilesEachKindByReachAndLosesNothing()
    {
        // Twelve stones in a row and a dirt among them, gathered within five blocks
        var items = Enumerable.Range(0, 12).Select(x => (Stone, new Vector3(x, 0f, 0f))).Append((Dirt, Vector3.Zero)).ToList();

        var piles = DropManager.PilesWithin(items, 5f);

        Assert.Equal(12, piles.Where(p => p.Id == Stone).Sum(p => p.Count));
        Assert.Equal(1, Assert.Single(piles, p => p.Id == Dirt).Count);
        Assert.True(piles.Count(p => p.Id == Stone) is > 1 and < 12);
    }

    [Fact]
    public void ASpillOfSeveralKindsLeavesOnePilePerKindHoldingEveryItem()
    {
        var drops = new DropManager();
        drops.SpawnAll([Stone, Dirt, Stone, Stone, Dirt], new Vector3(4f, 4f, 4f));

        Assert.Equal(2, drops.Drops.Count);
        Assert.Equal(3, TotalOf(drops, Stone));
        Assert.Equal(2, TotalOf(drops, Dirt));
    }

    [Fact]
    public void APileDrawsMoreCopiesTheMoreItHoldsButOnlyAHandful()
    {
        Assert.Equal(1, ItemDrop.PileCopies(1));
        var last = 1;
        for (var count = 2; count <= 10_000; count++)
        {
            var copies = ItemDrop.PileCopies(count);
            Assert.True(copies >= last, $"a pile of {count} draws fewer copies than a smaller one");
            last = copies;
        }
        Assert.True(ItemDrop.PileCopies(2) > 1, "a pair must look like more than one");
        Assert.True(last > ItemDrop.PileCopies(3), "a heap must look bigger than a few");
        Assert.InRange(last, 2, 6);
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
