using System.Linq;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.UI.Guide;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.Guide;

/// <summary>When the Codex Arcana's deeper text of a thing opens, and that every one written can be read.</summary>
public sealed class GuideLoreTests
{
    public GuideLoreTests() => TestContent.EnsureLoaded();

    private static void Learn(Inventory inventory, GuideEntry entry)
    {
        if (entry.Creature != null) inventory.Creatures.Add(entry.Creature.Name);
        else if (entry.Pattern != null)
            foreach (var material in entry.Pattern.Materials) inventory.Add(material.Id);
        else inventory.MarkKnown(entry.Id);
    }

    [Fact]
    public void AThingThatCarriesAspectsOpensItsTextOnceStudied()
    {
        var written = GuideCatalog.Sections.SelectMany(GuideCatalog.Of)
            .Where(e => GuideLore.Written(e) != null && GuideLore.CarriesAspects(e)).ToList();
        Assert.NotEmpty(written);
        foreach (var entry in written)
        {
            var inventory = Inventory.Empty();
            Assert.Null(GuideLore.Open(entry, inventory));
            Learn(inventory, entry);
            Assert.Null(GuideLore.Open(entry, inventory));
            inventory.Arcana.Scan(entry.Thing!);
            Assert.Equal(GuideLore.Written(entry), GuideLore.Open(entry, inventory));
        }
    }

    [Fact]
    public void AThingWithNothingToStudyOpensItsTextOnceKnown()
    {
        foreach (var entry in GuideCatalog.Sections.SelectMany(GuideCatalog.Of).Where(e => !GuideLore.CarriesAspects(e)))
        {
            var inventory = Inventory.Empty();
            Assert.Null(GuideLore.Open(entry, inventory));
            Learn(inventory, entry);
            Assert.Equal(GuideLore.Written(entry), GuideLore.Open(entry, inventory));
        }
    }

    [Fact]
    public void EveryTextWrittenBelongsToAThingTheGuideLists()
    {
        var listed = GuideCatalog.Sections.SelectMany(GuideCatalog.Of).Select(GuideLore.Written).Where(t => t != null).ToHashSet();
        Assert.All(ItemRegistry.All.Where(i => i.Lore != null), item => Assert.Contains(item.Lore, listed));
        Assert.All(BlockType.ById.Where(b => b?.Lore != null), block => Assert.Contains(block!.Lore, listed));
        Assert.All(EntityRegistry.ByName.Values.Where(e => e.Lore != null), kind => Assert.Contains(kind.Lore, listed));
    }
}
