using System;
using System.Collections.Generic;
using VoxelEngine.Items;

namespace VoxelEngine.DevStudio.Widgets;

/// <summary>One slot of the ITEMS grid: an item or a block, by id and display name.</summary>
public readonly record struct GridEntry(ushort Id, string Name, bool IsBlock)
{
    /// <summary>Every item, then every block, each by name: the order the ITEMS and the QUESTS grids show them in. Call it
    /// only once the content is loaded.</summary>
    public static IReadOnlyList<GridEntry> FromContent()
    {
        var entries = new List<GridEntry>();
        foreach (var (id, item) in ItemRegistry.ById)
            entries.Add(new GridEntry(id, item.Name, !ItemRegistry.IsItem(id)));
        entries.Sort((a, b) =>
        {
            if (a.IsBlock != b.IsBlock) return a.IsBlock ? 1 : -1;
            var byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            return byName != 0 ? byName : a.Id.CompareTo(b.Id);
        });
        return entries;
    }
}
