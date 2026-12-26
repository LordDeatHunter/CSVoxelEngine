using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Discovery;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Guide;

/// <summary>
/// Everything the Field Guide can list, by section and sorted by name: what the creative catalog shows
/// (<see cref="InventoryTabs.TabOf"/>) except what its JSON keeps out (<see cref="Item.InGuide"/>), every creature a player
/// can hit and every multiblock. The totals a player reads are these lists' lengths. GL-free; built once per loaded
/// content, main thread only.
/// </summary>
public static class GuideCatalog
{
    /// <summary>The sections in the book's order.</summary>
    public static readonly IReadOnlyList<GuideSection> Sections = Enum.GetValues<GuideSection>();

    private static GuideEntry[][] _entries = [];
    // The registries the lists were built from: a content load publishes new ones
    private static object? _items;
    private static object? _creatures;

    /// <summary>A section's things, known or not, sorted by name.</summary>
    public static IReadOnlyList<GuideEntry> Of(GuideSection section)
    {
        if (!ReferenceEquals(_items, ItemRegistry.ById) || !ReferenceEquals(_creatures, EntityRegistry.ByName))
        {
            _items = ItemRegistry.ById;
            _creatures = EntityRegistry.ByName;
            _entries = [.. Sections.Select(s => Build(s).OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(e => e.Id).ToArray())];
        }
        return _entries[(int)section];
    }

    /// <summary>How many of a section's things the player knows.</summary>
    public static int KnownIn(GuideSection section, Inventory inventory) => Of(section).Count(e => e.IsKnownTo(inventory));

    /// <summary>
    /// What a section's page lists: the known things whose name holds <paramref name="search"/>. Multiblocks are plans, so
    /// they are listed before they are known; nothing else is named before that.
    /// </summary>
    public static List<GuideEntry> Listed(GuideSection section, Inventory inventory, string search)
    {
        var wanted = search.Trim();
        return Of(section).Where(e => (section == GuideSection.Multiblocks || e.IsKnownTo(inventory))
                                      && e.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private static IEnumerable<GuideEntry> Build(GuideSection section) => section switch
    {
        GuideSection.Creatures => EntityRegistry.ByName.Values.Where(CreatureDiscovery.Counts)
            .Select(type => new GuideEntry(section, type.DisplayName, 0, Creature: type)),
        GuideSection.Multiblocks => BlockType.ById.Select(MultiblockPattern.Of).OfType<MultiblockPattern>()
            .Select(pattern => new GuideEntry(section, pattern.Anchor.DisplayName, pattern.Anchor.Id, Pattern: pattern)),
        _ => ItemRegistry.All.Where(item => item.InGuide && InventoryTabs.TabOf(item.Id) != null
                                            && (item is BlockItem) == (section == GuideSection.Blocks))
            .Select(item => new GuideEntry(section, item.Name, item.Id)),
    };
}
