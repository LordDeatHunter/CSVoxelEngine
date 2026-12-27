using System;
using System.Linq;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.InventoryPanel;

public sealed class CreativeCatalogTests
{
    public CreativeCatalogTests() => TestContent.EnsureLoaded();

    [Theory]
    [InlineData(InventoryCategory.Blocks)]
    [InlineData(InventoryCategory.Tools)]
    [InlineData(InventoryCategory.Misc)]
    public void EntriesHoldExactlyEveryItemListedInTheirTab(InventoryCategory category)
    {
        var expected = ItemRegistry.All
            .Where(i => InventoryTabs.TabOf(i.Id) == category && !HotMetals.IsHot(i.Id))
            .Select(i => i.Id)
            .ToHashSet();

        var actual = CreativeCatalog.Entries([category], TestInventory.Stocked())
            .Select(e => e.Id)
            .ToHashSet();

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void EntriesExcludeFluids()
    {
        var water = ContentRegistry.RequireBlock("water").Id;

        var blocks = CreativeCatalog.Entries([InventoryCategory.Blocks], TestInventory.Stocked());

        Assert.DoesNotContain(blocks, e => e.Id == water);
    }

    [Fact]
    public void EntriesAreNameSorted()
    {
        var entries = CreativeCatalog.Entries([InventoryCategory.Blocks], TestInventory.Stocked());

        for (var i = 1; i < entries.Count; i++)
            Assert.True(string.Compare(entries[i - 1].Name, entries[i].Name,
                StringComparison.OrdinalIgnoreCase) <= 0, "catalog entries are not name-sorted");
    }

    [Fact]
    public void EntriesReportTheOwnedCount()
    {
        var stock = CreativeCatalog.Entries([InventoryCategory.Blocks], TestInventory.Stocked());
        var empty = CreativeCatalog.Entries([InventoryCategory.Blocks], Inventory.Empty());
        var stone = ContentRegistry.RequireBlock("stone").Id;

        Assert.True(Assert.Single(stock, e => e.Id == stone).Count > 0);
        Assert.Equal(0, Assert.Single(empty, e => e.Id == stone).Count);
    }

    [Fact]
    public void EmptyInventoryOwnsNothingButStillAccepts()
    {
        var inventory = Inventory.Empty();
        var stone = ContentRegistry.RequireBlock("stone").Id;

        Assert.Equal(0, inventory.UsedOf(InventoryCategory.Blocks));
        Assert.Equal(0, inventory.UsedOf(InventoryCategory.Tools));
        Assert.Equal(0, inventory.UsedOf(InventoryCategory.Misc));
        Assert.True(inventory.Add(stone, 3));
        Assert.Equal(3, inventory.CountFor(stone));
    }

    [Fact]
    public void RemoveAllClearsAStackableAndItsHotbarSlots()
    {
        var inventory = Inventory.Empty();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        Assert.True(inventory.Add(stone, 5));
        if (inventory.IdAt(0) != stone)
            inventory.EquipStackable(0, stone);

        Assert.True(inventory.RemoveAll(stone));
        Assert.Equal(0, inventory.CountFor(stone));
        Assert.Equal(0, inventory.IdAt(0));
        Assert.False(inventory.RemoveAll(stone));
    }

    [Fact]
    public void RemoveAllClearsEveryToolInstance()
    {
        var inventory = Inventory.Empty();
        var bucket = ContentRegistry.RequireItem("iron_bucket").Id;
        Assert.True(inventory.Add(bucket, 3));
        Assert.Equal(3, inventory.CountFor(bucket));

        Assert.True(inventory.RemoveAll(bucket));
        Assert.Equal(0, inventory.CountFor(bucket));
        Assert.Empty(inventory.ToolEntries());
    }

    [Fact]
    public void CatalogButtonHitTestFindsEachShownButton()
    {
        var screen = new System.Numerics.Vector2(1920f, 1080f);
        const int rowCount = 4;
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var bucket = ContentRegistry.RequireItem("iron_bucket").Id;

        foreach (var (id, instance) in new[] { (stone, 0), (bucket, 0), (bucket, 7) })
            for (var which = 0; which < InventoryPanelLayout.CatalogButtonCount; which++)
            {
                var button = (InventoryPanelLayout.CatalogButton)which;
                var center = InventoryPanelLayout.CatalogButtonCenter(0, 0f, screen, rowCount, which);
                var hit = InventoryPanelLayout.CatalogButtonAt(center, 0, 0f, rowCount, screen, id, instance);
                Assert.Equal(InventoryPanelLayout.ShowsCatalogButton(button, id, instance) ? button : null, hit);
            }
    }

    [Fact]
    public void AnInstanceKindsRowOnlyGrantsAndAnInstanceRowOnlyClears()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var bucket = ContentRegistry.RequireItem("iron_bucket").Id;
        var buttons = Enum.GetValues<InventoryPanelLayout.CatalogButton>();

        Assert.All(buttons, b => Assert.True(InventoryPanelLayout.ShowsCatalogButton(b, stone, 0)));
        Assert.All(buttons, b => Assert.Equal(b != InventoryPanelLayout.CatalogButton.Clear,
            InventoryPanelLayout.ShowsCatalogButton(b, bucket, 0)));
        Assert.All(buttons, b => Assert.Equal(b == InventoryPanelLayout.CatalogButton.Clear,
            InventoryPanelLayout.ShowsCatalogButton(b, bucket, 5)));
    }

