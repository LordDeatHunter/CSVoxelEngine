using System.Linq;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// What hot things on the hotbar cost their carrier (<see cref="HotCarry"/>, <see cref="PlayerHealth.UpdateHotCarry"/>): each
/// one burns, a stack like a piece, the backpack never; gloves and burning immunity hold it off; it stays under lava and is
/// no <c>burning</c> effect.
/// </summary>
public sealed class HotCarryTests
{
    public HotCarryTests() => TestContent.EnsureLoaded();

    private static ushort[] Hot => HotMetals.Pairs.Values.ToArray();

    private static byte Metal => ContentRegistry.MeltRecipes.Select(r => ContentRegistry.MoltenMaterialById(r.MaterialId)!).First(m => m.Hot).Id;

    // Ten seconds of carrying what the inventory holds
    private static int Burned(Inventory inventory, bool immune = false)
    {
        var health = new PlayerHealth();
        health.ApplyGear(inventory.Equipment, simulatesMana: false);
        var before = health.Health;
        for (var t = 0; t < 100; t++) health.UpdateHotCarry(0.1f, HotCarry.Count(inventory), immune);
        Assert.Equal(0u, health.Effects.Mask);
        return before - health.Health;
    }

    private static Inventory Carrying(int things, int each = 1, string? gear = null)
    {
        var inventory = Inventory.Empty();
        foreach (var id in Hot.Take(things)) Assert.True(inventory.Add(id, each));
        Assert.Equal(things, HotCarry.Count(inventory));
        if (gear != null) Wear(inventory, ContentRegistry.RequireItem(gear));
        return inventory;
    }

    private static void Wear(Inventory inventory, Item item)
    {
        Assert.True(inventory.AddInstance(new ItemStack(1, item)));
        Assert.True(inventory.Equipment.TryEquipAuto(inventory.GearEntries().Last().InstanceId));
    }

    [Fact]
    public void EachHotThingBurnsAndAStackOnlyLikeOnePiece()
    {
        var one = Burned(Carrying(1));
        Assert.True(one > 0);
        Assert.Equal(one, Burned(Carrying(1, each: 20)));
        Assert.Equal(one * 2, Burned(Carrying(2)));
        Assert.Equal(0, Burned(Inventory.Empty()));
    }

    [Fact]
    public void AFullHotbarStaysWellUnderLava()
    {
        const float lava = PlayerHealth.LavaDamagePerTick / PlayerHealth.LavaTickSeconds;
        Assert.True(HotCarry.DamagePerSecond(Inventory.SlotCount + 1, 0f) < lava * 0.75f);
    }

    [Fact]
    public void WhatIsNotOnTheHotbarDoesNotBurn()
    {
        var inventory = Carrying(1);
        for (var i = 0; i < Inventory.SlotCount; i++)
            if (inventory.IdAt(i) != 0) inventory.ClearSlot(i);
        Assert.True(inventory.CountFor(Hot[0]) > 0);
        Assert.Equal(0, HotCarry.Count(inventory));
    }

    [Fact]
    public void GlovesOfHideStopMostOfItAndHeatproofOnesAllAndPlainMetalNothing()
    {
        var bare = Burned(Carrying(3));
        var gloves = ItemRegistry.All.OfType<GearItem>().Where(g => g.Info.Slot == GearSlot.Gloves).ToList();
        Assert.Contains(gloves, g => g.Info.Heatproof >= 1f);
        Assert.Contains(gloves, g => g.Info.Heatproof is > 0f and < 1f);
        foreach (var pair in gloves)
        {
            var burned = Burned(Carrying(3, gear: pair.SourceName));
            if (pair.Info.Heatproof <= 0f) Assert.Equal(bare, burned);
            else if (pair.Info.Heatproof >= 1f) Assert.Equal(0, burned);
            else Assert.InRange(burned, 1, bare / 2);
        }
    }

    [Fact]
    public void WhoeverIsImmuneToBurningOrCannotBeHurtDoesNotBurn()
    {
        Assert.Equal(0, Burned(Carrying(3), immune: true));
        var inventory = Carrying(3);
        Wear(inventory, ItemRegistry.All.OfType<GearItem>().First(g => g.Info.Immune.Contains("burning")));
        Assert.Equal(0, Burned(inventory));
    }

    [Fact]
    public void ACrucibleBurnsOnlyWithMoltenMetalInIt()
    {
        var crucible = ItemRegistry.All.First(i => i is CrucibleItem { CrucibleHeatproof: true });
        var stack = new ItemStack(1, crucible);
        Assert.False(HotCarry.IsHot(crucible.Id, stack));
        stack.Set(new CrucibleComponent(Metal, 0, 50));
        Assert.False(HotCarry.IsHot(crucible.Id, stack), "an unmelted charge is not hot");
        stack.Set(new CrucibleComponent(Metal, 50, 0));
        Assert.True(HotCarry.IsHot(crucible.Id, stack));
    }
}
