using System.Linq;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Discovery;
using VoxelEngine.UI.Guide;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.Guide;

/// <summary>
/// What the Field Guide lists and counts: only what a player can come to hold, hit or build, nothing named before it is
/// known but a multiblock, and a multiblock known exactly when every block it is made of is.
/// </summary>
public sealed class GuideCatalogTests
{
    public GuideCatalogTests() => TestContent.EnsureLoaded();

    [Fact]
    public void NothingTechnicalIsCounted()
    {
        var things = new[] { GuideSection.Blocks, GuideSection.Items }.SelectMany(GuideCatalog.Of).ToList();

        Assert.All(things, thing => Assert.NotNull(InventoryTabs.TabOf(thing.Id)));
        Assert.DoesNotContain(things, thing => ItemRegistry.TryGet(thing.Id)!.Petrified != null);
        Assert.DoesNotContain(things, thing => BlockType.ById[thing.Id]?.Chest is { } chest
                                               && (chest.LootTable != null || chest.TierTables != null));
        // Two entries of one name would read as the same thing counted twice
        foreach (var section in GuideCatalog.Sections)
            Assert.Empty(GuideCatalog.Of(section).GroupBy(e => e.Name).Where(g => g.Count() > 1).Select(g => g.Key));
    }

    [Fact]
    public void CreaturesAreTheKindsAPlayerCanHit()
    {
        var listed = GuideCatalog.Of(GuideSection.Creatures).Select(e => e.Creature!).ToList();

        Assert.Equal(EntityRegistry.ByName.Values.Count(CreatureDiscovery.Counts), listed.Count);
        Assert.DoesNotContain(listed, type => type.Ambient || type.Fixture);
        Assert.All(listed, type => Assert.False(string.IsNullOrWhiteSpace(type.Description), type.Name));
    }

    [Fact]
    public void OnlyMultiblocksAreListedBeforeTheyAreKnown()
    {
        var inventory = Inventory.Empty();

        foreach (var section in GuideCatalog.Sections)
        {
            Assert.Equal(0, GuideCatalog.KnownIn(section, inventory));
            Assert.Equal(section == GuideSection.Multiblocks ? GuideCatalog.Of(section).Count : 0,
                GuideCatalog.Listed(section, inventory, "").Count);
        }
    }

    [Fact]
    public void AMultiblockIsKnownOnceEveryBlockOfItWasObtained()
    {
        foreach (var structure in GuideCatalog.Of(GuideSection.Multiblocks))
        {
            var inventory = Inventory.Empty();
            foreach (var material in structure.Pattern!.Materials)
            {
                Assert.False(structure.IsKnownTo(inventory), structure.Name);
                inventory.Add(material.Id);
            }
            Assert.True(structure.IsKnownTo(inventory), structure.Name);
        }
    }

    [Fact]
    public void TheSearchNarrowsTheKnownAndNeverNamesTheRest()
    {
        var inventory = Inventory.Empty();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        inventory.Add(stone);
        inventory.Add(ContentRegistry.RequireBlock("dirt").Id);

        var found = GuideCatalog.Listed(GuideSection.Blocks, inventory, " sTONe ");

        Assert.Equal(stone, Assert.Single(found).Id);
        Assert.Equal(2, GuideCatalog.Listed(GuideSection.Blocks, inventory, "").Count);
    }
}
