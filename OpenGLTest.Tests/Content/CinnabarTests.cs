using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Loot;
using VoxelEngine.Entities;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// Cinnabar is a mineral item: its ore breaks into it, as a metal ore breaks into its chunk, and whatever else
/// hands cinnabar out (the magmaborn, the magma ruin's chest) gives the mineral, never the ore block.
/// </summary>
public sealed class CinnabarTests
{
    public CinnabarTests() => TestContent.EnsureLoaded();

    private static ushort Ore => ContentRegistry.RequireBlock("cinnabar_ore").Id;
    private static ushort Mineral => ContentRegistry.RequireItem("cinnabar").Id;

    private static List<ushort> Rolled(LootTable table, int times)
    {
        var random = new Random(5);
        var into = new List<ushort>();
        for (var i = 0; i < times; i++)
            table.Roll(new LootContext(0, 0, 0), into, random);
        return into;
    }

    [Fact]
    public void TheOreAlwaysBreaksIntoTheMineralAndNeverIntoItself()
    {
        var table = BlockType.ById[Ore]!.LootTable;
        Assert.NotNull(table);
        for (var i = 0; i < 200; i++)
        {
            var drops = Rolled(table, 1);
            Assert.NotEmpty(drops);
            Assert.All(drops, id => Assert.Equal(Mineral, id));
        }
    }

    [Fact]
    public void NoLootTableHandsOutTheOreBlock()
    {
        foreach (var table in ContentRegistry.LootTables.Values)
            Assert.DoesNotContain(table.AllEntries(), entry => entry.Nested == null && !entry.IsEmpty && entry.Item == Ore);
    }

    [Theory]
    [InlineData("magmaborn")]
    public void TheMobOfTheMagmaDeepCarriesTheMineral(string entity) =>
        Assert.Contains(Mineral, Rolled(EntityRegistry.Require(entity).LootTable!, 500));

    [Fact]
    public void TheMagmaRuinChestHoldsTheMineral() =>
        Assert.Contains(Mineral, Rolled(ContentRegistry.LootTableFor("ruin_underground_magma")!, 500));

    [Fact]
    public void TheMineralStacksInThePackLikeTheOtherOreChunks()
    {
        var chunk = ContentRegistry.RequireItem("hematite_ore").Id;
        Assert.Equal(Inventory.CategoryOf(chunk), Inventory.CategoryOf(Mineral));
        Assert.False(Inventory.IsInstanceKind(Mineral));
    }
}
