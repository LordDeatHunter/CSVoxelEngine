using VoxelEngine.Simulation.Fishing;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Fishing;

/// <summary>The bait menu's rules.</summary>
public sealed class RodBaitingTests
{
    public RodBaitingTests() => TestContent.EnsureLoaded();

    private static RodBait Hook(Inventory inventory) => RodBait.Of(RodBait.HeldRod(inventory));

    [Fact]
    public void EquippingMovesEveryUnitOfTheBaitOntoTheHook()
    {
        var inventory = FishingFixture.HoldingRod();
        var bait = FishingFixture.Baits[0].Id;
        inventory.Add(bait, 5, autoEquip: false);

        Assert.True(RodBaiting.Apply(inventory, bait));

        Assert.Equal(new RodBait(bait, 5), Hook(inventory));
        Assert.Equal(0, inventory.CountFor(bait));
        Assert.Empty(RodBaiting.BaitsIn(inventory));
    }

    [Fact]
    public void SwappingOrTakingTheBaitOffGivesTheOldBaitBack()
    {
        var inventory = FishingFixture.HoldingRod();
        var first = FishingFixture.Baits[0].Id;
        var second = FishingFixture.Baits[1].Id;
        inventory.Add(first, 3, autoEquip: false);
        inventory.Add(second, 2, autoEquip: false);
        Assert.True(RodBaiting.Apply(inventory, first));

        Assert.True(RodBaiting.Apply(inventory, second));
        Assert.Equal(new RodBait(second, 2), Hook(inventory));
        Assert.Equal(3, inventory.CountFor(first));

        Assert.True(RodBaiting.Apply(inventory, 0));
        Assert.False(Hook(inventory).IsBaited);
        Assert.Equal(2, inventory.CountFor(second));
        Assert.False(RodBaiting.Apply(inventory, 0), "a bare hook had something to take off");
    }

    [Fact]
    public void ALandedFishEatsOneBaitAndTheLastLeavesTheHookBare()
    {
        var inventory = FishingFixture.HoldingRod();
        var bait = FishingFixture.Baits[0].Id;
        inventory.Add(bait, 2, autoEquip: false);
        RodBaiting.Apply(inventory, bait);
        var rod = RodBait.HeldRod(inventory)!;

        RodBaiting.Consume(rod);
        Assert.Equal(1, RodBait.Of(rod).Count);
        RodBaiting.Consume(rod);
        Assert.False(RodBait.Of(rod).IsBaited);
    }
}
