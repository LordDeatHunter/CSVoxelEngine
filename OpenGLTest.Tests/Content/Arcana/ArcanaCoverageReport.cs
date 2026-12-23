using System.Collections.Generic;
using System.Linq;
using System.Text;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Saves;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Tests.Content.Arcana;

/// <summary>
/// The arcana coverage report over the loaded content: which blocks, items and mobs carry no aspect, where every
/// block's and item's aspects came from, and how many different things carry each aspect at each tier (what a player
/// can study toward it). <see cref="ArcanaSourceTests"/> prints it and asserts on <see cref="Carriers"/>.
/// </summary>
internal static class ArcanaCoverageReport
{
    /// <summary>Every block and item a player can hold.</summary>
    internal static IEnumerable<ushort> Obtainable() =>
        ArcanaSourceLoader.Things().Where(id => Inventory.CategoryOf(id) != null);

    /// <summary>Every scannable thing's key: obtainable blocks and items, placed blocks, mobs and moments.</summary>
    internal static IEnumerable<string> Keys() =>
        ArcanaSourceLoader.Things().Select(id => ArcanaThings.Of(id)).OfType<string>()
            .Concat(EntityRegistry.ByName.Keys.Select(ArcanaThings.Mob))
            .Concat(ArcanaRegistry.Catalog.Moments.Keys.Select(ArcanaThings.Moment));

    /// <summary>How many different things carry each aspect key (<c>fire</c>, <c>fire+</c>).</summary>
    internal static Dictionary<string, int> Carriers()
    {
        var counts = new Dictionary<string, int>();
        foreach (var key in Keys())
            foreach (var a in ArcanaSources.ForThing(key))
                counts[a.Key] = counts.GetValueOrDefault(a.Key) + 1;
        return counts;
    }

    internal static string Build()
    {
        var text = new StringBuilder();
        var table = ArcanaSources.Table;
        var obtainable = Obtainable().ToList();
        var bare = obtainable.Where(id => table.For(id).Count == 0).Select(Name).OrderBy(n => n).ToList();
        var worldBare = BlockType.Types.Values.Where(b => Inventory.CategoryOf(b.Id) == null && table.For(b.Id).Count == 0)
            .Select(b => b.Name).OrderBy(n => n).ToList();
        var mobsBare = EntityRegistry.ByName.Keys.Where(m => table.ForMob(m).Count == 0).OrderBy(n => n).ToList();
        text.AppendLine($"Obtainable blocks and items: {obtainable.Count}");
        foreach (var origin in new[] { SourceOrigin.Listed, SourceOrigin.Recipe, SourceOrigin.Family, SourceOrigin.None })
            text.AppendLine($"  {origin}: {obtainable.Count(id => table.OriginOf(id) == origin)}");
        text.AppendLine($"Obtainable without aspects ({bare.Count}): {string.Join(", ", bare)}");
        text.AppendLine($"Placed-only blocks without aspects ({worldBare.Count}): {string.Join(", ", worldBare)}");
        text.AppendLine($"Mobs without aspects ({mobsBare.Count}): {string.Join(", ", mobsBare)}");
        text.AppendLine("Things carrying each aspect (normal / greater; needed to learn):");
        var carriers = Carriers();
        foreach (var aspect in ArcanaRegistry.Catalog.Base)
            text.AppendLine($"  {aspect.Id,-8} {carriers.GetValueOrDefault(aspect.Id),4} / {carriers.GetValueOrDefault(aspect.Id + "+"),3}"
                            + $"   ({aspect.Studies} / {aspect.Greater.Studies})");
        text.AppendLine("Samples:");
        foreach (var name in Samples)
            if (SaveNames.TryResolve(name, out var id))
                text.AppendLine($"  {name,-24} {table.OriginOf(id),-7} "
                                + string.Join(", ", table.For(id).Select(a => $"{a.Key} {a.Amount}")));
        return text.ToString();
    }

    // A few well-known things across the origins, to eyeball the numbers
    private static readonly string[] Samples =
    [
        "block/stone", "block/cobblestone", "block/oak_log", "item/plank", "block/oak_planks", "block/torch", "block/glass_pane",
        "item/bread", "item/copper_ingot", "item/bronze_pickaxe", "item/iron_sword", "item/steel_tunic", "block/workbench",
        "item/clock", "item/ember_heart", "block/boiler",
    ];

    private static string Name(ushort id) => SaveNames.NameOf(id) ?? $"id {id}";
}