    [Fact]
    public void EntriesListEachOwnedInstanceUnderItsKindsEmptyRow()
    {
        var inventory = Inventory.Empty();
        var bucket = ContentRegistry.RequireItem("iron_bucket").Id;
        Assert.True(inventory.Add(bucket, 2));
        var category = InventoryTabs.TabOf(bucket)!.Value;

        var rows = CreativeCatalog.Entries([category], inventory).Where(e => e.Id == bucket).ToList();

        Assert.Equal(3, rows.Count);
        Assert.Equal(0, rows[0].InstanceId);
        Assert.Equal(0, rows[0].Count);
        Assert.Equal(inventory.ToolEntries().Where(t => t.ItemId == bucket).Select(t => t.InstanceId).OrderBy(i => i),
            rows.Skip(1).Select(r => r.InstanceId));
    }

    [Fact]
    public void CreativeSearchKeepsTheKindsRowBesideEachInstance()
    {
        var inventory = Inventory.Empty();
        var bucket = ContentRegistry.RequireItem("iron_bucket").Id;
        Assert.True(inventory.Add(bucket, 2));

        var hits = InventorySearch.Search(Inventory.DisplayName(bucket), inventory, creative: true)
            .Where(h => h.Id == bucket).ToList();

        var kind = Assert.Single(hits, h => h.ToolInstance == 0);
        Assert.Equal(0, kind.Count);
        Assert.Equal(2, hits.Count(h => h.ToolInstance != 0));
        Assert.Equal(0, hits.IndexOf(kind));
    }

    [Fact]
    public void ACreativeInstanceClearRemovesOnlyThatInstance()
    {
        var inventory = Inventory.Empty();
        var bucket = ContentRegistry.RequireItem("iron_bucket").Id;
        Assert.True(inventory.Add(bucket, 2));
        var instances = inventory.ToolEntries().Select(t => t.InstanceId).ToArray();

        Assert.False(InventoryIntentRules.Apply(inventory,
            InventoryIntent.CreativeClearInstance(instances[0]), creative: false));
        Assert.True(InventoryIntentRules.Apply(inventory,
            InventoryIntent.CreativeClearInstance(instances[0]), creative: true));

        Assert.Equal([instances[1]], inventory.ToolEntries().Select(t => t.InstanceId));
    }

    [Fact]
    public void CatalogSearchReachesItemsThePlayerDoesNotOwn()
    {
        var empty = Inventory.Empty();
        var stone = ContentRegistry.RequireBlock("stone");

        Assert.DoesNotContain(InventorySearch.Search(stone.DisplayName, empty),
            h => h.Kind == SearchHitKind.Inventory);
        Assert.Contains(InventorySearch.Search(stone.DisplayName, empty, creative: true),
            h => h.Kind == SearchHitKind.Inventory && h.Id == stone.Id);
    }
}
