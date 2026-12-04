using VoxelEngine.Simulation.Fishing;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Fishing;

/// <summary>
/// The bait menu's rules: equipping moves every unit of a bait kind onto the held rod's hook, swapping or taking it off
/// gives the old bait back, nothing changes without a rod in hand or for an item that is no bait, and a landed fish eats
/// one bait at a time.
/// </summary>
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
    public void NothingChangesWithoutARodInHandOrForAnItemThatIsNoBait()
    {
        var bait = FishingFixture.Baits[0].Id;
        var empty = Inventory.Empty();
        empty.Add(bait, 2, autoEquip: false);
        Assert.False(RodBaiting.Apply(empty, bait));
        Assert.Equal(2, empty.CountFor(bait));

        var inventory = FishingFixture.HoldingRod();
        var other = FishingFixture.NotBait.Id;
        inventory.Add(other, 2, autoEquip: false);
        Assert.False(RodBaiting.Apply(inventory, other));
        Assert.False(RodBaiting.Apply(inventory, bait), "baited from bait the inventory does not hold");
        Assert.False(Hook(inventory).IsBaited);
        Assert.Equal(2, inventory.CountFor(other));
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

    [Fact]
    public void TheMenuListsOnlyBait()
    {
        var inventory = FishingFixture.HoldingRod();
        inventory.Add(FishingFixture.Baits[0].Id, 1, autoEquip: false);
        inventory.Add(FishingFixture.NotBait.Id, 1, autoEquip: false);

        var listed = Assert.Single(RodBaiting.BaitsIn(inventory));
        Assert.Equal(FishingFixture.Baits[0].Id, listed.Id);
    }
}
