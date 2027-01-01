using System;
using System.Numerics;
using VoxelEngine.Simulation;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>The authoritative drop housekeeping (<see cref="DropManager.MergeAndExpire"/>).</summary>
public sealed class DropMergeTests
{
    public DropMergeTests() => TestContent.EnsureLoaded();

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;
    private static ushort Dirt => ContentRegistry.RequireBlock("dirt").Id;

    // A step long enough that every call runs a housekeeping pass
    private const float Pass = SimulationConfig.DropMergeIntervalSeconds;

    private static int TotalOf(DropManager drops, ushort id) => drops.Drops.CountOf(id);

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
    public void ASpillOfSeveralKindsLeavesOnePilePerKindHoldingEveryItem()
    {
        var drops = new DropManager();
        drops.SpawnAll([Stone, Dirt, Stone, Stone, Dirt], new Vector3(4f, 4f, 4f));

        Assert.Equal(2, drops.Drops.Count);
        Assert.Equal(3, TotalOf(drops, Stone));
        Assert.Equal(2, TotalOf(drops, Dirt));
    }
}
