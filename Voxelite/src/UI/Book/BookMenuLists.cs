using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Book;

/// <summary>What the Codex Arcana menu lists, GL-free: every aspect in page order, the inventory's distinct items for the
/// study page and the discovered spells by their shown names.</summary>
internal static class BookMenuLists
{
    /// <summary>Every aspect in the page's order: the base ones, then the fused.</summary>
    public static IReadOnlyList<ArcanaAspect> Aspects(ArcanaCatalog catalog) => [.. catalog.Base, .. catalog.Fused];

    /// <summary>Every distinct item and block the inventory holds whose name holds <paramref name="search"/>, by id.</summary>
    public static List<ushort> Items(Inventory inventory, string search)
    {
        var wanted = search.Trim();
        var ids = new SortedSet<ushort>();
        foreach (var (id, count) in inventory.Blocks)
            if (count > 0) ids.Add(id);
        foreach (var (id, count) in inventory.Misc)
            if (count > 0) ids.Add(id);
        foreach (var tool in inventory.ToolEntries()) ids.Add(tool.ItemId);
        foreach (var gear in inventory.GearEntries()) ids.Add(gear.ItemId);
        return ids.Where(id => Inventory.DisplayName(id).Contains(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>The discovered spells' keys, by shown name.</summary>
    public static List<string> Spells(ArcanaStudy study) =>
        [.. study.Spells.OrderBy(key => SpellName(study, key), StringComparer.OrdinalIgnoreCase).ThenBy(key => key, StringComparer.Ordinal)];

    /// <summary>The name a discovered spell is shown under: the player's own, else the generated one.</summary>
    public static string SpellName(ArcanaStudy study, string key) =>
        study.NameOf(key) ?? (Reading(key) is { } reading ? SpellText.Name(reading) : key);

    /// <summary>The spell a canonical key stands for, or null when it no longer compiles.</summary>
    public static SpellReading? Reading(string key) =>
        SpellCircle.TryParse(key, out var circle) && CircleCompiler.TryCompile(circle, out var reading, out _) ? reading : null;
}
